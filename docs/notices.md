# Adaptive.Notices

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

Tells a person something inside Home Assistant or on a phone. The words are the app's own; the library has none.

- `HouseNotices`, `PhoneNotices` and `StandingFaults` are singletons from `AddAdaptiveApp`, with the app's `NotificationPrefix` and `Languages`; an app registers nothing. Without `AddAdaptiveApp`: `AddAdaptiveNotices(prefix, languages)`, on top of the connection and the `StateStoreRegistry`. The test host registers none.
- **A notice is sent only where the app asks for one.**
- **A notice is known by its kind and an id**, never by its words: `kind` is the app's own snake case word, `about` the id of a room, device or the like, `null` for the house. The same two replace the notice. Both stay as they are once released.
- **Title and text are functions**, run in the app's language closest to the house's, numbers and dates included. A house in another language, or one whose language is not read yet, gets the app's first. They may not wait (`async`).
- Showing and removing wait for Home Assistant and answer `false` where it did not take the call. That is logged, and nothing is queued. Removing what is not there answers `true`.

## In Home Assistant

```csharp
await notices.ShowAsync("low_battery", deviceId, () => words["LowBattery"], () => words["LowBatteryAt", level], token);
await notices.RemoveAsync("low_battery", deviceId, token);
```

The text is Markdown: names from the house are encoded by the app (`WebUtility.HtmlEncode`).

## Faults that stand

`StandingFaults` is for what is wrong until somebody mends it, such as rooms that cannot be set up. Give it every fault of the kind that stands now, as often as wanted, **an empty list included**:

```csharp
await faults.ReportAsync("room_setup", () => words["SetupTitle"], () => words["SetupHeading"],
	broken.Select(room => new StandingFault(room.Id, () => words["SetupFault", room.Name, room.Problem])), token);
```

- One notice per kind lists them all under the heading. Heading and texts are plain text; the library encodes them.
- It is shown when a fault is new, has another text, or had gone and is back. A value that keeps moving in the text shows it each time.
- When one of several goes, the notice is left as it is. When none stands, it is removed.
- **A notice a person has closed stays closed**, also after the app or Home Assistant has started again. Home Assistant drops every notice when it starts, so one that was still open is gone too and is not shown again.
- What has been told is kept in `state/<document>-told-faults.json`. It counts as told only when Home Assistant took it. Otherwise the answer is `false` and the next report tries again, with a log line each time: report while `CoreConnection.IsOpen`.
- `UseAdaptiveApp` opens the file, so a `ReportRestored` after it names it.
- The kind is not to be used with `HouseNotices` for the house as well: they would be the same notice.

## On a phone

```csharp
phones.Answered += async answer => { if (answer.Kind == "which") await ChooseAsync(answer.About, answer.Value); };   // once, at start
await phones.ShowAsync(phoneId, "which", questionId, () => words["Which"], () => words["WhichHelp"],
	[new PhoneButton(() => "A", "a"), new PhoneButton(() => words["None"], "")], token);
await phones.RemoveAsync(phoneId, "which", questionId, token);
```

- Listening starts by itself on each connection. `ListenTo` is called only without `AddAdaptiveApp`.
- `phoneId` is the device id of a phone with the Companion app.
- At most three buttons, which is what Android shows; more is an `ArgumentOutOfRangeException`. An empty list gives none.
- `Answered` gives back kind, id and value whole, on a background thread. A receiver that fails is logged. Another app's buttons are ignored.
- **An answer does not say which phone it came from.** Where that matters, the phone's device id is the `about`.
- An answer can arrive long after the question has lapsed, or twice: the app decides whether it still counts. One given while the connection is down is lost.
- `true` means Home Assistant took it, not that the phone has shown it.
- **Home Assistant reads title, text and button texts as templates**: `{{`, `{%` and `{#` in them are evaluated.
