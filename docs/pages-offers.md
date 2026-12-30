# Adaptive.Pages: what the pickers offer

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide. The rest of `Adaptive.Pages` is in [pages.md](pages.md).

`EntityOffers`, scoped, from `AddAdaptiveOffers()`:

- Entities, as `EntityOption(EntityId, FriendlyName, AreaName, AreaId)`: `InDomains(domains)`, `WithDeviceClass(domain, classes)`, `DatesAndTimes()` (date and time helpers, and sensors with device class `timestamp` or `date`). Hidden ones are included.
- `Rooms()`, as `RoomOption(Id, Name, FloorId, FloorName)`: by floor level, then name; rooms on no floor last.
- `ChoicesOf(id)`: the choices of a `select` or `input_select`, empty for any other entity. `StateOf(id)`: what an entity stands on, `null` when unknown or unavailable.
- `DeviceClassesIn(domain)`, `Labels()`, `NameOf(id)`, `Knows(id)`, `Lookup`.

An unread house gives empty lists. Nothing is kept between two questions, so a room renamed in Home Assistant is right the next time the page asks. It does not redraw a page: ask again when `CoreConnection.SomethingChanged` or `HomeAssistantLink.Changed` says so. The page host registers no offers: give the pickers made-up lists there.
