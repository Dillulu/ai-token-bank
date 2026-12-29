# QA handoff

With Liquid Glass on and Static wallpaper refraction off, play and pause a live wallpaper behind the idle widget. Check both sizes and move across displays. No lock-screen preview should appear. Toggle static refraction on a still wallpaper and back. Check solid mode and Windows High Contrast stay opaque. Hide email addresses before sharing screenshots.

Use the source ZIP in a fresh Windows 11 x64 directory. Keep real accounts and the live app folder out of the test. Start with the offline steps. Never include desktop screenshots, account data, personal folders or log excerpts in a report.

## Automated checks

```powershell
.\Build.ps1 -Test -Render
.\bin\Tests.exe
.\bin\Regression.exe
```

Review the downloaded source and build scripts before running them. Follow your organization’s PowerShell policy.

Expect exit code 0 from every command. Tests.exe exercises status-line parsing, resets, workspace mismatches, missing data, parallel writes and 112 renders at 100%, 125%, 150% and 200% scale. Regression covers truncated JSONL, bad counters, repeated and corrected checkpoints, custom profile locations, archive copies, forks, locked files and 1,800 partial or complete append checks. Additional regression checks cover one-token bars against ten billion tokens, window navigation, temporary file cleanup, account and plan changes, clock offsets, concurrent reads during 200 writes, and OpenCode databases generated in a temporary directory. Run twice. Check bin\previews for clipping, incorrect state changes and motion frames. Dimension checks alone cannot prove readability.

## Interactive demo

Use bin\Demo.exe from a build or Demo.exe from the QA ZIP. Quit the demo from its tray menu between cases. Each launch gets new temporary sample data. A second launch should reveal the existing demo. The demo removes its own temporary files on normal exit. It has a separate instance lock, no startup toggle, no real provider sync and no access to your account cache. Its header says DEMO.

| Launch option | What to check |
| --- | --- |
| No arguments | Four providers, seven Codex identities, all six tabs, month selection and graph hover. Browse accounts and return using Current. |
| --switch | A different current account appears first. Check the long address, ellipsis, privacy toggle and the active dot. |
| --empty | No sessions, no fake percentages and no crash on any tab. |
| --expired | Expired windows show dashes. No automatic refill. |
| --missing | No quota reports. Session totals remain available. |
| --light or --dark | Check legibility, switch Liquid Glass on and off, and inspect the outline. |
| --render | Generate sample images without opening a window. Each run overwrites its own named previews. Other PNGs are preserved. Check timestamps when comparing variants. |

Try rapid expand and collapse, paging while switching tabs, resizing the desktop, high contrast, reduced motion, dragging between screens, disconnecting a monitor, sleep and resume. Record the actual Windows build and scales. Check that the tray icon disappears on Quit and that idle CPU settles after animations. Measure the widget and any helper processes separately.

## Optional real-profile validation

Only the owner should run this step in a private environment. Audit.exe and Verify.py read local activity. Audit refreshes the private index and prints usage and model names. Quit the production widget first. Run bin\Audit.exe followed by python .\Verify.py if Python 3 is available. Verify.py checks Codex and Antigravity file counters before duplicate filtering. A skipped provider is untested. Never publish the output.

Validate OpenCode v1, v2, mixed migration, fork, WAL and malformed-row cases separately. Check real account changes, quota freshness and startup persistence on a clean Windows profile before claiming support. Avoid signing into any private account for demo tests.

## Startup and refresh

On a test profile, confirm startup is off initially. Enable it and verify a single interactive logon task for the current user, with no elevation, password, network requirement or time limit. Check the normal Run fallback where scheduling is restricted. Sign out and in, then check the tray, saved position and startup.json after the first refresh. A hidden launch records -1 for first paint. Turning startup off must remove the active registration. Disable it before moving the app.

Launch Codex after the widget. Test missing reports, one-window responses, conflicting login histories, plan changes, quota expiry and account changes without clicking the widget. Check an ordinary append, a rename and a deletion against a full refresh. Run the standalone verifier only on a private profile.

## Report format

Record scenario, expected result, observed result, reproducible steps, severity and whether the test used the demo or a real environment. Mark untested cases explicitly. Do not commit, push or publish anything as part of QA.
