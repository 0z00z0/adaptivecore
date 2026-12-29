# Adaptive.HomeAssistant

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

One connection through the Supervisor, on `SUPERVISOR_TOKEN`; no user and no long-lived token, except in a run on a development machine. It is retried every five seconds for ever.

- `TheHouseAsItIs`: `Context` (`IHaContext`) and `Registry` (`IHaRegistry`), both `null` while there is no connection; `StateOf`, `About` (area, labels, device, hidden, integration), `EntityIdsInDomain`, `Reads` (everything watched).
- Read the house through `TheHouseAsItIs`, and ask again each time. An injected `IHaContext` does not say whether the house has been read.
- `CoreConnection`: `SomethingChanged` is raised on a background thread for each change to a watched entity and once the house is read; `IsOpen` says whether the house can be read; `AskAsync(command)` and `SendAsync(message)` send any websocket message.
- `CoreApi.CallAsync(domain, action, entityId, fields, token)` calls an action and never throws: `Called`, `UnknownAction`, `Refused`, `Failed`. `CallSayingWhyAsync` adds Home Assistant's reason. A call made while the connection is down is lost, not queued.
- `HomeAssistantLink`: `Wait` is `None`, `Unreachable` or `Starting`; `Changed` is raised on a background thread, so a page redraws as in [languages.md](languages.md).
- `Watches` is asked for every entity in the house: read from something already in memory.
- `HouseRead` runs once per connection, before `HomeAssistantLink` says the house is there; `HouseGone` runs when it goes.

Helpers in `Adaptive.HomeAssistant`, on the two above: labels (`KnownLabels`, `LabelsOf`, `HasLabel`, `AreaHasLabel`, `LabelMatch`), areas and devices (`EntityIdsInArea`, `EntityIdsInAreaByDomain`, `FloorOf`, `DeviceOf`, `EntityIdsOnDevice`), states (`IsOn`, `StateAsDouble`, `AsUsableState`, `IsAvailable`, `AttrDouble`, `AttrString`), switching (`TurnOn`, `TurnOff`), changes (`WhenTurnsOn`, `WhenTurnsOff`). A plug's power sensor is found by its device: `DeviceOf` the plug, `EntityIdsOnDevice`, then the sensor whose `device_class` attribute is `power`.

A `unique_id` has no helper: `About` and `Registry` do not carry it. `await core.AskAsync("config/entity_registry/list", token)` answers every entity in `Result`, a JSON array whose items have `entity_id`, `unique_id` and `platform`. A `unique_id` is unique only together with its `platform` and the entity's domain. Read it once per connection, not per page.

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
