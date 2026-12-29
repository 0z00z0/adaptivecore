# Adopting AdaptiveCore

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

AdaptiveCore gives a Home Assistant app its sign-in, its connection to Home Assistant, its storage, its log, its
languages, its shared pages, a host for looking at them on a development machine, and packaging. .NET 11, no NetDaemon host.

## Copying it in

Run from a clone of this repository. The folder has to be inside the app's Docker build context.

```
dotnet run --project tools/Adaptive.Copy -- copy  <app>/addon/src/AdaptiveCore --from <tag or commit> Adaptive.Hosting Adaptive.TestHost
dotnet run --project tools/Adaptive.Copy -- check <app>/addon/src/AdaptiveCore
```

- `copy` takes files from the commit, never from the working tree, and adds every project the chosen ones reference.
- `adaptivecore.json` in the folder records the commit and the SHA-256 of every file.
- `check` ends with 1 and names every file changed, missing or added. Run it before each release. Only a project's own `bin` and `obj` are ignored.
- A copy that has been changed is never replaced: move the change to this repository, or restore the copy with git.
- To update, run `copy` again with the new commit. Files that no longer exist are removed.
- The copy brings its own `Directory.Build.props` (framework, package versions) and `.gitattributes`, so the app's own do not reach it.
- Reference the projects from the app: `<ProjectReference Include="..\AdaptiveCore\Adaptive.Hosting\Adaptive.Hosting.csproj" />`.
- The app targets `net11.0`. A package the app also references directly (`NetDaemon.*`, `Serilog.AspNetCore`, `Microsoft.AspNetCore.App.Internal.Assets`) has the number in the copy's `Directory.Build.props`.

| Project | Namespace | Holds | Needs |
|---|---|---|---|
| `Adaptive.Extensions` | `Adaptive.Engine` | labels, areas, devices, states, switching | |
| `Adaptive.Storage` | `Adaptive.Engine` | settings document, notes, command log | |
| `Adaptive.HomeAssistant` | `Adaptive.HomeAssistant` | connection, entity model, actions | Extensions |
| `Adaptive.Hosting` | `Adaptive.Hosting` | sign-in, log, languages, the app's start | HomeAssistant, Storage |
| `Adaptive.UI` | `Adaptive.UI` | frame, themes, controls, pickers, settings parts | Hosting |
| `Adaptive.TestHost` | `Adaptive.TestHost` | pages without Home Assistant | Hosting |

## Starting an app

```csharp
WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

TimeZoneInfo household = builder.AddAdaptiveApp(
	new AdaptiveAppSettings
	{
		Name = "Adaptive Example",
		Slug = "adaptive-example",
		DocumentPath = "/data/AdaptiveExample.json",
		WhoMayChange = WhoMayChange.Everyone
	},
	new HomeAssistantConnectionOptions
	{
		Watches = (services, entityId) => entityId.HasDomain("switch"),
		HouseRead = (services, house) => { },
		HouseGone = services => { }
	});

// The app's own services here.

WebApplication app = builder.Build();
app.Services.GetRequiredService<StateStoreRegistry>().ReportRestored();
app.UseAdaptiveApp();
app.MapRazorComponents<ExampleRoot>().AddInteractiveServerRenderMode();
app.Run();
```

`AdaptiveAppSettings`, registered as a singleton:

| Setting | Default | |
|---|---|---|
| `Name`, `Slug`, `DocumentPath` | required | The slug never changes once released: the names below follow from it |
| `WhoMayChange` | `Administrators` | or `Everyone` |
| `IngressPort` | 8099 | the manifest's `ingress_port` |
| `KeyRingPath` | `/data/keys` | must survive an update, or open pages are logged out |
| `Languages` | `en-GB`, `nb-NO` | the first is the fallback |
| `CommandLogIsOn` | off | read before every line |
| `FeedbackAddress` | none | |
| `CookieName` | `adaptive-example.antiforgery` | |
| `KeyRingName` | `adaptive-example` | |
| `EventType` | `adaptive_example_area` | |
| `NotificationPrefix` | `adaptive_example_` | |

`FeedbackAddress`, `EventType` and `NotificationPrefix` are held for the app and the pages; nothing here sends an event or a notification.

`AddAdaptiveApp` also registers Blazor Server, `TimeProvider`, `IScheduler` and the household's `TimeZoneInfo`, and makes an unsatisfiable registration fail the start. Settings are passed in code; no configuration section is read.

- **`app.Run()` throws when a background service throws.** The library's own services catch what they can; the app's have to do the same.

## Sign-in

