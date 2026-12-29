# Adaptive.Logging

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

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
