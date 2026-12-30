# Adaptive.Pages: what the pickers offer

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. The rest of `Adaptive.Pages` is in [pages.md](pages.md).

`EntityOffers`, scoped, from `AddAdaptiveOffers()`. The lists are `PickOption`, for the [pickers](controls-pickers.md):

- Entities, under their room: `InDomains(domains)`, `WithDeviceClass(domain, classes)`, `DatesAndTimes()` (date and time helpers, and sensors with device class `timestamp` or `date`). By room name, then name; those in no room last. Hidden ones are included.
- `RoomsToPick()`, under their floor, from the lowest floor up and by name on each; those on no floor last. A note on a room is the app's: `room with { Note = … }`. Give the picker `AnyText`, since a room's id has no domain.
- `Labels()`, by name. Give the picker `CanType="false"`.
- `Lookup`: the name of any entity, and whether it is there. For entities only: rooms and labels are all in their lists.
- `EmptyNote(text)`: that Home Assistant is not answering while that is why the list is empty, else `text`, the app's own words for where the thing is made.

For other uses:

- `Rooms()`, as `RoomOption(Id, Name, FloorId, FloorName)`, in the order of `RoomsToPick()`.
- `ChoicesOf(id)`: the choices of a `select` or `input_select`, empty for any other entity. `StateOf(id)`: what an entity stands on, `null` when unknown or unavailable.
- `DeviceClassesIn(domain)`, `NameOf(id)`. `Knows(id)`: no for every entity while the house is unread, where `Lookup` answers yes.

An unread house gives empty lists. Nothing is kept between two questions, so a room renamed in Home Assistant is right the next time the page asks. It does not redraw a page: ask again when `CoreConnection.SomethingChanged` or `HomeAssistantLink.Changed` says so. The page host registers no offers: give the pickers made-up lists there.
