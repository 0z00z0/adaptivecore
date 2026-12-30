# Adaptive.Languages

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

- The browser decides a page's language, by language and not region; `no`, `nb` and `nn` all give `nb-NO`. A page does not follow Home Assistant's language; notices do ([notices.md](notices.md)), and `HomeAssistantFacts.Language` gives it ([homeassistant.md](homeassistant.md)).
- The app's texts are its own `.resx` files: `Words.resx` in en-GB and `Words.nb-NO.resx`, read with `IStringLocalizer<Words>`. The class `Words` has to be in the namespace that matches the file's folder, or every text shows as its key.
- **A redraw asked for on a background thread is in the process's language, not the reader's.** A page keeps the reader's in a field and draws with it; the library's own components do the same.

```csharp
private readonly ReaderCulture _reader = new();

private void Redraw() => _ = InvokeAsync(() => _reader.Run(StateHasChanged));
```

- `Adaptive.Languages`, `Controls`, `Pages`, `Settings`, `Activity`, `Overview` and `Card` bring their own texts in both languages; the other projects hold no text for a person. Log lines are English.

## Other languages than the page's

- `LanguageMatch.Closest(name, languages)`: the one of the app's languages for a language name, or `null`.
- `InLanguage.Run(language, work)`: runs `work` with words, numbers and dates in that language, then puts the thread's own back, also after a failure. A second form takes numbers and words apart. Work that waits (`async`) is not covered.

## Time and names

`TimeWords` is a singleton from `AddAdaptiveApp`, and from `AddAdaptivePages` in the test host: inject it. `new TimeWords(zone, timeProvider, localiser)` makes one for another zone.

- `Ago(moment)`: `just now` (under 10 s, or in the future), `42 s ago`, `5 min ago`, `3 h 5 min ago`, `2 days ago`.
- `In(moment)`: `any moment now` (now or past), `in 90 s` (under 2 min), `in 5 min`, `in 3 h 5 min` (never in days).
- `Clock(moment)` and `ClockWithSeconds(moment)`: 24-hour wall time in the household's zone.
- Units are whole and rounded down. Words follow the current language.

`localiser.InARow(names)`: empty, `A`, `A and B`, `A, B and C` (`og` in Norwegian).

`WallClock` turns moments into a zone's wall clock and back: `moment.TimeIn(zone)`, `moment.DayIn(zone)`, `WallClock.Next(now, time, zone)`.

- `Next` is always later than `now`.
- **A time the spring change skips** gives the first moment after the gap.
- **A time the autumn change repeats** means the first of the two only; asked between them, the answer is the next day.

## Numbers

`InvariantNumber.Format(value, decimals)` for attributes, CSS and JSON; `DisplayRounding.Whole` and `WholeLit`.