- Every request that is not from Home Assistant's Supervisor or this machine, on the ingress port, is answered 403.
- The account's name is `SignedIn.DisplayName(user)`; its Home Assistant user id is the `NameIdentifier` claim.
- `SettingsAccess.IsGranted(user)` tells whether it may change settings. The same as a role: `SettingsAccess.Role`.
- **Hiding a control is not a check.** Pages and handlers that write have to ask too.
- With `Administrators`, Home Assistant is asked who they are at most once a minute. While it does not answer, nobody may change settings.
- `<base href="@IngressBasePath.For(HttpContext)" />` in the root component is required, and every link is relative. No path base is configured: Home Assistant strips its prefix.
- Embedding a page in a dashboard card is not handled.

## Home Assistant

One connection through the Supervisor, on `SUPERVISOR_TOKEN`; no user and no long-lived token. It is retried every five seconds for ever.

- `TheHouseAsItIs`: `Context` (`IHaContext`) and `Registry` (`IHaRegistry`), both `null` while there is no connection; `StateOf`, `About` (area, labels, device, hidden, integration), `EntityIdsInDomain`, `Reads` (everything watched).
- Read the house through `TheHouseAsItIs`, and ask again each time. An injected `IHaContext` does not say whether the house has been read.
- `CoreConnection`: `SomethingChanged` is raised on a background thread for each change to a watched entity and once the house is read; `IsOpen` says whether the house can be read; `AskAsync(command)` and `SendAsync(message)` send any websocket message.
- `CoreApi.CallAsync(domain, action, entityId, fields, token)` calls an action and never throws: `Called`, `UnknownAction`, `Refused`, `Failed`. `CallSayingWhyAsync` adds Home Assistant's reason. A call made while the connection is down is lost, not queued.
- `HomeAssistantLink`: `Wait` is `None`, `Unreachable` or `Starting`; `Changed` is raised on a background thread, so a page redraws through `InvokeAsync`.
- `Watches` is asked for every entity in the house: read from something already in memory.
- `HouseRead` runs once per connection, before `HomeAssistantLink` says the house is there; `HouseGone` runs when it goes.

Helpers in `Adaptive.Engine`, on the two above: labels (`KnownLabels`, `LabelsOf`, `HasLabel`, `AreaHasLabel`, `LabelMatch`), areas and devices (`EntityIdsInArea`, `EntityIdsInAreaByDomain`, `FloorOf`, `DeviceOf`, `EntityIdsOnDevice`), states (`IsOn`, `StateAsDouble`, `AsUsableState`, `IsAvailable`, `AttrDouble`, `AttrString`), switching (`TurnOn`, `TurnOff`), changes (`WhenTurnsOn`, `WhenTurnsOff`). A plug's power sensor is found by its device: `DeviceOf` the plug, `EntityIdsOnDevice`, then the sensor whose `device_class` attribute is `power`.

- **A label is stored and matched by id**, never by name. `IsOff` is not the opposite of `IsOn`: both are false for an unavailable entity.

## Settings document

`JsonDocumentStore<TDocument>` keeps one JSON file that several open pages may write. The app registers it.

```csharp
string stamp = store.StampOf(shown);                       // when the page opens
DocumentWriteResult result = store.Write(edited, stamp);   // when it saves

store.Change(d => d with { Limit = 80 }, store.StampOf(shown.Limit), d => d.Limit);   // one part alone
```

- `Written`; `Conflicted`: somebody else changed it since, nothing was written, offer a reload; `Refused`: the app's own `refuse` rule, its text in `Detail`; `Failed`: the file could not be read or written.
- **`Change` without a stamp overwrites** what another page saved in that part.
- `Detail` is not a sentence for a person. The app has the words for each status.
- `Read` gives a fresh copy. The previous file is kept as `.bak` and is read when the main one is damaged; `Fault` is set when neither can be read and the first-run document stands in.
- `TDocument` compares by its JSON, so it holds only what is saved. `Changed` is raised after each write.
- One process writes the file. An edit made in it by a person is respected as another writer's.
- YAML is not handled, and neither is moving an old file format.

## Notes

For what the app remembers and a person never edits. Files land in `state/` beside the document, are flushed at stop, and a damaged one costs that note and nothing else.

```csharp
StateStore<Seen> notes = registry.Open(
	new StateStoreDeclaration<Seen>("last seen", "-seen.json", Version: 1, StateWritePolicy.Coalesced, s => s.Version, s => s.SavedAt),
	JsonNoteFile.CreateSerializerOptions(), logger);

Seen? held = notes.Restore(DateTimeOffset.UtcNow);
notes.Write(new Seen(1, DateTimeOffset.UtcNow, ...));
```

