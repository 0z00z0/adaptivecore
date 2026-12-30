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
- The copy also holds `AdaptiveApp.targets`, which the app's project imports ([packaging.md](packaging.md)): `<Import Project="..\AdaptiveCore\AdaptiveApp.targets" />`.
- A `Dockerfile` restores with one `COPY` line per copied project the app references, directly or through another: `Adaptive.Hosting` brings Languages, Storage, Logging, HomeAssistant and Notices.
- The copy brings its own `Directory.Build.props` (framework, package versions) and `.gitattributes`, so the app's own do not reach it.
- Reference the projects from the app: `<ProjectReference Include="..\AdaptiveCore\Adaptive.Hosting\Adaptive.Hosting.csproj" />`.
- The app's project is `<Project Sdk="Microsoft.NET.Sdk.Web">` and targets `net11.0`. A package the app also references directly (`NetDaemon.*`, `Serilog.AspNetCore`, `Microsoft.AspNetCore.App.Internal.Assets`) has the number in the copy's `Directory.Build.props`.

## Sub-libraries

One project each, in the namespace of its own name. A project brings the projects it references.

| Project | Holds | References | Guide |
|---|---|---|---|
| `Adaptive.Languages` | browser language, number formats, name comparison, time in words, names in a row, wall time | | [languages](languages.md) |
| `Adaptive.Storage` | settings document, notes | | [storage](storage.md) |
| `Adaptive.Logging` | log, command log | | [logging](logging.md) |
| `Adaptive.HomeAssistant` | connection, entity model, rooms and devices, sun, house language, actions, history | | [homeassistant](homeassistant.md) |
| `Adaptive.Notices` | notices in Home Assistant and on a phone, faults told once | Languages, Storage, HomeAssistant | [notices](notices.md) |
| `Adaptive.Hosting` | sign-in, the app's start | Languages, Storage, Logging, HomeAssistant, Notices | [hosting](hosting.md) and below |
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
app.UseAdaptiveApp();
// Every state store the app opens is resolved before this.
app.Services.GetRequiredService<StateStoreRegistry>().ReportRestored();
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
| `FramedBy` | none | addresses that may show the pages in a frame ([hosting.md](hosting.md)) |
| `FeedbackAddress` | none | |
| `CookieName` | `adaptive-example.antiforgery` | |
| `KeyRingName` | `adaptive-example` | |
| `EventType` | `adaptive_example_area` | |
| `NotificationPrefix` | `adaptive_example_` | |

`FeedbackAddress` and `EventType` are held for the app and the pages, and nothing here sends an event. The id of every notice starts with `NotificationPrefix`.

`AddAdaptiveApp` also registers Blazor Server, `TimeProvider`, `IScheduler` and the household's `TimeZoneInfo`, and makes an unsatisfiable registration fail the start. Settings are passed in code; no configuration section is read.

### There without being registered

All are singletons from `AddAdaptiveApp`; an app adds none.

| Take | For | Default, and what it does not do |
|---|---|---|
| `TimeWords` | "5 min ago", "in 3 h", the household's clock | follows the current language; redraws nothing ([languages.md](languages.md)) |
| `TheHouseAsItIs.Registry` | rooms, floors, devices, labels | `null` until the house is read; follows Home Assistant within about 30 s; keeps no names of the app's ([homeassistant.md](homeassistant.md)) |
| `TheHouseAsItIs.Sun(household)` | next rising and setting | `null` without `sun.sun`; raises no event |
| `HomeAssistantFacts` | `Language`, `LastStarted` | `null` until read; a page's language still follows the browser |
| `HouseNotices`, `PhoneNotices`, `StandingFaults` | notices | in the house's language, else the first of `Languages`; queues nothing and has no words of its own ([notices.md](notices.md)) |

Names in a row need only `IStringLocalizer<LanguagesStrings>`: `localiser.InARow(names)`. `EntityOffers` alone is registered by the app, with `AddAdaptiveOffers()` ([pages.md](pages.md)).

- The names above are in `Adaptive.Hosting`, `Adaptive.HomeAssistant` and `Adaptive.Storage`.
- **`app.Run()` throws when a background service throws.** The library's own services catch what they can; the app's have to do the same.

