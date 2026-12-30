# Adaptive.Controls: values

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Changing a number.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Stepper` | `Value`*, `Text`*, `Label`*, `ValueChanged`, `Unit`, `Step` (1), `Min` (0), `Max`, `IsOwn` | a range spanning three decades is a number box, which refuses and never clamps |
| `PresetSlider` | `Options`* (`PresetChoice(Value, Label)`), `Value`, `ValueChanged` (`double?`, `null` asks for the default), `Inheritable`, `DefaultValue`, `AtDefault`, `DefaultLabel`, `Decimals` (0), `Unit`, `ShowStepWording`, `Label`, `AriaLabel`, `Mark`, `Mixed`, `FineAdjustable` | `FineAdjustable` is for brightness in per cent only |

`NumberEntry.Read(typed, min, max)` reads what was typed the way `Stepper` does.
