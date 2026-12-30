# Adaptive.Controls: pickers

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. What every control does alike is in [controls.md](controls.md).

Choosing an entity, a room or a label. What to offer, and why there is nothing, comes from [pages-offers.md](pages-offers.md).

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `PickOne` | `Value`, `ValueChanged` or `Send`, `NoneLabel`, `Prompt`, and those of both | a button with what is chosen, which opens the list |
| `PickSeveral` | `Value` (never `null`), `ValueChanged` or `Send`, `EmptyLabel`, `AddLabel`, and those of both | chips, each with a remove button, and a button that opens the list. A change gives the whole new list |
| `Picker` | `Text`*, `Picked`, `Value`, `Hint`, `NoneLabel`, `StaysOpen`, `IsLocked`, `DescribedBy`, and `Id`, `Label`, `Options`, `Others`, `CurrentGroupId`, `CanType`, `AnyText` | the button and list inside the two. It keeps no value and sends nothing |

Of both:

- `Options`, `Others`: `PickOption(Id, Name, GroupId, GroupName, Note)`. `Id` is what is stored. `Note` is the app's line under the name, such as that a room lacks something. `Others` stand behind "Show all", and behind "Show … more" in a search. No id twice in one list.
- `CurrentGroupId`: the group listed first. The rest keep the order offered, those in no group come last under "Other", and where nothing has a group there are no headings.
- `Lookup`: `PickLookup(Name, Knows)`, for a chosen id outside the lists. **Give it wherever the lists hold less than all there is**, as entities do (`EntityOffers.Lookup`): without it a choice that is not listed is marked "No longer there". `Knows` answers yes while nobody can tell.
- `CanType` (true): an id no list has may be typed, and the ids are shown. Turn it off for labels. `AnyText` (false): an id is any one word, as a room's or an address; otherwise it reads `domain.name`.
- `EmptyNote`: why there is nothing to offer and where such a thing is made. `""` says nothing. `Placeholder`: an example of an id, in the text field.
- `Id`, for a `<label for>`; or `Label`, the name for a screen reader where there is no such label. One of the two is needed.
- `Send`, `Why`: as for every control.

What they do:

- **`NoneLabel`** gives `PickOne` a first row for none, given as `null`. Without it one has to be chosen, and an emptied text field gets its value back. `Prompt` is what the button says while nothing is chosen, where that is not `NoneLabel`; without either it is "(none)".
- **The search** takes several words, each found in the name, the group or the id. Enter takes the only match, or an exact id. The first 100 matches are drawn, and a row beneath draws 100 more.
- **`PickSeveral`** does not offer what is chosen, and keeps the list open after a choice. A refusal closes it. A typed id needs "Add".
- **With nothing to offer** there is a text field, in `PickSeveral` with "Add"; so `PickSeveral` with `AnyText` and no lists is a list of addresses. With `CanType` off there is only `EmptyNote`, and in `PickOne` what is chosen.
- **A chosen id that is gone** stays, marked "No longer there", until another is chosen or it is removed. With no lists and no `Lookup`, nothing is marked.

They never check that a typed id exists, and never order what is offered.

`PickList` holds the rules behind the list, for a list of the app's own: `Groups`, `First`, `Beyond`, `TypedId`, `NameOf`, `IsGone`.
