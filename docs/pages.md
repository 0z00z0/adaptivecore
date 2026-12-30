# Adaptive.Pages

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

`Adaptive.Pages`: add it to the `copy` command, reference it from the app, and put `@using Adaptive.Pages` and `@using Adaptive.Controls` in `_Imports.razor`.

The whole root component:

```razor
@using System.Globalization
<!DOCTYPE html>
<html lang="@CultureInfo.CurrentUICulture.Name">

<AdaptiveHead>
	<link rel="icon" href="data:," />
</AdaptiveHead>

<body>
	<Routes @rendermode="InteractiveServer" />
	<AdaptiveScripts />
</body>

</html>
```

`@rendermode="InteractiveServer"` needs `@using static Microsoft.AspNetCore.Components.Web.RenderMode`. `Routes.razor`:

```razor
<AdaptiveRouter Pages="typeof(Routes).Assembly" />
```

In `Program.cs`, after `AddAdaptiveApp`:

```csharp
builder.Services.AddAdaptiveOffers();   // only where EntityOffers is used
builder.Services.AddSingleton(new AdaptiveMenu(
	new MarkupString("<circle cx=\"12\" cy=\"12\" r=\"8\" />"),
	[
		new MenuItem("", () => words["Rooms"], new MarkupString("<path d=\"M4 11 L12 4 L20 11 V20 H4 Z\" />")),
		new MenuItem("settings", () => words["Settings"], new MarkupString("<path d=\"M4 7 H20 M4 17 H20\" />"), NeedsSettingsAccess: true)
	]));
```

- The app supplies the menu (required: without one the start fails), its own stylesheets and favicon as content of `AdaptiveHead`, its own scripts as content of `AdaptiveScripts` (loaded after `blazor.web.js`), and its pages. Without a favicon the browser asks for one and gets 404.
- Icons are the inside of a 24 by 24 SVG drawing. A menu title is asked on every draw; `words` stands for the app's own lookup.
- **Every page is closed to an account without settings access** unless it has `@attribute [OpenToEveryAccount]` or is listed in `OpenAddresses`; a closed one sends the account to the start page. **The start page has to be open**, or every request fails with a message saying so. **Closing a page does not protect a write**: handlers ask `SettingsAccess` themselves.
- `AdaptiveRouter`: `Pages` required, `Layout` default `AdaptiveLayout`, `OpenAddresses` empty. It takes addresses as written in `@page` without the leading slash, `""` for the start page, `"item/{Id}"` with its parameter: for a copied page that is never edited.
- `NeedsSettingsAccess` on a `MenuItem` only hides the entry: set it on the entry of every closed page.
- An unknown address says "Not found" when reached inside the app; typed into the browser it is an empty 404.
- Every link is relative. The menu marks the longest address the path starts with; any other page marks the start item.
- The theme is stored in the browser under `{Slug}-theme`. `?theme=light` or `dark` overrides it for that page, storing nothing.
- A Debug build asks for `_framework/dotnet-browser-tools/hot-reload-settings.json` and gets 404; a published one does not.

## Components

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `AdaptiveLayout` | none | top bar, menu, theme picker, feedback link where `FeedbackAddress` is set; a tab bar on a phone |
| `AdaptiveScripts` | `ChildContent` | the last thing in `body` |
| `SectionIndex` | `Items`* (`SectionIndex.Item(Id, Title, Count, BangKind, BangTitle)`), `OnJump` | the page opens the fold itself |
| `TickRegion` | `Clock`* (`IPageClock`: `Now`, `Tick`), `ChildContent` | redraws each tick; the app supplies the clock and raises it on the render thread |
| `SettingsTabs` | `Items`* (`SettingsTab(Id, Title)`), `Current`*, `OnShow` | links `settings?section={Id}`; the page reads the query on load |
| `ConnectionNotice` | `ChildContent` | says why the house is not there; nothing otherwise |
| `ThemeSelect`, `ToTheStart` | none | already inside the layout and the router |

A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.

## What the pickers offer

`EntityOffers`, scoped, from `AddAdaptiveOffers()`:

- Entities, as `EntityOption(EntityId, FriendlyName, AreaName, AreaId)`: `InDomains(domains)`, `WithDeviceClass(domain, classes)`, `DatesAndTimes()` (date and time helpers, and sensors with device class `timestamp` or `date`). Hidden ones are included.
- `Rooms()`, as `RoomOption(Id, Name, FloorId, FloorName)`: by floor level, then name; rooms on no floor last.
- `ChoicesOf(id)`: the choices of a `select` or `input_select`, empty for any other entity. `StateOf(id)`: what an entity stands on, `null` when unknown or unavailable.
- `DeviceClassesIn(domain)`, `Labels()`, `NameOf(id)`, `Knows(id)`, `Lookup`.

An unread house gives empty lists. Nothing is kept between two questions, so a room renamed in Home Assistant is right the next time the page asks. It does not redraw a page: ask again when `CoreConnection.SomethingChanged` or `HomeAssistantLink.Changed` says so. The page host registers no offers: give the pickers made-up lists there.

## Who changed something

`ChangeWords.Of(origin, name)` puts a `ChangeOrigin` in the reader's language, `null` for `Unknown`. It is registered by `AddAdaptiveOverviews()` in [overview.md](overview.md).
