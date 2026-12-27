# PC Tweaker

A small Windows 10/11 app that applies gaming and background tweaks and can undo them. Nothing to install.

1. Double-click `build.cmd` to create `PCTweaker.exe`.
2. Open `PCTweaker.exe` and accept the administrator prompt.
3. Tick what you want and click **Apply**. **Undo** restores the original values.

- **Tweaks:** refresh rate, background recording, Game Mode, GPU scheduling, windowed games, power throttling, mouse acceleration, Sticky Keys, transparency, animations, menu delay, and Memory Integrity (weakens security, not recommended).
- **Background:** search indexing, telemetry, compatibility scan, widgets, Windows AI service, Store apps, Edge, web search, update sharing, maps, location, printing, Fast Startup, driver updates, and Windows suggestions.
- **Startup apps:** stop apps from opening with Windows.
- **Do it yourself:** steps that belong in Windows Settings, the BIOS, a game, the router or the hardware.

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
