# Adaptive.HomeAssistant

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

One connection through the Supervisor, on `SUPERVISOR_TOKEN`; no user and no long-lived token, except in a run on a development machine. It is retried every five seconds for ever.

- `TheHouseAsItIs`: `Context` (`IHaContext`) and `Registry` (`RegistrySnapshot`), both `null` while there is no connection; `StateOf`, `About` (area, labels, device, hidden, integration, unique id), `Sun(zone)`, `EntityIdsInDomain`, `Reads` (everything watched).
- Read the house through `TheHouseAsItIs`, and ask again each time. An injected `IHaContext` does not say whether the house has been read.
- `CoreConnection`: `SomethingChanged` is raised on a background thread for each change to a watched entity, after a change to the registries, and once the house is read; `IsOpen` says whether the house can be read; `AskAsync(command)` and `SendAsync(message)` send any websocket message.
- `CoreApi.CallAsync(domain, action, entityId, fields, token)` calls an action and never throws: `Called`, `UnknownAction`, `Refused`, `Failed`. `CallSayingWhyAsync` adds Home Assistant's reason. A call made while the connection is down is lost, not queued.
- `HomeAssistantLink`: `Wait` is `None`, `Unreachable` or `Starting`; `Changed` is raised on a background thread, so a page redraws as in [languages.md](languages.md).
- `Watches` is asked for every entity in the house: read from something already in memory.
- `HouseRead` runs once per connection, before `HomeAssistantLink` says the house is there; `HouseGone` runs when it goes.

Helpers on `Context` and on a state: states (`IsOn`, `StateAsDouble`, `AsUsableState`, `IsAvailable`, `AttrDouble`, `AttrString`), switching (`TurnOn`, `TurnOff`), changes (`WhenTurnsOn`, `WhenTurnsOff`).

## Rooms, devices and labels

`house.Registry` is one reading of Home Assistant's registries, and never changes. Ask `TheHouseAsItIs` for it each time instead of keeping it.

- Rows: `Entities`, `Devices`, `Areas`, `Floors`, `KnownLabels()`, `AreaIds()`; one by id: `Entity(id)`, `Device(id)`, `AreaExists(id)`.
- Rooms: `AreaNameOf`, `EntityIdsInArea`, `EntityIdsInAreaByDomain`, `FloorOf`, `LabelsOfArea`, `AreaHasLabel`. Entities: `LabelsOf`, `HasLabel`, `DeviceOf`, `About`. Devices: `EntityIdsOnDevice`. Labels compared: `LabelMatch`.
- An entity's room is its own, else its device's. Disabled entities are left out; hidden ones are there, with `Hidden` set. An entity without a unique id is in no registry, so it has no room, device or label.
- **`AreaNameOf` is the one source of a room's name**: the name in Home Assistant, else the id. An app has no way to put in its own. While the house is not read, `house.Registry?.AreaNameOf(id) ?? id` gives the id.
- A device's name is the one a person gave it, else the given one, else the id.
- A `UniqueId` is unique only together with its `Platform` and the entity's domain.
- A plug's power sensor is found by its device: `DeviceOf` the plug, `EntityIdsOnDevice`, then the sensor whose `device_class` attribute is `power`.

They are read on every new connection, and the house does not count as read before that has succeeded. After a change in Home Assistant they are read again once the changes have paused for 2 seconds, at most every 30 seconds. `CoreConnection.SomethingChanged` is raised when something differs. A failed reading keeps the last picture, is logged once per outage and is tried again after 30 seconds.

`HouseRegistry.ReadNowAsync(token)`, a singleton, reads at once for an app's button and answers whether it succeeded. It re-reads neither the states, which are always current, nor the app's settings. The app refuses the button while a page has unsaved changes.

**Do not inject `IHaRegistry`**, NetDaemon's own: after its first change it can lag by up to five minutes.

## Sun, language and last start

- `house.Sun(zone)` with the household's `TimeZoneInfo`, a singleton from `AddAdaptiveApp`: `NextRising` and `NextSetting` as moments in that zone, `RisesAt` and `SetsAt` as wall times. `null` where the house has no `sun.sun`. They are the next ones: after sunrise, `NextRising` is tomorrow's.
- `HomeAssistantFacts`, a singleton. `Language` is the house's language as Home Assistant writes it (`nb`, `en-GB`), read per connection and after a change, `null` until read. It is not matched to the app's languages.
- `HomeAssistantFacts.LastStarted` is when Home Assistant last started, to within seconds; `null` until read on the present connection. It is the earliest update of any entity, so without a restart it can still move forward from one connection to the next.
- What fails is tried again every 30 seconds, and does not hold the house back. Neither raises an event.

Notifications: `context.NotifyPersistent(title, message, id)` raises one inside Home Assistant, and the same id replaces it. For the Companion app the library offers nothing, neither notifications, questions nor their answers: the app calls the `notify` action itself through `CoreApi`, and reads an answer from `Context.Events`.

- **A label is stored and matched by id**, never by name. `IsOff` is not the opposite of `IsOn`: both are false for an unavailable entity.

## Own switching and who changed something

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
- `ChangeWords` in `Adaptive.Pages` puts it in words.

## History

Registered after `AddAdaptiveApp`:

```csharp
builder.Services.AddAdaptiveHistory(new RecordedHistoryOptions
{
	Longest = TimeSpan.FromDays(14),
	Attributes = entityId => entityId.HasDomain("climate") ? ["current_temperature", "temperature"] : []
});
```

`RecordedHistory`: `Values(entityId, from, attribute)` gives `HistorySample(At, double? Value)`, `States(entityId, from)` gives `HistoryState(At, string? State)`.

- **Both answer at once with what is held**, empty the first time. `Changed` is raised on a background thread when a read lands: redraw as in [languages.md](languages.md).
- The first sample can be older than `from`: it is the value held at that moment. `null` is unavailable, unknown or not a number.
- **An attribute that `Attributes` does not name is all gaps.**
- `Longest` (72 hours) limits `from`, the dashboard card's graph included. Beyond 72 hours a state's numbers are hourly averages from the recorder's statistics; attributes and states, and entities without statistics, come from history, which keeps only what the recorder keeps.
- Read again every five minutes while asked for; dropped after an hour unasked. A failed read keeps what is held.
- In the page host it answers nothing: hand the pages made-up samples there.

## Logbook

`Logbook.WriteAsync(author, what, why, entityId, token)` writes a line to Home Assistant's logbook and never throws.
