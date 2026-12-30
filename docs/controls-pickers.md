# Adaptive.Controls: pickers

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Choosing an entity or a label from what Home Assistant has. What to offer comes from [pages-offers.md](pages-offers.md).

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `EntityPicker` | `Value`, `ValueChanged`, `Options`, `Others`, `CurrentAreaId`, `Lookup`, `NoneLabel`, `EmptyNote`, `Placeholder`, `Id` | with nothing to offer it is a text box |
| `EntityListPicker` | as `EntityPicker` with a list in `Value`, plus `EmptyLabel`, `AddLabel`, `AnyText`; no `NoneLabel` | |
| `LabelPicker` | `Value`, `ValueChanged`, `Options` (`LabelOption(Id, Name)`), `AllowNone` (true), `NoneLabel`, `EmptyNote`, `UnknownNote`, `Id` | stores the label's id |
| `EntityChooser` | `Text`*, `Picked`, `Options`, `Others`, `Value`, `Hint`, `NoneLabel`, `CurrentAreaId`, `AnyText`, `Id` | the button and list inside the two entity pickers |

`EntityPickList.Groups` puts options in groups by room, as the pickers show them.
