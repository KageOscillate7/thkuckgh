# Research notes and references

Each candidate is listed with what the source actually says, why it is or is not relevant to
these two machines, and its risk. "Measured" results live in the per-system `benchmarks/`
folders; everything here is expectation until a benchmark record says otherwise.

## Windows

| Topic | What the source says | Relevance / decision |
|---|---|---|
| MMCSS `SystemResponsiveness` | CPU share guaranteed to low-priority tasks while MMCSS threads run; default 20; rounded down to a multiple of 10; values below 10 are clamped to 20; 100 disables MMCSS. [Microsoft Learn: MMCSS](https://learn.microsoft.com/en-us/windows/win32/procthread/multimedia-class-scheduler-service) | Only affects threads that register with MMCSS (audio, some game threads). The popular "set it to 0" advice is clamped back to 20. Candidate value 10, needs reboot + in-game A/B. |
| `NetworkThrottlingIndex` | Not described on the MMCSS page. Commonly documented behaviour: non-multimedia traffic limited to 10 packets/ms while multimedia plays. | 10 packets/ms of 1500-byte frames is about 120 Mbit/s. Desktop link is 100 Mbit/s, so it cannot bind: rejected there. Laptop: unassessed. |
| `Win32PrioritySeparation` | 6-bit field: quantum length, fixed/variable, foreground boost. Client default 2 = short, variable, 3:1. | 0x26 encodes the same behaviour explicitly. Rejected as a no-op. |
| Game Mode / background recording | Microsoft recommends Game Mode on; background capture has a performance cost. [Windows gaming settings](https://support.microsoft.com/en-us/windows/hardware/display-graphics/optimizations-for-windowed-games-in-windows-11) covers the related flip-model optimisation for windowed DX10/11 games. | Desktop already has Game Mode on, capture off, windowed-game optimisation on (`SwapEffectUpgradeEnable=1`). Kept as baseline. |
| Hardware-accelerated GPU scheduling | Moves GPU scheduling into the GPU; prerequisite for DLSS Frame Generation. | RTX 3060 has no Frame Generation, so benefit is game-dependent: candidate, reboot + A/B. RTX 4050 laptop: required for Frame Generation. |
| Memory integrity / VBS | Hypervisor-enforced code integrity; a security feature with a game-performance cost that varies by title. [Microsoft Learn: memory integrity](https://learn.microsoft.com/en-us/windows/security/hardware-security/enable-virtualization-based-protection-of-code-integrity) | Desktop: memory integrity is already off, but the hypervisor still runs because Hyper-V, WSL and Virtual Machine Platform are installed. Removing them would break WSL/Docker-style workflows, so this is a user decision, not a tweak. |
| USB selective suspend | Power setting that lets idle USB devices be suspended. | Enabled on the desktop even under High performance. Low risk to disable on AC; benefit only if a device shows wake-up lag. |

## Measurement tools

| Tool | Use | Notes |
|---|---|---|
| WinSAT (`winsat cpuformal`, `mem`, `diskformal`, `-xml`) | CPU, memory bandwidth, storage throughput | Built in; XML output is language-neutral (this PC runs a Russian UI). |
| xperf `-on PROC_THREAD+LOADER+DPC+INTERRUPT`, `-a dpcisr` | DPC/ISR counts and duration histograms per driver | Windows Performance Toolkit. Histogram buckets: maxima are bucket upper bounds, not exact values. |
| PresentMon console | Frame times, 1% / 0.1% lows, display and input-to-photon estimates | Options `--process_name --timed --terminate_after_timed --output_file --no_console_stats --stop_existing_session`; columns `MsBetweenPresents`, `DisplayLatency`, `MsClickToPhotonLatency`, `MsAllInputToPhotonLatency`, `MsPCLatency`. [Console README](https://github.com/GameTechDev/PresentMon/blob/main/README-ConsoleApplication.md) |
| nvidia-smi | GPU temperature, power, clocks, utilisation, PCIe link | Ships with the driver. |

True end-to-end input latency (click to photon) needs hardware: NVIDIA LDAT, a Reflex Analyzer
monitor, or a high-speed camera. Neither machine has one attached, so this toolkit reports
PresentMon's software estimates only and labels them as such.

## System B hardware notes (Zen 3 / A520 / RTX 3060)

- A520 has no CPU multiplier overclocking. Memory tuning (XMP/DOCP, FCLK) is supported. DDR4-3200
  with FCLK 1600 MHz is 1:1 on Zen 3 and is what XMP normally sets; it must be confirmed in BIOS
  or with ZenTimings because Windows does not expose FCLK.
- BIOS: installed FD (2024-03-22). Gigabyte lists BIOS files per board revision
  ([rev 1.0](https://www.aorus.com/motherboards/a520m-ds3h-v2-rev-10/support/bios),
  [rev 1.1](https://www.aorus.com/motherboards/a520m-ds3h-v2-rev-11/support/bios),
  [rev 1.2](https://www.aorus.com/us/motherboards/A520M-DS3H-V2-rev-12/support/bios)). Whether a newer
  file exists for this revision was not confirmed. Flashing is not performed by this toolkit and
  needs explicit authorisation.
- NVIDIA GPUs lower the PCIe link generation when idle; a Gen 2 reading at idle is not a fault on
  its own and has to be re-read under load.
- Mixed refresh (144 Hz + 75 Hz): Windows 11 composes each monitor at its own rate. Keep the game on
  the 144 Hz primary; video or animated content on the 75 Hz screen can still add compositor work.

## System A hardware notes (Raptor Lake HX hybrid / RTX 4050 Laptop)

- The i5-13450HX has performance and efficiency cores. Windows 11 schedules them using Intel
  Thread Director hints; disabling E-cores or pinning affinities is not recommended without a
  per-game measurement.
- Lenovo LOQ performance is governed mainly by the firmware power mode (Fn+Q: quiet / balanced /
  performance) and by whether the charger is connected, more than by any Windows registry value.
- GPU working mode (hybrid vs. discrete-only, where Lenovo Vantage/BIOS offers it) changes
  presentation latency and battery life; changing it needs a reboot.
- Nothing on this machine has been audited or measured yet.
