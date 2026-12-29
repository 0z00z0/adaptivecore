# Adopting AdaptiveCore

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

AdaptiveCore gives a Home Assistant app its sign-in, its connection to Home Assistant, its storage, its log, its
languages, its shared pages, overviews of what it shows, a dashboard card, a host for looking at them on a development machine, and packaging. .NET 11, no NetDaemon host.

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

## Sub-libraries

One project each, in the namespace of its own name. A project brings the projects it references.

| Project | Holds | References | Guide |
|---|---|---|---|
| `Adaptive.Languages` | browser language, number formats, name comparison | | [languages](languages.md) |
| `Adaptive.Storage` | settings document, notes | | [storage](storage.md) |
| `Adaptive.Logging` | log, command log | | [logging](logging.md) |
| `Adaptive.HomeAssistant` | connection, entity model, actions, history | | [homeassistant](homeassistant.md) |
| `Adaptive.Notices` | nothing yet | | |
| `Adaptive.Hosting` | sign-in, the app's start | Languages, Storage, Logging, HomeAssistant | [hosting](hosting.md) and below |
| `Adaptive.TestHost` | pages without Home Assistant | HomeAssistant, Hosting | [testhost](testhost.md) |
| `Adaptive.Controls` | controls, pickers, themes | Languages | [controls](controls.md) |
| `Adaptive.Pages` | frame, menu, what the pickers offer | Languages, HomeAssistant, Hosting, Controls | [pages](pages.md) |
| `Adaptive.Settings` | save bar, leave guard | Controls, Pages | [settings](settings.md) |
| `Adaptive.Activity` | activity record and its pages | Storage, HomeAssistant, Controls | [activity](activity.md) |
| `Adaptive.Overview` | tiles, graphs, timeline | Languages, HomeAssistant, Controls, Pages | [overview](overview.md) |
| `Adaptive.Card` | dashboard card | HomeAssistant, Hosting, Controls, Overview | [card](card.md) |

Packing the app is in [packaging.md](packaging.md).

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
| `IngressPort` | 8099 | the manifest's `ingress_port`; see "Running it on a development machine" |
| `KeyRingPath` | `/data/keys` | must survive an update, or open pages are logged out |
| `Languages` | `en-GB`, `nb-NO` | the first is the fallback |
| `CommandLogIsOn` | off | read before every line |
| `FeedbackAddress` | none | |
| `CookieName` | `adaptive-example.antiforgery` | |
| `KeyRingName` | `adaptive-example` | |
| `EventType` | `adaptive_example_area` | |
| `NotificationPrefix` | `adaptive_example_` | |

`FeedbackAddress`, `EventType` and `NotificationPrefix` are held for the app and the pages; nothing here sends an event or a notification of its own accord.

`AddAdaptiveApp` also registers Blazor Server, `TimeProvider`, `IScheduler` and the household's `TimeZoneInfo`, and makes an unsatisfiable registration fail the start. Settings are passed in code; no configuration section is read.

- The names above are in `Adaptive.Hosting`, `Adaptive.HomeAssistant` and `Adaptive.Storage`.
- **`app.Run()` throws when a background service throws.** The library's own services catch what they can; the app's have to do the same.

### Running it on a development machine

The Supervisor is recognised by its `SUPERVISOR_TOKEN`. With it the app listens on every address, on `IngressPort`. Without it:

- The app listens on this machine alone, `localhost` on `IngressPort`. An address in `ASPNETCORE_URLS`, `--urls` or `applicationUrl` in `launchSettings.json` replaces it; of several, only the first one's port is answered. Port 0 is refused.
- **A wider address does not let others in**: a sender that is not this machine is still answered 403.
- `HOME_ASSISTANT_URL`, such as `http://localhost:8123`, and `HOME_ASSISTANT_TOKEN`, a long-lived token made on the profile page in Home Assistant, are environment variables that connect the app straight to Home Assistant. Without the first there is no house. The Supervisor's token goes before both.
- **The app then acts on the real house.**
- Nobody is signed in, so only open pages show. The page host shows every page.

## Sign-in

- Every request that is not from Home Assistant's Supervisor or this machine, on the ingress port, is answered 403.
- The account's name is `SignedIn.DisplayName(user)`; its Home Assistant user id is the `NameIdentifier` claim.
- `SettingsAccess.IsGranted(user)` tells whether it may change settings. The same as a role: `SettingsAccess.Role`.
- **Hiding a control is not a check.** Pages and handlers that write have to ask too.
- With `Administrators`, Home Assistant is asked who they are at most once a minute. While it does not answer, nobody may change settings.
- `<base href="@IngressBasePath.For(HttpContext)" />` in the root component is required, and every link is relative. No path base is configured: Home Assistant strips its prefix.

## Coming from Adaptive Lighting or Adaptive Heating code

**Razor gives no warning for a parameter a component does not have**: it compiles and fails when the page is drawn. Check every attribute on a library component against this.

