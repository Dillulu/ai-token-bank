# AI Token Bank · Windows 11 x64 · v0.1.2-beta

This portable beta is unsigned. Windows may show “Unknown publisher” or a SmartScreen warning. Compare the ZIP’s SHA-256 with [SHA256SUMS.txt](https://github.com/Dillulu/ai-token-bank/releases/download/v0.1.2-beta/SHA256SUMS.txt) before opening the app. Stop if they differ.

```powershell
Get-FileHash .\AI-Token-Bank-Windows-x64.zip -Algorithm SHA256
```

Extract the entire ZIP and open TokenBank.exe. Keep ProviderSync.exe and Providers.txt beside it. No API key or installation is needed.

- Codex checks for fresh quota about every 30 seconds during activity. Logs checked and Quota as of show the local scan time and the latest quota report separately.
- Drag the header to move. Double-click to expand. Hover over the graph to inspect a day.
- Choose a provider for reported limits. A dash means a report is unavailable or expired. Local usage alone cannot establish a subscription quota. Read Providers.txt for details.
- Right-click the widget or tray icon to change appearance, hide email addresses, refresh or enable startup.
- Before moving or removing the folder, disable Start with Windows and choose Quit. Deleting the folder leaves the local cache in place. See [local data](SECURITY.md#local-data).

For live wallpapers, enable Liquid Glass and leave Static wallpaper refraction off. Windows High Contrast forces a solid background. Keep real account screenshots and logs private.
