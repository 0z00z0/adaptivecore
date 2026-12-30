# Adaptive.TestHost

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

A console project in the app's `tools` folder, SDK `Microsoft.NET.Sdk.Web`, referencing the pages and `Adaptive.TestHost`:

```csharp
return TestPageHost.Run<ExampleRoot>(args, settings, builder => { /* a made-up house */ });
```

The app registers its `AdaptiveMenu` here too. http://localhost:5299, or `--port`; `--account ordinary` for an account that may not change settings; `--language nb-NO`; `--wait starting` or `unreachable`. `TimeWords` is registered, in the machine's zone. It never contacts Home Assistant, and the notices, `CoreConnection`, `TheHouseAsItIs`, `StateStoreRegistry`, `OwnCommands`, `Logbook` and the logs are not registered: an `ActivityRecord` there has no journal.

- **A page that is drawn is not a page that works.** Check that `window.Blazor` exists in the browser.
- `blazor.web.js` answers 404 when an app is run from its build output outside Development. Publish it first, or use the page host.
