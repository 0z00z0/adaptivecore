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

| Project | Namespace | Holds | Needs |
|---|---|---|---|
| `Adaptive.Extensions` | `Adaptive.Engine` | labels, areas, devices, states, switching | |
| `Adaptive.Storage` | `Adaptive.Engine` | settings document, notes, command log | |
| `Adaptive.HomeAssistant` | `Adaptive.HomeAssistant` | connection, entity model, actions | Extensions |
| `Adaptive.Hosting` | `Adaptive.Hosting` | sign-in, log, languages, the app's start | HomeAssistant, Storage |
| `Adaptive.UI` | `Adaptive.UI` | frame, themes, controls, pickers, settings parts, overviews, dashboard card | Hosting |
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

## Home Assistant

One connection through the Supervisor, on `SUPERVISOR_TOKEN`; no user and no long-lived token, except in a run on a development machine. It is retried every five seconds for ever.

- `TheHouseAsItIs`: `Context` (`IHaContext`) and `Registry` (`IHaRegistry`), both `null` while there is no connection; `StateOf`, `About` (area, labels, device, hidden, integration), `EntityIdsInDomain`, `Reads` (everything watched).
- Read the house through `TheHouseAsItIs`, and ask again each time. An injected `IHaContext` does not say whether the house has been read.
- `CoreConnection`: `SomethingChanged` is raised on a background thread for each change to a watched entity and once the house is read; `IsOpen` says whether the house can be read; `AskAsync(command)` and `SendAsync(message)` send any websocket message.
- `CoreApi.CallAsync(domain, action, entityId, fields, token)` calls an action and never throws: `Called`, `UnknownAction`, `Refused`, `Failed`. `CallSayingWhyAsync` adds Home Assistant's reason. A call made while the connection is down is lost, not queued.
- `HomeAssistantLink`: `Wait` is `None`, `Unreachable` or `Starting`; `Changed` is raised on a background thread, so a page redraws as under "Languages".
- `Watches` is asked for every entity in the house: read from something already in memory.
- `HouseRead` runs once per connection, before `HomeAssistantLink` says the house is there; `HouseGone` runs when it goes.

Helpers in `Adaptive.Engine`, on the two above: labels (`KnownLabels`, `LabelsOf`, `HasLabel`, `AreaHasLabel`, `LabelMatch`), areas and devices (`EntityIdsInArea`, `EntityIdsInAreaByDomain`, `FloorOf`, `DeviceOf`, `EntityIdsOnDevice`), states (`IsOn`, `StateAsDouble`, `AsUsableState`, `IsAvailable`, `AttrDouble`, `AttrString`), switching (`TurnOn`, `TurnOff`), changes (`WhenTurnsOn`, `WhenTurnsOff`). A plug's power sensor is found by its device: `DeviceOf` the plug, `EntityIdsOnDevice`, then the sensor whose `device_class` attribute is `power`.

A `unique_id` has no helper: `About` and `Registry` do not carry it. `await core.AskAsync("config/entity_registry/list", token)` answers every entity in `Result`, a JSON array whose items have `entity_id`, `unique_id` and `platform`. A `unique_id` is unique only together with its `platform` and the entity's domain. Read it once per connection, not per page.

Notifications: `context.NotifyPersistent(title, message, id)` raises one inside Home Assistant, and the same id replaces it. For the Companion app the library offers nothing, neither notifications, questions nor their answers: the app calls the `notify` action itself through `CoreApi`, and reads an answer from `Context.Events`.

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
- A `null` is written as `null`, so a choice a person removed is not read back as the property's default. An app that passes its own `options` decides this itself: `JsonNoteFile.CreateSerializerOptions()` leaves `null` out.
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
- **A redraw asked for on a background thread is in the process's language, not the reader's.** A page keeps the reader's in a field and draws with it; the library's own components do the same.

```csharp
private readonly ReaderCulture _reader = new();

private void Redraw() => _ = InvokeAsync(() => _reader.Run(StateHasChanged));
```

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

