<h1 align="center">AI Token Bank</h1>
<p align="center">See how many tokens you used today and how much quota you have left.</p>
<p align="center">
  <a href="https://github.com/Dillulu/ai-token-bank/releases"><img src="https://img.shields.io/github/downloads/Dillulu/ai-token-bank/AI-Token-Bank-Windows-x64.zip?displayAssetName=false&amp;label=Windows%20downloads&amp;color=ff914d" alt="Windows ZIP downloads across all releases"></a>
  <a href="https://github.com/Dillulu/ai-token-bank/releases/tag/v0.1.2-beta"><img src="https://img.shields.io/github/v/release/Dillulu/ai-token-bank?include_prereleases&amp;label=release&amp;color=789bf5" alt="Latest release including betas"></a>
  <a href="https://github.com/Dillulu/ai-token-bank/actions/workflows/windows.yml"><img src="https://img.shields.io/github/actions/workflow/status/Dillulu/ai-token-bank/windows.yml?branch=main&amp;label=Windows%20build" alt="Windows build status"></a>
  <a href="https://github.com/Dillulu/ai-token-bank/stargazers"><img src="https://img.shields.io/github/stars/Dillulu/ai-token-bank?style=flat&amp;color=ffbd65" alt="GitHub stars"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Dillulu/ai-token-bank?color=75c8ad" alt="MIT license"></a>
</p>

<p align="center">
  <img src="https://raw.githubusercontent.com/Dillulu/ai-token-bank/main/docs/launch.webp" width="756" alt="AI Token Bank launch reel showing daily token use and remaining session and weekly quotas">
</p>

<p align="center">
  <strong><a href="https://github.com/Dillulu/ai-token-bank/releases/download/v0.1.2-beta/AI-Token-Bank-Windows-x64.zip">Download for Windows 11 x64</a></strong> ·
  <a href="https://github.com/Dillulu/ai-token-bank/releases/tag/v0.1.2-beta">Beta notes</a> ·
  <a href="#provider-support">Providers</a> ·
  <a href="SECURITY.md">Privacy</a>
</p>

<p align="center">
  <a href="docs/screenshots/compact.png"><img src="docs/screenshots/compact.png" width="46%" alt="Compact widget with four providers and Codex session and weekly balances"></a>
  <a href="docs/screenshots/scrub.png"><img src="docs/screenshots/scrub.png" width="46%" alt="Hovering over December 23 reveals 4,280,363 tokens"></a>
</p>

<p align="center"><em>Hover over the graph to read a day’s total. Select a provider to check its limits.</em></p>

AI Token Bank reads local activity from **Codex, Antigravity, Claude Code and OpenCode**. It sits in the top-right corner of your desktop. Double-click the header when you want the details.

## Inside the widget

These screenshots come from the Windows app’s demo mode. All accounts, usage figures and backgrounds are examples. Select an image to see it at full size.

| **Usage** | **Limits** | **Accounts** |
| :---: | :---: | :---: |
| [![Usage tab showing fresh input, cache reads and output](docs/screenshots/Usage.png)](docs/screenshots/Usage.png) | [![Limits tab showing 83% of the session and 88% of the week remaining](docs/screenshots/Limits.png)](docs/screenshots/Limits.png) | [![Accounts tab showing the current Codex login highlighted in mint](docs/screenshots/Accounts.png)](docs/screenshots/Accounts.png) |
| See how much input came from cache. | Check remaining quota and reset times. | Compare plans and find the active login. |

| **Models** | **Recent** | **Months** |
| :---: | :---: | :---: |
| [![Models tab showing a ranked list of models by token count](docs/screenshots/Models.png)](docs/screenshots/Models.png) | [![Recent tab showing recent sessions with dates and token counts](docs/screenshots/Recent.png)](docs/screenshots/Recent.png) | [![Months tab showing daily bars and active days for each month](docs/screenshots/Months.png)](docs/screenshots/Months.png) |
| Find the models behind your total. | Trace a spike back to a session. | Pick a month to revisit its activity. |

<details>
<summary><strong>Appearance</strong> · Liquid Glass on a light wallpaper and solid mode</summary>

<p align="center">
  <a href="docs/screenshots/light.png"><img src="docs/screenshots/light.png" width="46%" alt="Liquid Glass on a light demo wallpaper"></a>
  <a href="docs/screenshots/solid.png"><img src="docs/screenshots/solid.png" width="46%" alt="The same limits view with Liquid Glass disabled"></a>
</p>

Right-click the widget or its tray icon to toggle <strong>Liquid Glass</strong>, hide email addresses or keep the widget on top.

