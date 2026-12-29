# Adaptive.Activity

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The app's record of what it did, and the pages that show it. Put `@using Adaptive.Activity` in `_Imports.razor`.

No component reads the recorder, the record or the house: the page reads and hands in, and redraws itself when something changes.

## Components

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `ActivityList` | `Source`*, `Categories`*, `ItemsLabel`, `OnlyItem` | the activity page; `OnlyItem` is an item's id, for its own page |
| `RecentActivity` | `Reports`*, `Heading`, `Foot`, `AllAddress` (`activity`), `ShowAll` (true) | the last few on a start page; it shows the clock and no date |

## Activity record

`ActivityRecord<TReport>` keeps the newest 500 of the app's own report type; `ActivityJournal<TReport>` keeps them across a restart. Register both, and open the journal before `ReportRestored`:

```csharp
var record = new ActivityRecord<Report>(new ActivityJournal<Report>(registry, TimeProvider.System, logger, 500));
record.Record(report);
```

`TReport` has to survive JSON. The page is given an `IActivitySource` the app writes: `Capacity`, `Newest` (asked once a second), and `Read()`, which answers `ActivityRead(Reports, Newest)` with the reports newest first, from one read of the record. It is called on the page's thread, so words the report in the reader's language there: `ActivityReport(Sequence, At, ItemId, Item, Address, What, Why, Category, More)`, `ItemId` `null` for the whole house. `Categories` is a list of `ActivityCategory(Id, Label, Title, StartsHidden)`. The library merges and drops nothing.