- The app supplies the menu (required: without one the start fails), its own stylesheets and favicon as content of `AdaptiveHead`, its own scripts as content of `AdaptiveScripts` (loaded after `blazor.web.js`), and its pages. Without a favicon the browser asks for one and gets 404.
- Icons are the inside of a 24 by 24 SVG drawing. A menu title is asked on every draw; `words` stands for the app's own lookup.
- **Every page is closed to an account without settings access** unless it has `@attribute [OpenToEveryAccount]` or is listed in `OpenAddresses`; a closed one sends the account to the start page. **The start page has to be open**, or every request fails with a message saying so. **Closing a page does not protect a write**: handlers ask `SettingsAccess` themselves.
- `AdaptiveRouter`: `Pages` required, `Layout` default `AdaptiveLayout`, `OpenAddresses` empty. It takes addresses as written in `@page` without the leading slash, `""` for the start page, `"item/{Id}"` with its parameter: for a copied page that is never edited.
- `NeedsSettingsAccess` on a `MenuItem` only hides the entry: set it on the entry of every closed page.
- An unknown address says "Not found" when reached inside the app; typed into the browser it is an empty 404.
- Every link is relative. The menu marks the longest address the path starts with; any other page marks the start item.
- The theme is stored in the browser under `{Slug}-theme`. `?theme=light` or `dark` overrides it for that page, storing nothing.
- A Debug build asks for `_framework/dotnet-browser-tools/hot-reload-settings.json` and gets 404; a published one does not.

### Components

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `AdaptiveLayout` | none | top bar, menu, theme picker, feedback link where `FeedbackAddress` is set; a tab bar on a phone |
| `AdaptiveScripts` | `ChildContent` | the last thing in `body` |
| `ThemeSelect`, `ToTheStart` | none | already inside the layout and the router |
| `SettingsOnly` | `ChildContent`, `Otherwise` | draws nothing until the account is known |
| `Fold` | `Id`*, `Title`*, `ChildContent`*, `Open` (false), `OpenChanged`, `Summary`, `Count`, `CountTitle`, `BangKind`, `BangTitle`, `Class` | |
| `SectionIndex` | `Items`* (`SectionIndex.Item(Id, Title, Count, BangKind, BangTitle)`), `OnJump` | the page opens the fold itself |
| `Row` | `Label`*, `Value`*, `ChildContent`*, `Help`, `Severity`, `IsOwn`, `DefaultText`, `IsWide`, `IsPer`, `IsEditing`, `OnToggleEdit`, `OnRevert` | inside `<div class="rows">`; `DefaultText` with `IsOwn` shows the way back |
| `Pair` | `Name`*, `Word`*, `WordKind`* (`on` `ok` `off` `plain`), `Options`*, `Current` (0), `OnSelect`, `Help`, `ShowStatus` (true) | |
| `Info` | `Label`*, `ChildContent`, `Severity` (`Neutral` `Warn` `Bad`) | draws nothing without content; one open at a time |
| `Chip` | `Kind`* (`auto` `dim` `hand` `idle` `ok`), `Word`*, `Bare` | the kind without `st-`; any other gives a chip with no colour |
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

The class `sr-only` hides a text from the screen and leaves it to screen readers.

A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.

### What the pickers offer

`EntityOffers`, scoped, from `AddAdaptiveOffers()`: `InDomains(domains)`, `WithDeviceClass(domain, classes)`, `DeviceClassesIn(domain)`, `Labels()`, `NameOf(id)`, `Knows(id)`, `Lookup`. An `EntityOption` is `(EntityId, FriendlyName, AreaName, AreaId)`. An unread house gives empty lists. It does not discover what belongs to a room, and it does not redraw a page: ask again when `CoreConnection.SomethingChanged` or `HomeAssistantLink.Changed` says so. The page host registers no offers: give the pickers made-up lists there.

### Helpers

`InvariantNumber.Format(value, decimals)` for attributes, CSS and JSON; `DisplayRounding.Whole` and `WholeLit`; `NumberEntry.Read(typed, min, max)`; `EntityPickList.Groups`; `TransientMessage.For(text, from, lingers)`; `AppVersion.Text` and `Token`; `JsFault.IsSurvivable(e)` in the `catch` around every script call.

## Overviews

An **item** is what the app shows one of: a room, a device, a charger. After `AddAdaptiveApp`:

```csharp
builder.Services.AddAdaptiveOverviews();   // ChangeWords
builder.Services.AddAdaptiveHistory(new RecordedHistoryOptions
{
	Longest = TimeSpan.FromDays(14),
	Attributes = entityId => entityId.HasDomain("climate") ? ["current_temperature", "temperature"] : []
});
```

