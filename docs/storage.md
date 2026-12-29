# Adaptive.Storage

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

`JsonDocumentStore`, the notes and `AtomicJsonFile`, in `Adaptive.Storage`.

## Settings document

`JsonDocumentStore<TDocument>` keeps one JSON file that several open pages may write. The app registers it.

```csharp
string stamp = store.StampOf(shown);                       // when the page opens
DocumentWriteResult result = store.Write(edited, stamp);   // when it saves

store.Change(d => d with { Limit = 80 }, store.StampOf(shown.Limit), d => d.Limit);   // one part alone
```

- `Written`; `Conflicted`: somebody else changed it since, nothing was written, offer a reload; `Refused`: the app's own `refuse` rule, its text in `Detail`; `Failed`: the file could not be read or written.
- **`Change` without a stamp overwrites** what another page saved in that part.
- `Detail` is not a sentence for a person. The app has the words for each status.
- `Read` gives a fresh copy. The previous file is kept as `.bak` and is read when the main one is damaged; `Fault` is set when neither can be read and the first-run document stands in.
- `TDocument` compares by its JSON, so it holds only what is saved. `Changed` is raised after each write.
- A `null` is written as `null`, so a choice a person removed is not read back as the property's default. An app that passes its own `options` decides this itself: `JsonNoteFile.CreateSerializerOptions()` leaves `null` out.
- One process writes the file. An edit made in it by a person is respected as another writer's.
- YAML is not handled, and neither is moving an old file format.

## Notes

For what the app remembers and a person never edits. Files land in `state/` beside the document, are flushed at stop, and a damaged one costs that note and nothing else.

```csharp
StateStore<Seen> notes = registry.Open(
	new StateStoreDeclaration<Seen>("last seen", "-seen.json", Version: 1, StateWritePolicy.Coalesced, s => s.Version, s => s.SavedAt),
	JsonNoteFile.CreateSerializerOptions(), logger);

Seen? held = notes.Restore(DateTimeOffset.UtcNow);
notes.Write(new Seen(1, DateTimeOffset.UtcNow, ...));
```

- `Coalesced` writes at most once a minute, `Immediate` at once. `Restore` answers `null` for a file from a newer version or from the future.
- Open every note before `ReportRestored`, which logs what each start found.
