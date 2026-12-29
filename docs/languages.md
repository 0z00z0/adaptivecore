# Adaptive.Languages

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

- The browser decides, by language and not region; `no`, `nb` and `nn` all give `nb-NO`. Home Assistant's own language setting is not visible to an app.
- The app's texts are its own `.resx` files: `Words.resx` in en-GB and `Words.nb-NO.resx`, read with `IStringLocalizer<Words>`. The class `Words` has to be in the namespace that matches the file's folder, or every text shows as its key.
- **A redraw asked for on a background thread is in the process's language, not the reader's.** A page keeps the reader's in a field and draws with it; the library's own components do the same.

```csharp
private readonly ReaderCulture _reader = new();

private void Redraw() => _ = InvokeAsync(() => _reader.Run(StateHasChanged));
```

- `Adaptive.Controls`, `Pages`, `Settings`, `Activity`, `Overview` and `Card` bring their own texts in both languages; the other projects hold no text for a person. Log lines are English.

## Numbers

`InvariantNumber.Format(value, decimals)` for attributes, CSS and JSON; `DisplayRounding.Whole` and `WholeLit`.
