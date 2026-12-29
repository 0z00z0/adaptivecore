# Adaptive.Overview

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

An **item** is what the app shows one of: a room, a device, a charger. After `AddAdaptiveApp`:

```csharp
builder.Services.AddAdaptiveOverviews();   // ChangeWords
```

The history behind a graph is registered as in [homeassistant.md](homeassistant.md). Put `@using Adaptive.Overview` in `_Imports.razor`.

No component reads the recorder, the record or the house: the page reads and hands in, and redraws itself when something changes.

## Components

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Tiles` | `Heading`*, `ChildContent`*, `Help` | the page writes the tiles, each with `@key` |
| `Tile` | `Name`*, `Address`*, `Big`*, `Look` (`Lit` `Dark` `Failed`), `BigNote`, `Second`, `SecondNote`, `Colour`, `Level` (1), `Chip`, `StoppedSince`, `Line`, `Graph`, `Under`, `Header` (`Stacked` `OneLine` `TwoLines`) | a press goes to `Address`; `Failed` replaces the figures; `Colour` is a CSS colour and only tints a `Lit` tile |
| `StatusCard` | `Name`*, `Big`*, `BigSub`*, `ChildContent`*, `LampStyle`, `StateChip`, `Class` | the head of an item's page; `LampStyle` is `--lampc:#fa0;--lvl:0.8` |
| `NowCard` | `Warnings`* (`NowCard.Warning(Key, Kind, Text, Help)`), `Facts`* (`(Label, Value)`), `ChildContent` | `Kind` is `warn` or `bad`; a phone hides the facts |
| `GraphView` | `Graph`*, `Under` | hidden from screen readers: the page says the value in words |
| `Timeline` | `Groups`*, `Window`*, `Now`*, `Heading`, `Note`, `Band`, `FoldAbove` (6) | quiet lanes fold into one line above `FoldAbove`; headings need more than one group |

## Graphs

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

## Timeline

`TimeWindow.Around(now, back, ahead, zone)`; `TimelineGroup(Heading, Lanes)`; `TimelineLane(Key, Name, Address, Stretches, Moments, Title, ChipKind, ChipWord, Warns)`; `ChipKind` is a `Chip` kind; `TimelineStretch(From, To, Kind, Colour, Title)` with `Kind` `On` `Fading` `Hand` `Held`; `TimelineMoment(At, Title)`, a tick in the past and a ring ahead. `TimelineLane.StretchesOf(states, now, state => ...)` makes stretches from recorded states; `null` from the function draws nothing.
