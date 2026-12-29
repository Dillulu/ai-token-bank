# Privacy and security

## Running the widget

TokenBank.exe runs as the signed-in Windows user. It reads supported session files with shared access and queries an in-memory copy of the OpenCode database. Tools can put conversation text, file paths and other private data in these files. Keep the files private.

The widget uses the Codex login file's modification time to notice changes. It requests account metadata and usage from the supported, installed Codex app server. The server may use its own authenticated network connection. The widget does not ask you for API keys. ProviderSync.exe can read the Antigravity Usage panel through Windows accessibility APIs. Its optional Claude adapter reads JSON on standard input. Never send it a real payload for a public test.

Liquid Glass shows whatever is behind the widget, including other windows when Always on top is enabled. Only optional static refraction reads a local wallpaper file. Neither mode captures the screen. Hide email addresses affects the display only. Usage, model names, plans, wallpaper colors and timestamps may still identify someone.

## Local data

Treat the whole %LOCALAPPDATA%\AI-Token-Bank directory as private.

- The index contains counters, model names, times, hashed identity references and usage snapshots. Hashes can still link sessions.
- identity.dpapi contains cached account metadata and uses Windows DPAPI for the current user. Other software running as that user may also be able to read it.
- window.json, quota snapshots and errors.log are ordinary local files. startup.json holds just the latest startup timestamp, launch mode and elapsed times for initial paint, cache load and refresh.
- Start with Windows is optional. The visible AI Token Bank logon task runs the local executable with --login only for the signed-in user at normal privilege. It stores no password. If scheduling is unavailable, the widget can use the current user's Run entry. Turn startup off before moving the folder.
- Quit the widget before clearing data. Removing the cache loses local preferences, saved reports and account numbering. Original provider logs stay in place. Eligible data can be recreated on the next launch.

## Testing and reporting

Use the demo from a source build or QA package and synthetic fixtures to reproduce an issue. Provide build version, Windows version, scale, steps and expected versus observed behavior. Share cropped demo renders only. Do not post real logs, credentials, account files, full desktop captures, provider responses, crash dumps or personal paths. For a sensitive finding, contact the maintainer privately before opening a public issue.

The packaging script uses exact file lists and scans for common credential patterns. This check cannot recognize every possible secret. Inspect the actual archive contents and any staged Git changes before sharing.
