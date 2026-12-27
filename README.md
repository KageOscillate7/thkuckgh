# PC Tweaker

A small Windows 10/11 app that applies gaming tweaks and can undo them. Nothing to install.

1. Double-click `build.cmd` to create `PCTweaker.exe`.
2. Open `PCTweaker.exe` and accept the administrator prompt.
3. Tick what you want and click **Apply**. **Undo** restores the original values.

- **Tweaks:** highest refresh rate, background recording, Game Mode, GPU scheduling, Windows ads and suggested apps, and Memory Integrity (weakens security, not recommended).
- **Startup apps:** stop apps from opening with Windows.
- **Do it yourself:** steps that belong in the BIOS, a game, the router or the hardware.

Languages: English, Deutsch, Español, Français, Português, Русский. The app follows the Windows language; change it from the menu in the top right corner. To add one, copy `src/Lang.en.cs`, translate it and register it in `src/Lang.cs`.

Undo data is stored in `HKLM\SOFTWARE\PCTweaker\Backup`, so undo tweaks before deleting the app if you want the old settings back.

Developers: `./build.sh` builds and runs the tests with Mono.
