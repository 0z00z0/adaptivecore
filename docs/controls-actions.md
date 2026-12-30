# Adaptive.Controls: actions and messages

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Buttons, questions, messages and links. `Send`, `Start` and `Stop` are functions giving `null` when taken, or the text of the refusal.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `ActionButton` | `Text`*, `Send` or `OnPress`, `Kind` (`primary` `danger`), `Icon`, `Concerns`, `Why`, `IsLocked`, `Class` | `Icon` is the inside of a 24 by 24 SVG drawing, as in the menu. It is drawn in place of `Text`, which becomes the announced name and the tooltip. `Concerns` is announced after the text: "Remove, Room A". `IsLocked` locks without a reason. Any other attribute goes on the button. `FocusAsync()` moves the focus to it |
| `RunButton` | `Text`*, `IsRunning`*, `Start`*, `Stop`, `Left` (`TimeSpan`), `Why` | running with `Stop`: "Stop", then "Stopping" and locked until `IsRunning` is false. Without `Stop`: locked while running. `Left` is written in seconds under a minute, else in minutes, rounded up. `Why` locks starting only |
| `AskFirst` | `Text`*, `Question`*, `Yes`*, `Send` or `OnYes`, `No` ("Keep"), `ChildContent`, `Kind`, `Concerns`, `Why` | the question takes the button's place, with the focus on "Keep" and what follows from a yes in `ChildContent`. Escape or a press outside is a no. A refusal stands by the question, which stays open |
| `AskDialog` | `Open`*, `OpenChanged`*, `Title`*, `ChildContent`*, `Yes`*, `Send`* | `@bind-Open`. Escape, "Cancel" and a press outside close it and change nothing. A refusal is shown inside, and the dialog stays |
| `ClosableNotice` | `Cause`*, `ChildContent`*, `Kind` (`warn` `bad` `ok`) | shown while `Cause` is a text. "Got it" closes it for the rest of the visit, on every page |
| `AskedQuestion` | `Text`*, `Answers`* (`Choice`), `Send`* (takes the answer's id), `Help` | every answer is locked while one is sent |
| `AppLink` | `Href`*, `ChildContent`, `Label`, `IsExternal` | `Label` is the announced name and the tooltip, and a link with neither text nor `Label` fails when drawn. An external one opens in a new tab and says so. Any other attribute goes on the link |
| `MoveButtons` | `Name`*, `CanUp`*, `CanDown`*, `OnMove`* (-1 up, 1 down) | draws nothing where neither way is possible. The focus follows the row |

- **A run is the page's.** `RunButton` neither counts down nor ends anything. Draw it inside `TickRegion` with a new `Left` each second, and stop the run in the page's `Dispose` where leaving is to stop it.
- **While a yes is being sent** `AskFirst` and `AskDialog` cannot be closed, so a `Send` has to end, by a time limit if need be.
- **Keep an `AskDialog` on the page** and open it with `Open`. Taken off the page while open, it does not give the focus back. `ChildContent` is drawn only while it is open.
- **`Cause` names one occurrence**, such as what happened and when. A new text shows the message again, and so does the same text after it was `null` while the page was open. The same text after an absence on another page stays closed. It is never shown.
- **A message that needs an action** uses the class `notice` and has no close button.
- **The page takes an `AskedQuestion` away** when it is answered, here or elsewhere. Give each its own `@key`, or a refusal follows over to the next question.
- **Give each row with `MoveButtons` its own `@key`**, from the thing's id, or the focus stays in the old place.
- `AdaptiveLayout` holds what is closed, in `ClosedNotices`. A layout of the app's own hands one down as a fixed cascading value; without it a message is closed only until the page is left.
- The class `action-row` puts buttons side by side.
