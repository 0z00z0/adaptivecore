# Adaptive.Controls

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The controls a setting is changed with, the pickers and the themes. Reference it and put `@using Adaptive.Controls` in `_Imports.razor`. The stylesheets reach a page through `AdaptiveHead` in [pages.md](pages.md).

## Components

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Fold` | `Id`*, `Title`*, `ChildContent`*, `Open` (false), `OpenChanged`, `Summary`, `Count`, `CountTitle`, `BangKind`, `BangTitle`, `Class` | |
| `Row` | `Label`*, `Value`*, `ChildContent`*, `Help`, `Severity`, `IsOwn`, `DefaultText`, `IsWide`, `IsPer`, `IsEditing`, `OnToggleEdit`, `OnRevert` | inside `<div class="rows">`; `DefaultText` with `IsOwn` shows the way back |
| `Pair` | `Name`*, `Word`*, `WordKind`* (`on` `ok` `off` `plain`), `Options`*, `Current` (0), `OnSelect`, `Help`, `ShowStatus` (true) | |
| `Info` | `Label`*, `ChildContent`, `Severity` (`Neutral` `Warn` `Bad`) | draws nothing without content; one open at a time |
| `Chip` | `Kind`* (`auto` `dim` `hand` `idle` `ok`), `Word`*, `Bare` | the kind without `st-`; any other gives a chip with no colour |
| `Bang` | `Kind`* (`warn` `bad`), `Title`* | |
| `Stepper` | `Value`*, `Text`*, `Label`*, `ValueChanged`, `Unit`, `Step` (1), `Min` (0), `Max`, `IsOwn` | a range spanning three decades is a number box, which refuses and never clamps |
| `PresetSlider` | `Options`* (`PresetChoice(Value, Label)`), `Value`, `ValueChanged` (`double?`, `null` asks for the default), `Inheritable`, `DefaultValue`, `AtDefault`, `DefaultLabel`, `Decimals` (0), `Unit`, `ShowStepWording`, `Label`, `AriaLabel`, `Mark`, `Mixed`, `FineAdjustable` | `FineAdjustable` is for brightness in per cent only |
| `EntityPicker` | `Value`, `ValueChanged`, `Options`, `Others`, `CurrentAreaId`, `Lookup`, `NoneLabel`, `EmptyNote`, `Placeholder`, `Id` | with nothing to offer it is a text box |
| `EntityListPicker` | as `EntityPicker` with a list in `Value`, plus `EmptyLabel`, `AddLabel`, `AnyText`; no `NoneLabel` | |
| `LabelPicker` | `Value`, `ValueChanged`, `Options` (`LabelOption(Id, Name)`), `AllowNone` (true), `NoneLabel`, `EmptyNote`, `UnknownNote`, `Id` | stores the label's id |
| `EntityChooser` | `Text`*, `Picked`, `Options`, `Others`, `Value`, `Hint`, `NoneLabel`, `CurrentAreaId`, `AnyText`, `Id` | the button and list inside the two entity pickers |
| `ThemeSelect` | none | already inside the layout |

The class `sr-only` hides a text from the screen and leaves it to screen readers.

A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.

## Helpers

`NumberEntry.Read(typed, min, max)`; `EntityPickList.Groups`; `TransientMessage.For(text, from, lingers)`; `JsFault.IsSurvivable(e)` in the `catch` around every script call.