No component reads the recorder, the record or the house: the page reads and hands in, and redraws itself when something changes.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Tiles` | `Heading`*, `ChildContent`*, `Help` | the page writes the tiles, each with `@key` |
| `Tile` | `Name`*, `Address`*, `Big`*, `Look` (`Lit` `Dark` `Failed`), `BigNote`, `Second`, `SecondNote`, `Colour`, `Level` (1), `Chip`, `StoppedSince`, `Line`, `Graph`, `Under`, `Header` (`Stacked` `OneLine` `TwoLines`) | a press goes to `Address`; `Failed` replaces the figures; `Colour` is a CSS colour and only tints a `Lit` tile |
| `StatusCard` | `Name`*, `Big`*, `BigSub`*, `ChildContent`*, `LampStyle`, `StateChip`, `Class` | the head of an item's page; `LampStyle` is `--lampc:#fa0;--lvl:0.8` |
| `NowCard` | `Warnings`* (`NowCard.Warning(Key, Kind, Text, Help)`), `Facts`* (`(Label, Value)`), `ChildContent` | `Kind` is `warn` or `bad`; a phone hides the facts |
| `GraphView` | `Graph`*, `Under` | hidden from screen readers: the page says the value in words |
| `Timeline` | `Groups`*, `Window`*, `Now`*, `Heading`, `Note`, `Band`, `FoldAbove` (6) | quiet lanes fold into one line above `FoldAbove`; headings need more than one group |
| `ActivityList` | `Source`*, `Categories`*, `ItemsLabel`, `OnlyItem` | the activity page; `OnlyItem` is an item's id, for its own page |
| `RecentActivity` | `Reports`*, `Heading`, `Foot`, `AllAddress` (`activity`), `ShowAll` (true) | the last few on a start page; it shows the clock and no date |

### Graphs

```csharp
Graph graph = Graph.Build(
	[
		new GraphSeries(temperature, GraphLook.Measured),
		new GraphSeries(setpoints, GraphLook.Planned, Stepped: true, Ahead: plan, Marked: true),
		new GraphSeries(watts, GraphLook.Estimate, GraphSide.Right)
	],
	new GraphAxis("°C"), new GraphAxis("W", Lowest: 0), now,
	GraphSpan.Default with { Marks = true }, household);
```

- `GraphLook`: `Measured`, `Planned`, `Estimate`, `Area`. `GraphAxis(Unit, Lowest, Highest, Air = 0.5)`: a fixed end holds values outside it, a free end is rounded outwards past `Air`. Pass `null` for one axis; a right-hand series then throws.
- `GraphSpan(Behind, Ahead, Marks)`, by default 24 and 6 hours. `mostLabels` (3) limits the time labels.
- **The present reading is the app's to add** as the last sample at `now`: history is up to five minutes old.
- A `null` value in `Behind` is a gap; in `Ahead` it holds what came before. `Ahead` starts from the last known value and draws nothing without one.

### Timeline

`TimeWindow.Around(now, back, ahead, zone)`; `TimelineGroup(Heading, Lanes)`; `TimelineLane(Key, Name, Address, Stretches, Moments, Title, ChipKind, ChipWord, Warns)`; `ChipKind` is a `Chip` kind; `TimelineStretch(From, To, Kind, Colour, Title)` with `Kind` `On` `Fading` `Hand` `Held`; `TimelineMoment(At, Title)`, a tick in the past and a ring ahead. `TimelineLane.StretchesOf(states, now, state => ...)` makes stretches from recorded states; `null` from the function draws nothing.

### History

`RecordedHistory`: `Values(entityId, from, attribute)` gives `HistorySample(At, double? Value)`, `States(entityId, from)` gives `HistoryState(At, string? State)`.

- **Both answer at once with what is held**, empty the first time. `Changed` is raised on a background thread when a read lands: redraw as under "Languages".
- The first sample can be older than `from`: it is the value held at that moment. `null` is unavailable, unknown or not a number.
- **An attribute that `Attributes` does not name is all gaps.**
- `Longest` (72 hours) limits `from`, the dashboard card's graph included. Beyond 72 hours a state's numbers are hourly averages from the recorder's statistics; attributes and states, and entities without statistics, come from history, which keeps only what the recorder keeps.
- Read again every five minutes while asked for; dropped after an hour unasked. A failed read keeps what is held.
- In the page host it answers nothing: hand the pages made-up samples there.

### Own switching and who changed something

`OwnCommands`, a singleton from `AddAdaptiveApp`, tells the app's own changes from others. Declare each command before sending it:

