# Adaptive.Controls: rows and lists

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Settings in rows, and parts of a page that open.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `Fold` | `Id`*, `Title`*, `ChildContent`*, `Open` (false), `OpenChanged`, `Summary`, `Count`, `CountTitle`, `BangKind`, `BangTitle`, `Class` | |
| `Row` | `Label`*, `Value`*, `ChildContent`*, `Help`, `Severity`, `IsOwn`, `DefaultText`, `IsWide`, `IsPer`, `IsEditing`, `OnToggleEdit`, `OnRevert` | inside `<div class="rows">`; `DefaultText` with `IsOwn` shows the way back |
