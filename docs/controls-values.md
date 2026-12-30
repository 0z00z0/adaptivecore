# Adaptive.Controls: values

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Changing a number or a text, and choosing from a drop-down.

| Component | Parameters (`*` required; default) |
|---|---|
| `Stepper` | `Value`*, `Text`*, `Label`*, `ValueChanged`, `Unit`, `Step` (1), `Min` (0), `Max`, `IsOwn` |
| `PresetSlider` | `Options`* (`PresetChoice(Value, Label)`), `Value`, `ValueChanged` (`double?`, `null` asks for the default), `Inheritable`, `DefaultValue`, `AtDefault`, `DefaultLabel`, `Decimals` (0), `Unit`, `ShowStepWording`, `Label`, `AriaLabel`, `Mark`, `Mixed`, `Fine` |
| `TextField` | `Label`*, `Value`, `ValueChanged` or `Send` (`string`), `Placeholder`, `Refuse`, `Why` |
| `Dropdown` | `Label`*, `Options`* (`IReadOnlyList<Choice>`), `Value`, `ValueChanged` or `Send` (`string?`), `NoneText`, `GoneName`, `Why` |

With both `ValueChanged` and `Send` set, only `Send` is called. `Label` is announced, and drawn by `PresetSlider` alone, which is announced by `AriaLabel`.

## Stepper

- Each press is reported at once, and the next counts from it, also while the page is still handling the last. **A page that waits in its handler has to finish the reports in the order they came**, or an older number is left standing.
- Set `Unit`: while the page is handling a change, the number is written with it in place of `Text`.
- A press on the number opens a field. Enter or leaving takes it, Escape restores. Outside the bounds gives the bound; what is not a number is refused with a message.
- A range spanning three decades (`Max` at least 1000 times `Min`, or times 1 where `Min` is lower) is a field that is always open, and refuses what lies outside the bounds.

## PresetSlider

- A value that is not among `Options` gets a stop of its own and is never moved to a neighbour.
- `Fine`, a `FineStep(Size, Text)`, adds small steps between the lowest and the highest stop: by holding the thumb, and by two buttons that show while the slider has the focus. `Size` is one step in the slider's unit; `Text` names a step, given how many steps it lies above nought. For a lamp with 255 levels, in per cent: `new FineStep(100.0 / 255, step => $"{step} / 255")`. There are none while the slider stands on the default.

## TextField

- Given on by Enter or leaving, once, without spaces at the ends; an emptied field gives an empty text. Escape restores the page's text.
- `Placeholder` says what applies while the field is empty.
- `Refuse` takes the text and gives the refusal, or `null`. A refused text, also one refused by `Send`, stays in the field with the error; Enter tries it again.

## Dropdown

- The browser's own list. `Value` is an id; a `Choice` with an empty id is not possible.
- `NoneText` is a first line that gives `null`. Without it, a `Value` of `null` shows "(none)", which cannot be picked.
- A `Value` that is not among `Options` stands last and is chosen, as `GoneName` or the id with "(no longer there)".
- A choice with `Why` cannot be picked, and shows the reason behind its text.
- Picking what is already chosen reports nothing: the browser does not tell.

## For a control of the app's own

- `NumberEntry.Read(typed, min, max)` reads what was typed the way `Stepper` does. `Refusal` is `null`, or `Nothing`, `NotANumber`, `TooLow` or `TooHigh`.
- `HeldNumber`: `Ask(number, report)` reports a number and holds it until the page has handled every report; `Shown(value)` is the number to draw and to count the next press from. `IsHeld`, `Asked`.
- `data-was="…"` on a text field: Escape puts that text back and gives a `change`, before any panel around the field closes.