### Running it on a development machine

The Supervisor is recognised by its `SUPERVISOR_TOKEN`. With it the app listens on every address, on `IngressPort`. Without it:

- The app listens on this machine alone, `localhost` on `IngressPort`. An address in `ASPNETCORE_URLS`, `--urls` or `applicationUrl` in `launchSettings.json` replaces it; of several, only the first one's port is answered. Port 0 is refused.
- **A wider address does not let others in**: a sender that is not this machine is still answered 403.
- `DocumentPath` and `KeyRingPath` are pointed at a local folder: `/data` is the box's.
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

### What each app deletes

| App | Own code | Library instead |
|---|---|---|
| Adaptive Lighting | `FrameEmbedding`, `EmbedOrigin` | `FramedBy` |
| | `WallClock`, `RoomFacts.Ago`, each own `Join` | `WallClock`, `TimeWords`, `InARow` |
| | `HaCatalog`: rooms, labels, choices, dates, states | `EntityOffers` |
| | `AreaNaming` room names, `HaAreaRegistry`, `IAreaRegistry` | `AreaNameOf`, the registries' picture |
| | `OwnUser` | `OwnCommands` |
| | `HaNotifier`, `INotifier`, `NotifyPersistent`, `AreaSetupMemoryStore` | `HouseNotices`, `StandingFaults` |
| Adaptive Heating | `TellsAPerson`, its setup fault memory, the told-once flags in `DrivesTheRooms` | `HouseNotices`, `StandingFaults` |
| | `HaAreaRegistry`, `IAreaRegistry`, use of `WhatIsHidden` | the registries' picture |
| | `HaCatalog`: rooms, choices, dates, sun | `EntityOffers`, `Sun` |
| | `AreaNaming` room names | `AreaNameOf` |
| | `WallClock`, `TheHouseholdClock`, own `Ago`, `In`, `Clock`, `Join` | `WallClock`, `TimeWords`, `InARow` |
| | `FrameEmbedding`, `EmbedOrigin` | `FramedBy` |
| | `OwnUser` | `OwnCommands` |
| | the build mark in `Directory.Build.props` | `AdaptiveApp.targets` |
| AdaptivePower | sending and button handling in `PhoneNotices`; its questions and answers stay | `PhoneNotices` |
| | the next wall time in `ChargingRules` | `WallClock.Next` |
| | registry events, registry reading and `ReadLanguageAsync` in `ChargingService` | the registries' picture, `HomeAssistantFacts` |

`ToLocalTime()` becomes a conversion with the household's `TimeZoneInfo`, such as `moment.TimeIn(household)`.

### Type names the copied code already has

A name defined in both gives CS0436 where the namespace is the same and CS0104 where a plain use could mean either. Delete the copy's own definition, or name the one meant.

| Old namespace | Namespace | Types |
|---|---|---|
| `Adaptive.Engine` | `Adaptive.Activity` | `ActivityEntry`, `ActivityJournal`, `ActivityRecord`, `ActivityTimeline`, `IActivityJournal` |
| `Adaptive.Engine` | `Adaptive.HomeAssistant` | `EntityDomain`, `EntityIdExtensions`, `EntityObservableExtensions`, `EntityStateExtensions`, `HaContextExtensions`, `LabelMatch`, `RegistryLabel`, `StateChangeExtensions` |
| `Adaptive.Engine` | `Adaptive.Languages` | `NameExtensions` |
| `Adaptive.Engine` | `Adaptive.Logging` | `CommandContext`, `CommandLog`, `ILogLevelControl`, `NoLogLevelControl` |
| `Adaptive.Engine` | `Adaptive.Storage` | `AtomicJsonFile`, `JsonNoteFile` |
| `Adaptive.HomeAssistant` | `Adaptive.HomeAssistant` | `ActionOutcome`, `ChangeOrigin`, `CoreApi`, `CoreConnection`, `HomeAssistantErrors`, `HomeAssistantLink`, `HomeAssistantWait`, `RegistryAnswer`, `ReplyFromTheCore`, `StartsTheEntityModel`, `TheHouseAsItIs`, `TriesEveryFiveSeconds` |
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
