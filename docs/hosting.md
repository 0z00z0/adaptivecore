# Adaptive.Hosting

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The app's start and its sign-in are in [adopting.md](adopting.md). `Adaptive.Hosting` also holds what closes a page to an account.

- **Every page is closed to an account without settings access** unless it has `@attribute [OpenToEveryAccount]` or is listed in `OpenAddresses`, as in [pages.md](pages.md). **Closing a page does not protect a write**: handlers ask `SettingsAccess` themselves.
- `AppVersion.Text` is the running app's version, `Token` what makes an asset address new.

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `SettingsOnly` | `ChildContent`, `Otherwise` | draws nothing until the account is known |
| `ToTheStart` | none | already inside the router |
