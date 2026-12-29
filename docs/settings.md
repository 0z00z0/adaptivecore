# Adaptive.Settings

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

The parts of a settings page that save and guard a change. Put `@using Adaptive.Settings` in `_Imports.razor`.

Never, for every component: reads or writes a settings document, calls an action, or keeps a value the page did not hand back to it. Values are controlled: bind them.

| Component | Parameters (`*` required; default) | Note |
|---|---|---|
| `SaveBar` | `Visible`*, `Clock`*, `Busy`, `Problem`, `Confirmation` (`TransientMessage`), `OnSave`, `OnDiscard` | never decides `Visible`: redraw the page when a confirmation runs out |
| `LeaveGuard` | `Unsaved`*, `Question` | asks on a link and on a reload; leaves when the browser cannot answer |

A text left unset is the library's own, in the reader's language. Wording for a person is the caller's everywhere else.
