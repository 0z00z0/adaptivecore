# Adaptive.Hosting

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The app's start and its sign-in are in [adopting.md](adopting.md). `Adaptive.Hosting` also holds what closes a page to an account and what lets another address frame the pages.

- **Every page is closed to an account without settings access** unless it has `@attribute [OpenToEveryAccount]` or is listed in `OpenAddresses`, as in [pages.md](pages.md). **Closing a page does not protect a write**: handlers ask `SettingsAccess` themselves.
- `AppVersion.Text` is the running app's version, `Token` what makes an asset address new.

## Pages inside a frame

The pages refuse to be shown in a frame on another origin unless `AdaptiveAppSettings.FramedBy` names it. `UseAdaptiveApp` does the rest; an app adds no call. Default: none, and no header changes.

- `FramedBy` is `Func<IServiceProvider, IEnumerable<string?>>`, asked for each response that carries a frame header, so a saved change holds at once. Resolve singletons only, keep it quick, and do not throw.
- An address counts by its scheme, host and port; a path is dropped. Anything but `http` and `https` is left out without a warning, so a settings page checks each entry with `EmbedOrigin.TryRead(value, out origin)`. `EmbedOrigin.ReadAll` gives the origins of a whole list, without duplicates.
- While one address counts, `frame-ancestors` of `Content-Security-Policy` becomes `'self'` and those origins, other directives staying, and `X-Frame-Options` is removed. A response with neither header is left alone.
- It never signs the framed reader in: the request still has to arrive through the ingress.

## Components

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `SettingsOnly` | `ChildContent`, `Otherwise` | draws nothing until the account is known |
| `ToTheStart` | none | already inside the router |