- `Coalesced` writes at most once a minute, `Immediate` at once. `Restore` answers `null` for a file from a newer version or from the future.
- Open every note before `ReportRestored`, which logs what each start found.

## Log

- To the console and to `log/` beside the document, one file a day, at most 14 days and 15 files of 4 MiB. Passwords, tokens and keys are masked in the file, **not on the console**.
- Every line is stamped in the household's zone, taken from `TZ`. Where that is unknown a warning says so.
- `ILogLevelControl.Apply(level)` and `RestoreInitial()` change the level while the app runs; it starts at Debug.

### Command log

One file per device, one line per command, under `log/commands/<room id>/`. Off unless `CommandLogIsOn` answers true.

```csharp
RoomCommandLog log = commandLog.For(roomId, roomName, () => TimeZoneInfo.ConvertTime(DateTimeOffset.Now, household),
	() => new CommandContext(Reason: "Schedule", State: "Heating"));

log.Write("switch.example", "turn_on", [new("transition", 2)], outcome: "sent");
log.WriteFailure("switch.example", "turn_on", null, exception);
```

- The app supplies the switch and its row on the settings page, the room's id and name, the reason and state in its own words, the fields in the order to be written, already rounded, and the call after each command.
- It never throws. **Files grow without limit** while it is on. `CommandLog.HouseFolder` takes what belongs to no room.

## Languages

- The browser decides, by language and not region; `no`, `nb` and `nn` all give `nb-NO`. Home Assistant's own language setting is not visible to an app.
- The app's texts are its own `.resx` files: `Words.resx` in en-GB and `Words.nb-NO.resx`, read with `IStringLocalizer<Words>`. The class `Words` has to be in the namespace that matches the file's folder, or every text shows as its key.
- `Adaptive.UI` brings its own texts in both languages; the other projects hold no text for a person. Log lines are English.

## Pages

`Adaptive.UI`: add it to the `copy` command, reference it from the app, and put `@using Adaptive.UI` in `_Imports.razor`.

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

- The app supplies the menu (required), its own stylesheets and favicon as content of `AdaptiveHead`, and its pages. Without a favicon the browser asks for one and gets 404.
- Icons are the inside of a 24 by 24 SVG drawing. A menu title is asked on every draw; `words` stands for the app's own lookup.
- `AdaptiveRouter`: `Pages` required, `Layout` default `AdaptiveLayout`. A page with `@attribute [NeedsSettingsAccess]` sends an account without access to the start page. **The attribute does not protect a write**: handlers ask `SettingsAccess` themselves.
- An unknown address says "Not found" when reached inside the app; typed into the browser it is an empty 404.
- Every link is relative. The menu marks the longest address the path starts with; any other page marks the start item.
- The theme is stored in the browser under `{Slug}-theme`. `?theme=light` or `dark` overrides it for that page, storing nothing.
- A Debug build asks for `_framework/dotnet-browser-tools/hot-reload-settings.json` and gets 404; a published one does not.