Liquid Glass shows the moving desktop directly. Leave **Static wallpaper refraction** off for live wallpapers. Turn it on for the still-image effect shown above.
</details>

## Get started

> [!IMPORTANT]
> **v0.1.2-beta is unsigned on Windows.** You may see “Unknown publisher” or a SmartScreen warning. Check the download before running it. If you’re unsure, leave it closed and [review the source](#build-and-test).

1. Download the [portable ZIP](https://github.com/Dillulu/ai-token-bank/releases/download/v0.1.2-beta/AI-Token-Bank-Windows-x64.zip) and [SHA256SUMS.txt](https://github.com/Dillulu/ai-token-bank/releases/download/v0.1.2-beta/SHA256SUMS.txt).
2. Run this command in the download folder. Compare the full hash with the one in `SHA256SUMS.txt`. If they differ, stop.
   ```powershell
   Get-FileHash .\AI-Token-Bank-Windows-x64.zip -Algorithm SHA256
   ```
3. Extract the whole ZIP to a folder you’ll keep. Open **TokenBank.exe**. Leave **ProviderSync.exe** and **Providers.txt** beside it.

No installer, administrator access or API key is required. Drag the header to move the widget. Pick **Today**, **7 days**, **30 days** or **All time** from the period menu.

**Start with Windows** is off by default. The tray menu can enable a visible logon task for your Windows account. If scheduling is restricted, the app uses the user startup list. Turn startup off and choose **Quit** before moving the folder. To uninstall, then delete the extracted folder. [Local data](SECURITY.md#local-data) stays on your PC until you remove it.

## Provider support

| Provider | What counts toward usage | Where limits come from |
| --- | --- | --- |
| Codex | Changes in cumulative totals from local and archived sessions | Supported Codex desktop versions can report the active login, plan and quotas. A mint dot marks the verified login. |
| Antigravity | Step counts from local transcripts and supported archives | The reader needs an accessible English Usage panel. Arrows browse model groups. Account identity is unavailable. |
| Claude Code | Local assistant messages, including cache reads and writes | The optional [status-line adapter](Providers.txt) supplies reports. |
| OpenCode | Local v1 and v2 SQLite records, including committed WAL pages | Local records don’t reveal a subscription quota. |

**When does Codex refresh?** During active use, new token counts or quota reports trigger a check about every 30 seconds. After a quiet period, the next change prompts a check within a few seconds. With both limits available and no new activity, the widget checks every five minutes or near a reset. **Logs checked** shows when local files were last scanned. **Quota as of** shows the newest report for the selected account. Session and weekly readings can arrive separately.

**Why is my quota blank?** A dash means the report is missing or expired. Codex retries automatically. If a session spans several logins, the widget hides conflicting reports it can detect. Use the arrows to browse saved reports and **Current** to return to the verified login. Browsing leaves your provider signed in to the same account. Check the report time on older accounts.

**Why might my totals differ from a bill?** The widget adds fresh input, cache reads and output. Output already includes reasoning. It skips mirrored T3 activity and can only count calls recorded locally. Day and model breakdowns can be approximate when only a session total is available. The history filter leaves current limits unchanged. API value and cache savings are estimates based on a partial price list.

## Privacy

The widget stores counters, timestamps, model names and hashed identifiers locally. Windows protects a separate account identity cache. The installed Codex client may contact Codex for a quota report. Read [how the widget handles data](SECURITY.md) before sharing screenshots. Hiding email addresses still leaves usage and model names visible.

## Build and test

Use 64-bit PowerShell on Windows 11 with .NET Framework 4.8. The build uses the Windows Framework compiler and local assemblies.

```powershell
.\Build.ps1 -Test -Render
.\bin\Demo.exe
```

**Demo.exe** uses generated accounts, a sample wallpaper and a temporary data folder. Look for **DEMO** in the header. The render command writes previews to `bin\previews`. See the [QA checklist](docs/QA.md) and [packaging guide](docs/RELEASE.md).

Found a bug? [Open an issue](https://github.com/Dillulu/ai-token-bank/issues/new) with your Windows version, scaling and steps to reproduce it. Use demo screenshots. Keep account details and logs private.

## License and credits

[MIT](LICENSE). The widget is free to use, modify and redistribute. Include the copyright and permission notice with copies or substantial portions. AI providers charge separately under their own plans.

The native Windows interface takes interaction ideas from [Glow Widgets](https://21st.dev/@emiralbayrak038/components/glow-widgets) and [Draggable Widget Grid](https://21st.dev/@carolinaraulino/components/draggable-widget-grid).
