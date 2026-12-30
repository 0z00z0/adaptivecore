# Adaptive.Controls

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The controls a setting is changed with, the pickers and the themes. Reference it and put `@using Adaptive.Controls` in `_Imports.razor`. The stylesheets and scripts reach a page through `AdaptiveHead` and `AdaptiveScripts` in [pages.md](pages.md).

| Part | Holds |
|---|---|
| [choices](controls-choices.md) | choosing one of a few things |
| [actions](controls-actions.md) | buttons, questions, messages and links |
| [values](controls-values.md) | numbers |
| [pickers](controls-pickers.md) | entities and labels from Home Assistant |
| [curve](controls-curve.md) | the graph with handles |
| [rows](controls-rows.md) | setting rows and folds |
| [sentences](controls-sentences.md) | sentences with words to change |

## What every control does alike

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

- **A change into the page's draft** goes through `ValueChanged` and is taken at once.
- **A change out of the app** goes through `Send`, on the controls that have it: a function giving `null` when taken, or the text of the refusal. The page updates its own value, and calls `StateHasChanged`, before the function ends.
- **While a `Send` runs** the control shows the new value and "Sending", keeps the focus and ignores presses. Taken: the page's value is shown. Refused: the old value returns with the text beneath it, until the next attempt. An exception is logged and shown as "That did not work. Try again."
- **`Why`**, on the controls that have it, locks the control and stands beneath it.
- A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.

## Help, marks and themes

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Info` | `Label`*, `ChildContent`, `Severity` (`Neutral` `Warn` `Bad`) | draws nothing without content; one open at a time; its button, Escape or a press outside closes it |
| `Chip` | `Kind`* (`auto` `dim` `hand` `idle` `ok`), `Word`*, `Bare` | the kind without `st-`; any other gives a chip with no colour |
| `Bang` | `Kind`* (`warn` `bad`), `Title`* | |
| `ThemeSelect` | none | already inside the layout |
| `SendNote` | `Sending`, `Why`, `Id` | the line beneath a control: why it is locked, "Sending", or the error. Always drawn, also when empty, or a screen reader misses the first text. `Id` names the reason, for `aria-describedby` |

The class `sr-only` hides a text from the screen and leaves it to screen readers.

## Helpers

- `Choice(Id, Text, Why)`: one thing to choose, known by its id. `Why` says why it cannot be chosen now.
- `Sending` and `Sending<TValue>`, made with `IStringLocalizer<ControlsStrings>` and a logger: run a `Send` in a control of the app's own. `Run` answers whether it was taken, and sends nothing while one is running. `IsRunning`, `Error`; `Shown(value)` is the value to draw. Call `Run` from an event handler, which redraws the control; from a timer, call `StateHasChanged` as well. Draw `SendNote` beneath.
- `TransientMessage.For(text, from, lingers)`: something said for a moment.
- `JsFault.IsSurvivable(e)` in the `catch` around every script call.

## Panels, arrow keys and dialogs in the app's own markup

`AdaptiveHead` loads the script. It goes by these attributes and needs no call:

| Attribute | On | Does |
|---|---|---|
| `data-panel` | the element holding a button with `aria-expanded` and the panel it opens | Escape or a press outside presses the button, so the button has to close the panel. Escape gives it the focus, and closes only the innermost panel |
| `data-arrows="row"` | a group of buttons | the arrow keys, Home and End move the focus and choose nothing. Tab stops once. Draw `tabindex="0"` on the pressed, checked or current one, else on the first, and `-1` on the rest |
| `data-arrows="list"` | a list of buttons | the same with up and down. A `type="search"` field in the list or in the same `data-panel` stands above the first. Tab stops at each unless `tabindex` says otherwise |
| `data-cancel` | the button in a `<dialog>` that changes nothing | Escape or a press outside presses it. Without one, Escape closes the dialog as the browser does |

`adaptivePanel.showDialog` and `adaptivePanel.closeDialog` take the `<dialog>` element. The browser keeps the focus inside and gives it back on closing, so close the dialog before it is taken off the page.
