# PC Tweaker

A small Windows 10/11 app that applies gaming and background tweaks and can undo them. Nothing to install.

1. Double-click `build.cmd` to create `PCTweaker.exe`.
2. Open `PCTweaker.exe` and accept the administrator prompt.
3. Tick what you want and click **Apply**. **Undo** restores the original values.

- **Tweaks:** refresh rate, background recording, Game Mode, GPU scheduling, windowed games, power throttling, mouse acceleration, Sticky Keys, transparency, animations, menu delay, and Memory Integrity (weakens security, not recommended).
- **Games:** one button each to optimize Fortnite (Performance Mode and low meshes, Reflex, FPS limit, low effects) and Dota 2 (FPS limit, Reflex, no costly effects, for every Steam account on the PC), and one to restore the previous settings. It edits only the settings files behind the games' own video menus, never game programs, and only while the game is closed. Game icons are read from the installed games and are not included here.
- **Background:** search indexing, telemetry, compatibility scan, Windows AI service, File Explorer preloading, Store apps and their updates, Edge, web search, update sharing, activity history, maps, location, printing, network card and USB/PCIe power saving, Fast Startup, driver updates, reminders and Windows suggestions.
- **Startup apps:** stop apps from opening with Windows.
- **Do it yourself:** steps that belong in Windows Settings, the BIOS, a game, the router or the hardware. Problems the app can detect come first in orange: a single RAM stick, Resizable BAR off (NVIDIA), a 100 Mbps network link and a nearly full Windows drive.

Languages: English, Deutsch, Español, Français, Português, Русский. The app follows the Windows language; change it from the menu in the top right corner. To add one, copy `src/Lang.en.cs`, translate it and register it in `src/Lang.cs`.

Undo data is stored in `HKLM\SOFTWARE\PCTweaker\Backup`, so undo tweaks before deleting the app if you want the old settings back.

Developers: `./build.sh` builds and runs the tests with Mono.

## Left out on purpose

| Popular tweak | Why |
| --- | --- |
| Disabling SysMain, Error Reporting or Diagnostic Policy | [Microsoft advises against it](https://learn.microsoft.com/en-us/windows/iot/iot-enterprise/optimize/services) |
| Disabling Xbox, Wallet, Phone, Retail Demo and similar services | They start only when needed, so there is little to gain |
| `Win32PrioritySeparation` | Tests disagree: `0x28` helped in [one](https://latence.app/en/benchmarks/windows-11) and raised input delay in [another](https://wiki.boosterx.org/en/windows-research/scheduler/win32-priority-separation/) |
| Forced timer resolution, disabled CPU idle states | [Measured slower](https://latence.app/en/benchmarks/windows-11) |
| Disabling overlays (MPO) | The old value is [reported to be ignored on Windows 11 25H2](https://github.com/RedDot-3ND7355/MPO-GPU-FIX/issues/26); the new one [caused crashes for some](https://github.com/ChrisTitusTech/winutil/issues/4896) |
| `SvcHostSplitThresholdInKB` | One guide [reports a boot loop](https://github.com/omnibot007/win-latency-guide/blob/main/docs/TWEAK-REFERENCE.md) |
| `NetworkThrottlingIndex`, `SystemResponsiveness`, TCP tweaks | [No reliable gain](https://gamerent.com.ua/en/guides/windows-gaming-tweaks-what-works) |
| Disabling Defender, Windows Update or the page file | Security and stability risk |
| Widgets switch | [Windows blocks programs from changing it](https://kb.omnissa.com/s/article/6001577), so it is under Do it yourself |
| Dota 2 `-novid`, `-dx11`, `-map dota`; Fortnite `-USEALLAVAILABLECORES`, `-NOTEXTURESTREAMING`, DirectX 11 | [Undocumented, already the default, or removed](https://novatuned.com/games/dota-2), [same for Fortnite](https://novatuned.com/games/fortnite) |
| Fortnite `Engine.ini` commands | [Reported to be ignored by the game](https://fortnitenerds.com/hardware/gameusersettings-ini-optimization/) |
| Native NVMe driver | [Microsoft blocked the registry switch](https://www.tomshardware.com/software/windows/microsoft-blocks-the-registry-hack-trick-that-unlocked-native-nvme-performance-on-windows-11); [official support is coming](https://www.tomshardware.com/pc-components/ssds/microsoft-to-bring-native-nvme-driver-to-windows-11-dramatically-improving-ssd-performance-and-reducing-cpu-usage-new-driver-ships-alongside-improvements-for-slc-drives-to-windows-insiders) |
| Network interrupt moderation off, TCP BBR2 | [Measured worse](https://latence.app/en/benchmarks/ethernet) |