```csharp
own.ExpectState("switch.example", "on");                  // or Expect(id, state => ..., window), or ExpectAnything(id)
await api.CallAsync("switch", "turn_on", "switch.example", new Dictionary<string, object?>(), token);

ChangeOrigin origin = own.Classify(change);               // for each StateChange
if (own.IsManual(origin, automationsCount: false)) { }
```

- `ChangeOrigin`: `Self`, `PhysicalDevice`, `HaUser`, `Automation`, `Unknown`. A window is 8 seconds unless given. `Classify(context)` never answers `Self`.
- **Every app has the same Home Assistant user**, the Supervisor's. A change carrying it without a matching expectation is `Automation`, never the app's own: a command sent without `Expect` is not recognised.
- `ChangeNames(ha, logger)` names the automation or person: `AutomationEntityId(context)`, `AutomationName(entityId)`, `PersonName(userId)`, each `null` where unknown. Make one in `HouseRead` and dispose it in `HouseGone`.
- `ChangeWords.Of(origin, name)` puts it in the reader's language, `null` for `Unknown`.

### Activity record

`ActivityRecord<TReport>` keeps the newest 500 of the app's own report type; `ActivityJournal<TReport>` keeps them across a restart. Register both, and open the journal before `ReportRestored`:

```csharp
var record = new ActivityRecord<Report>(new ActivityJournal<Report>(registry, TimeProvider.System, logger, 500));
record.Record(report);
```

`TReport` has to survive JSON. The page is given an `IActivitySource` the app writes: `Capacity`, `Newest` (asked once a second), and `Read()`, which answers `ActivityRead(Reports, Newest)` with the reports newest first, from one read of the record. It is called on the page's thread, so words the report in the reader's language there: `ActivityReport(Sequence, At, ItemId, Item, Address, What, Why, Category, More)`, `ItemId` `null` for the whole house. `Categories` is a list of `ActivityCategory(Id, Label, Title, StartsHidden)`. The library merges and drops nothing.

### Logbook

`Logbook.WriteAsync(author, what, why, entityId, token)` writes a line to Home Assistant's logbook and never throws.

## Dashboard card

One of the app's tiles on any Home Assistant dashboard. No integration, file or port: the card's script is itself the address of a dashboard resource.

```csharp
builder.Services.AddAdaptiveCard(new DashboardCardSettings
{
	ElementType = "adaptive-example-card",
	Name = () => words["CardName"],
	Description = () => words["CardDescription"],
	ItemLabel = () => words["Item"],
	Items = services => [new CardItem("kitchen", "Kitchen")]
});
// after app.UseAdaptiveApp():
app.MapAdaptiveCard();
```

| Setting | Default | |
|---|---|---|
| `ElementType`, `Name`, `Description`, `ItemLabel`, `Items` | required | `ElementType` has a hyphen and never changes once released; the texts are asked once per language |
| `ItemField` | `item` | the card's configuration field; never changes once released |
| `Address` | `item` | the card page is `{Address}/{id}/card`, a press opens `{Address}/{id}` |
| `MostBack`, `MostAhead` | 72, 48 | hours the editor offers; 0 ahead leaves the field out |
| `HasMarks` | false | offers the switch for marks in the plan |

The app writes the card page and puts `<CardButton />` on its settings page:

```razor
@page "/item/{Id}/card"
@layout CardLayout
@attribute [OpenToEveryAccount]

<CardFrame HoursBack="@HoursBack" HoursAhead="@HoursAhead" Setpoints="@Setpoints" Layout="@Layout" Missing="item is null">
	<Tile Name="@item!.Name" Address="@($"item/{Id}")" Big="..." Header="context.Header" Graph="@Build(context.Span)" />
</CardFrame>

@code {
	[Parameter] public string Id { get; set; } = "";
	[SupplyParameterFromQuery(Name = "hours_back")] public string? HoursBack { get; set; }
	[SupplyParameterFromQuery(Name = "hours_ahead")] public string? HoursAhead { get; set; }
	[SupplyParameterFromQuery] public string? Setpoints { get; set; }
	[SupplyParameterFromQuery] public string? Layout { get; set; }
}
```

- To place the card: press "Add to Home Assistant", reload the dashboard, edit it, add a card and search for its name.
- The button creates one dashboard resource and touches no other. The app updates its own at each start where it differs. A Home Assistant that keeps its resources in YAML cannot be written to, and the page says so.

Not proven against a real Home Assistant; check each before relying on it:

