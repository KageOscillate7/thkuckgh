# Work log

Persistent record of what was done on the machines. Newest phase last. Times are the desktop's
local time.

## 2026-12-26: Phase 1-3 (access, audit, baseline, research), System B

- **Access.** One PC reachable through the remote bridge: the desktop (System B), elevated
  PowerShell 5.1, Russian-language Windows. The laptop (System A) is not connected. Questions
  about the laptop, target games and reboots could not be delivered (owner offline in chat), so
  the safe defaults were used: laptop gets tooling only, no reboots, no games launched.
- **Constraint.** The owner was actively using the desktop the whole time (last input 9-500 s
  ago). Benchmarks were kept short and nothing was closed.
- 18:33 audit `initial`. Record: `profiles/system-b-desktop/audits/2026-12-26-initial.md`.
- 18:34 bench `baseline-1` (cpu, mem, disk, idle, dpc, gpu, net), 6 min.
- 18:40 bench `net-1`: ping to 1.1.1.1 returned 0 ms, traced to the VPN tunnel answering ICMP.
  Ping metrics declared invalid.
- 18:41 bench `baseline-2` (cpu, mem, idle, dpc) to measure run-to-run noise.
- Research written to `research/references.md`. Two popular tweaks rejected on evidence
  (network throttling index: cannot bind at 100 Mbit/s; priority separation 0x26: same as default).

## 2026-12-26: Phase 4 (configuration test), System B

- 18:46 `apply -Only usb-selective-suspend-off`: AC index 1 -> 0 on the High performance plan,
  read-back OK, ledger written. Windows declined a new restore point (one already existed within
  24 h); the ledger was the rollback path.
- 18:46 bench `usb-suspend-off`.
- 18:53 `export-rollback` -> `profiles/system-b-desktop/rollback/ledger-20261226-185310.json`.
- 18:53 `rollback`: restored to 1/1, read-back OK, ledger empty. `verify` exit code 0.
- Verdict: CPU/memory within noise; DPC/ISR deltas smaller than the difference between the two
  untouched baselines. No demonstrated benefit, reverted. Record:
  `profiles/system-b-desktop/benchmarks/2026-12-26.md`.

**State left on the desktop:** all settings as found. Added: the toolkit clone at `C:\WinTune`
(with `out\` results), an empty ledger at `C:\ProgramData\WinTune\system-b-desktop\ledger.json`,
and three small WinSAT XML files in `%TEMP%` (`wt-winsat-*.xml`); the trial trace folder was
deleted. WinSAT formal runs also refresh Windows' own assessment store. Nothing was installed.

## Not done, and why

| Item | Reason | What unblocks it |
|---|---|---|
| System A audit, baseline, tuning | Laptop not reachable | Connect it, or run the audit there (see its README) |
| Game FPS / frame-time / latency | Owner in session, no workload agreed, PresentMon absent | Name a game; allow a PresentMon download |
| Reboot-dependent candidates (MMCSS, HAGS) | No reboot authorised | Permission to restart |
| Clean idle / DPC baseline, startup timing | PC in use, VPN on, no reboot | A quiet window after a fresh boot |
| CPU temperature, clocks, power | No sensor tool installed | Permission to install one (e.g. HWiNFO, LibreHardwareMonitor) |
| Input latency | Needs measurement hardware | LDAT / Reflex Analyzer / high-speed camera |
| BIOS update, FCLK/PBO checks | Firmware; needs the owner at the machine and explicit authorisation | Owner decision |
| NIC interrupt moderation, driver update | Resets the only network path to the PC | Owner present |
