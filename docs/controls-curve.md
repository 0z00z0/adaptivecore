# Adaptive.Controls: graph with handles

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

`CurveEditor` draws a line and lets a person drag, or move with the keyboard, the points that shape it. It knows nothing of what the line means: the page works out the points, and turns a moved handle into its own settings.

| Parameter (`*` required) | |
|---|---|
| `Label`* | what the graph is, for a screen reader |
| `Across`*, `Up`* | the two axes |
| `Line`* | the points, from left to right, in the units of the axes. Straight between them, so a bend takes about 100 |
| `Handles`* | the points to take hold of |
| `OnMoved` | a `CurveMove(Id, X, Y)`, during a drag and at each key |
| `Bands` | `CurveBand(From, To, Text)`: stretches across, every other one shaded, named beneath |
| `Now` | `CurveNow(X, Y, Text)`: a line with its text above. `Y` adds a dot; `null` gives none |

- `CurveAxis(lowest, highest, isLogarithmic, ticks)`: linear with no ticks unless given. `CurveTick(At, Text)` is a gridline; an empty text gives the line alone. An axis that ends where it starts, or a logarithmic one from 0 or less, throws. `ValueAt(share)` gives the value at 0 to 1 of the axis, which spaces the points of `Line` evenly; `ShareOf(value)` is the other way.
- `CurveHandle(Id, X, Y, Name, Text, Sideways, Upright)`: `Name` says what it sets and `Text` its value with the unit. At least one of the two last is given; without it the handle does not move that way.
- `CurveWay(lowest, highest, step)`: the bounds and the step, 1 unless given. On a logarithmic axis `step` is the smallest: the step is 5 from 20, 50 from 200, 500 from 2000. Bounds that have crossed answer the lowest.

```razor
<CurveEditor Label="@Words["Curve"]" Across="_across" Up="_up" Line="Points()" OnMoved="Move"
			 Handles="@([new CurveHandle("start", _x, _y, Words["Start"], $"{_x} lx, {_y} %", new CurveWay(1, 1000), new CurveWay(0, 100))])" />
```

- **Dragging**: mouse, pen or finger takes the nearest handle within 24 px. `X` and `Y` come on a step and within the bounds, one move at a time; places passed while the page is busy are skipped, and the last one always comes. Put them in the draft; do not save on each. A drag reaches no further than the axis.
- **A finger** scrolls the page from everywhere but a handle.
- **Keyboard**: Tab goes to each handle in the order given. The arrows take one step, Page Up and Page Down ten, Home and End go to the lowest and highest. The last four go up and down where the handle does, and sideways with Shift.
- **A handle that bends the line** moves `Upright` only. Work out the bend from its new `Y`, keep the bend unrounded or fine, and place the handle on the line again. Leave it out while the line is flat.
- A handle keeps its `Id` for as long as it is drawn. One that leaves during a drag ends its moves.
- With more than four ticks across, a narrow graph shows the text of every other one, the last included. A band too narrow for its name shows none.

Never: writes the numbers as fields. Put the same values in ordinary fields beside the graph, for exact figures and for a page whose script did not load; there the keyboard still moves the handles.