| What | Check | If it fails |
|---|---|---|
| A `data:` address works as a dashboard resource | press the button, reload a dashboard: the card is offered and draws, in a browser and in the Companion app on Android and iPhone | the script has to be written to `www`, which needs write access to Home Assistant's folder |
| The app may create the resource on its own token | the entry is among the dashboard resources after the press | the address has to be added by a person |
| The app may read its own slug without more permissions | the slug in the entry equals the one in the app's address | the manifest asks for `hassio_api` |
| An ordinary account sees the card (the manifest has `panel_admin: false`) | open the dashboard with an account that is not an administrator | the card says the app cannot be opened |
| Cards from two apps work on one page | two apps' cards on one dashboard, both alive after 20 minutes | the two scripts have to share one session |
| All apps have the same user, and `auth/current_user` answers it | compare the ids from two apps | a late change counts as an automation's or a person's; the value just set still decides first |
| Hourly statistics exist for battery level and power | a 14-day graph has a line older than the recorder keeps details | the graph starts where the recorder does |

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

- `Adaptive.Engine`: `ActivityEntry`, `ActivityJournal`, `ActivityRecord`, `ActivityTimeline`, `AtomicJsonFile`, `CommandContext`, `CommandLog`, `EntityDomain`, `EntityIdExtensions`, `EntityObservableExtensions`, `EntityStateExtensions`, `HaContextExtensions`, `IActivityJournal`, `ILogLevelControl`, `JsonNoteFile`, `LabelMatch`, `NameExtensions`, `NoLogLevelControl`, `RegistryExtensions`, `RegistryLabel`, `StateChangeExtensions`
- `Adaptive.HomeAssistant`: `ActionOutcome`, `ChangeOrigin`, `CoreApi`, `CoreConnection`, `HomeAssistantErrors`, `HomeAssistantLink`, `HomeAssistantWait`, `RegistryAnswer`, `ReplyFromTheCore`, `StartsTheEntityModel`, `TheHouseAsItIs`, `TriesEveryFiveSeconds`, `WhatIsHidden`
- `Adaptive.Hosting`: `Administrators`, `DurableLogFile`, `IngressAuthenticationHandler`, `IngressBasePath`, `IngressIdentity`, `IsoTimestampLogging`, `OnlyTheIngress`, `SignedIn`, `WayIn`
- `Adaptive.UI`: `ActivityCategory`, `ActivityDay`, `ActivityFilterChip`, `ActivityFilters`, `ActivityPageModel`, `ActivityView`, `AppVersion`, `Bang`, `CardLayout`, `Chip`, `DisplayRounding`, `EntityChooser`, `EntityGroup`, `EntityListPicker`, `EntityLookup`, `EntityOption`, `EntityPickList`, `EntityPicker`, `FeedbackUrl`, `Fold`, `GraphMark`, `GraphPoint`, `GraphSpan`, `GraphTick`, `IPageClock`, `Info`, `InfoSeverity`, `InfoSeverityClass`, `InvariantNumber`, `LabelOption`, `LabelPicker`, `NowCard`, `Pair`, `PresetChoice`, `PresetSlider`, `RawBrightnessStep`, `ReportRow`, `Row`, `SectionIndex`, `Stepper`, `ThemeSelect`, `TickRegion`, `TileHeader`, `Timeline`, `TransientMessage`, `TypedNumber`

### Global usings

The library's own do not reach the app. Code copied from either app expects these in the project that holds it, beside `ImplicitUsings`:

```csharp
global using System.Reactive.Linq;
global using Microsoft.Extensions.Logging;
global using NetDaemon.HassModel;
global using NetDaemon.HassModel.Entities;
global using Adaptive.Engine;
global using Adaptive.HomeAssistant;
```

## Looking at the pages

A console project in the app's `tools` folder, SDK `Microsoft.NET.Sdk.Web`, referencing the pages and `Adaptive.TestHost`:

```csharp
return TestPageHost.Run<ExampleRoot>(args, settings, builder => { /* a made-up house */ });
```

The app registers its `AdaptiveMenu` here too. http://localhost:5299, or `--port`; `--account ordinary` for an account that may not change settings; `--language nb-NO`; `--wait starting` or `unreachable`. It never contacts Home Assistant, and `CoreConnection`, `TheHouseAsItIs`, `StateStoreRegistry`, `OwnCommands`, `Logbook` and the logs are not registered: an `ActivityRecord` there has no journal.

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