| There | Here |
|---|---|
| `Row`, `SettingRow`: `HouseText`, `Reverted` | `Row`: `DefaultText`, `OnRevert` |
| `EntityPicker`, `EntityListPicker`: `OthersLabel` | gone |
| `EntityPicker.DefaultEmptyNote` | gone: leave `EmptyNote` unset |
| `StateChip`: `State`, `IsLeadIn`, `IsOff`, `Kelvin`, `ShowWord`, `Title` | `Chip`: `Kind`, `Word`, `Bare` |
| `AdminOnly`, `InfoPopover`, `ThemePicker`, `ToTheDashboard` | `SettingsOnly`, `Info`, `ThemeSelect`, `ToTheStart` |
| `ActivityFilters`: `RoomOptions`, `Room`, `RoomChanged`, `Chips`, `Toggle`, `Pending`, `PendingWord`, `ShowNew`, `HiddenNote`, `HiddenWhy`, `ShowEverything` | `Model`, `ItemsLabel`, `ShowItems`, `Chosen`; `ActivityList` does it all |
| `ReportRow`: `Row` | `Report` |
| `RoomTiles`: `Rooms`, `Hidden`, `GraphOf` | `Tiles`: `Heading`, `ChildContent`, `Help` |
| `RoomTileView`: `Room` | `Tile`, one parameter per figure |
| `Timeline`: `Model` | `Groups`, `Window`, `Now` |
| `WorthKnowing`: `Model` | `RecentActivity`: `Reports` |
| `LampCard` | `StatusCard`, same parameters |
| `RoomGraphView`, `RoomHeadGraph`: `AreaId`, `LabelApart` | `GraphView`: `Graph`, `Under` |
| `RoomCard`: `AreaId` | the app's card page around `CardFrame` |

There is no counterpart to `AreaPicker`: the app keeps its own.

### Type names the copied code already has

A name defined in both gives CS0436 where the namespace is the same and CS0104 where a plain use could mean either. Delete the copy's own definition, or name the one meant.

| Old namespace | Namespace | Types |
|---|---|---|
| `Adaptive.Engine` | `Adaptive.Activity` | `ActivityEntry`, `ActivityJournal`, `ActivityRecord`, `ActivityTimeline`, `IActivityJournal` |
| `Adaptive.Engine` | `Adaptive.HomeAssistant` | `EntityDomain`, `EntityIdExtensions`, `EntityObservableExtensions`, `EntityStateExtensions`, `HaContextExtensions`, `LabelMatch`, `RegistryExtensions`, `RegistryLabel`, `StateChangeExtensions` |
| `Adaptive.Engine` | `Adaptive.Languages` | `NameExtensions` |
| `Adaptive.Engine` | `Adaptive.Logging` | `CommandContext`, `CommandLog`, `ILogLevelControl`, `NoLogLevelControl` |
| `Adaptive.Engine` | `Adaptive.Storage` | `AtomicJsonFile`, `JsonNoteFile` |
| `Adaptive.HomeAssistant` | `Adaptive.HomeAssistant` | `ActionOutcome`, `ChangeOrigin`, `CoreApi`, `CoreConnection`, `HomeAssistantErrors`, `HomeAssistantLink`, `HomeAssistantWait`, `RegistryAnswer`, `ReplyFromTheCore`, `StartsTheEntityModel`, `TheHouseAsItIs`, `TriesEveryFiveSeconds`, `WhatIsHidden` |
| `Adaptive.Hosting` | `Adaptive.Hosting` | `Administrators`, `IngressAuthenticationHandler`, `IngressBasePath`, `IngressIdentity`, `OnlyTheIngress`, `SignedIn`, `WayIn` |
| `Adaptive.Hosting` | `Adaptive.Logging` | `DurableLogFile`, `IsoTimestampLogging` |
| `Adaptive.UI` | `Adaptive.Activity` | `ActivityCategory`, `ActivityDay`, `ActivityFilterChip`, `ActivityFilters`, `ActivityPageModel`, `ActivityView`, `ReportRow` |
| `Adaptive.UI` | `Adaptive.Card` | `CardLayout` |
| `Adaptive.UI` | `Adaptive.Controls` | `Bang`, `Chip`, `EntityChooser`, `EntityGroup`, `EntityListPicker`, `EntityLookup`, `EntityOption`, `EntityPickList`, `EntityPicker`, `Fold`, `Info`, `InfoSeverity`, `InfoSeverityClass`, `LabelOption`, `LabelPicker`, `Pair`, `PresetChoice`, `PresetSlider`, `RawBrightnessStep`, `Row`, `Stepper`, `ThemeSelect`, `TransientMessage`, `TypedNumber` |
| `Adaptive.UI` | `Adaptive.Hosting` | `AppVersion` |
| `Adaptive.UI` | `Adaptive.Languages` | `DisplayRounding`, `InvariantNumber` |
| `Adaptive.UI` | `Adaptive.Overview` | `GraphMark`, `GraphPoint`, `GraphSpan`, `GraphTick`, `NowCard`, `TileHeader`, `Timeline` |
| `Adaptive.UI` | `Adaptive.Pages` | `FeedbackUrl`, `IPageClock`, `SectionIndex`, `TickRegion` |

### Global usings

The library's own do not reach the app. Code copied from either app expects these in the project that holds it, beside `ImplicitUsings`:

```csharp
global using System.Reactive.Linq;
global using Microsoft.Extensions.Logging;
global using NetDaemon.HassModel;
global using NetDaemon.HassModel.Entities;
global using Adaptive.HomeAssistant;
global using Adaptive.Languages;
global using Adaptive.Logging;
global using Adaptive.Storage;
```
