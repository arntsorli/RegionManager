# Technical debt and known limits

These are observations, not approved work.

| Observation | Impact / candidate next check |
| --- | --- |
| Device names can change when monitors reconnect. | Verify monitor identity and fallback behavior before implementing persistent layout selection. |
| WinEvent interception is asynchronous and produces a normal window after native maximize. | Measure flicker and validate real title-bar and keyboard input before expanding the experiment. |
| The test project exercises Core only. | Close the Windows smoke-test gaps listed in the [prototype guide](PROTOTYPE.md) before claiming broad compatibility. |
| Some elevated or custom windows cannot be positioned as expected; shortcuts are fixed. | Record behavior on representative applications and shortcut conflicts. |

See [roadmap](ROADMAP.md) for planned features and [Releasing](RELEASING.md) for current distribution constraints.