### Components

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `AdaptiveLayout` | none | top bar, menu, theme picker, feedback link where `FeedbackAddress` is set; a tab bar on a phone |
| `ThemeSelect`, `ToTheStart` | none | already inside the layout and the router |
| `SettingsOnly` | `ChildContent`, `Otherwise` | draws nothing until the account is known |
| `Fold` | `Id`*, `Title`*, `ChildContent`*, `Open` (false), `OpenChanged`, `Summary`, `Count`, `CountTitle`, `BangKind`, `BangTitle`, `Class` | |
| `SectionIndex` | `Items`* (`SectionIndex.Item(Id, Title, Count, BangKind, BangTitle)`), `OnJump` | the page opens the fold itself |
| `Row` | `Label`*, `Value`*, `ChildContent`*, `Help`, `Severity`, `IsOwn`, `DefaultText`, `IsWide`, `IsPer`, `IsEditing`, `OnToggleEdit`, `OnRevert` | inside `<div class="rows">`; `DefaultText` with `IsOwn` shows the way back |
| `Pair` | `Name`*, `Word`*, `WordKind`* (`on` `ok` `off` `plain`), `Options`*, `Current` (0), `OnSelect`, `Help`, `ShowStatus` (true) | |
| `Info` | `Label`*, `ChildContent`, `Severity` (`Neutral` `Warn` `Bad`) | draws nothing without content; one open at a time |
| `Chip` | `Kind`*, `Word`*, `Bare` | |
| `Bang` | `Kind`* (`warn` `bad`), `Title`* | |
| `TickRegion` | `Clock`* (`IPageClock`: `Now`, `Tick`), `ChildContent` | redraws each tick; the app supplies the clock and raises it on the render thread |
| `Stepper` | `Value`*, `Text`*, `Label`*, `ValueChanged`, `Unit`, `Step` (1), `Min` (0), `Max`, `IsOwn` | a range spanning three decades is a number box, which refuses and never clamps |
| `PresetSlider` | `Options`* (`PresetChoice(Value, Label)`), `Value`, `ValueChanged` (`double?`, `null` asks for the default), `Inheritable`, `DefaultValue`, `AtDefault`, `DefaultLabel`, `Decimals` (0), `Unit`, `ShowStepWording`, `Label`, `AriaLabel`, `Mark`, `Mixed`, `FineAdjustable` | `FineAdjustable` is for brightness in per cent only |
| `EntityPicker` | `Value`, `ValueChanged`, `Options`, `Others`, `CurrentAreaId`, `Lookup`, `NoneLabel`, `EmptyNote`, `Placeholder`, `Id` | with nothing to offer it is a text box |
| `EntityListPicker` | as `EntityPicker` with a list in `Value`, plus `EmptyLabel`, `AddLabel`, `AnyText`; no `NoneLabel` | |
| `LabelPicker` | `Value`, `ValueChanged`, `Options` (`LabelOption(Id, Name)`), `AllowNone` (true), `NoneLabel`, `EmptyNote`, `UnknownNote`, `Id` | stores the label's id |
| `EntityChooser` | `Text`*, `Picked`, `Options`, `Others`, `Value`, `Hint`, `NoneLabel`, `CurrentAreaId`, `AnyText`, `Id` | the button and list inside the two entity pickers |
| `SettingsTabs` | `Items`* (`SettingsTab(Id, Title)`), `Current`*, `OnShow` | links `settings?section={Id}`; the page reads the query on load |
| `SaveBar` | `Visible`*, `Clock`*, `Busy`, `Problem`, `Confirmation` (`TransientMessage`), `OnSave`, `OnDiscard` | never decides `Visible`: redraw the page when a confirmation runs out |
| `LeaveGuard` | `Unsaved`*, `Question` | asks on a link and on a reload; leaves when the browser cannot answer |
| `ConnectionNotice` | `ChildContent` | says why the house is not there; nothing otherwise |

A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.

### What the pickers offer

`EntityOffers`, scoped, from `AddAdaptiveOffers()`: `InDomains(domains)`, `WithDeviceClass(domain, classes)`, `DeviceClassesIn(domain)`, `Labels()`, `NameOf(id)`, `Knows(id)`, `Lookup`. An `EntityOption` is `(EntityId, FriendlyName, AreaName, AreaId)`. An unread house gives empty lists. It does not discover what belongs to a room, and it does not redraw a page: ask again when `CoreConnection.SomethingChanged` or `HomeAssistantLink.Changed` says so. The page host registers no offers: give the pickers made-up lists there.

### Helpers

`InvariantNumber.Format(value, decimals)` for attributes, CSS and JSON; `DisplayRounding.Whole` and `WholeLit`; `NumberEntry.Read(typed, min, max)`; `EntityPickList.Groups`; `TransientMessage.For(text, from, lingers)`; `AppVersion.Text` and `Token`; `JsFault.IsSurvivable(e)` in the `catch` around every script call.

## Looking at the pages

A console project in the app's `tools` folder, SDK `Microsoft.NET.Sdk.Web`, referencing the pages and `Adaptive.TestHost`:

```csharp
return TestPageHost.Run<ExampleRoot>(args, settings, builder => { /* a made-up house */ });
```

The app registers its `AdaptiveMenu` here too. http://localhost:5299, or `--port`; `--account ordinary` for an account that may not change settings; `--language nb-NO`; `--wait starting` or `unreachable`. It never contacts Home Assistant, and `CoreConnection`, `TheHouseAsItIs` and the logs are not registered.

- **A page that is drawn is not a page that works.** Check that `window.Blazor` exists in the browser.
- `blazor.web.js` answers 404 when an app is run from its build output outside Development. Publish it first, or use the page host.

## Packaging

`packaging/` holds templates for `Dockerfile`, `Dockerfile.dockerignore` and `config.yaml`; replace every `{{...}}`. They are the app's own afterwards and are not part of the copy.

`check-the-build-context.sh` comes with every copy:

```
bash addon/src/AdaptiveCore/check-the-build-context.sh <folder with config.yaml> --publish
```

It fails where the Dockerfile copies something that is not committed inside that folder. `--publish` also builds as the image does, without Docker. It does not start the image.

- **The box builds the image itself**, with nuget.org as its only package source.
- The framework, both base image tags and the `Internal.Assets` package move to a new .NET together.
