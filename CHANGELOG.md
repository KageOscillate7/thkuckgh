# Changelog

## 0.2.0 - 2026-12-27

### Added
- `WinTune.bat`: double-click launcher that elevates and opens an interactive menu
  (`toolkit/menu.ps1`) for viewing tweaks, turning them on and off, undoing everything, auditing,
  benchmarking, comparing runs and saving rollback packages. The profile is chosen automatically
  from the hardware.

### Known gaps
- On the desktop the menu was exercised without administrator rights only (list, turn-on dialog up
  to the confirmation, compare, verify, empty-ledger messages). The elevation step of the batch
  file and applying or undoing a tweak through the menu have not been run.

## 0.1.0 - 2026-12-26

### Added
- `toolkit/wintune.ps1` with modes `audit`, `bench`, `compare`, `plan`, `apply`, `verify`,
  `rollback`, `export-rollback`.
- Data-driven tweak engine (registry, power setting, network adapter property, scheduled task)
  with a prior-state ledger, read-back verification and hardware-locked profiles.
- Benchmarks: WinSAT CPU/memory/disk, idle load, xperf DPC/ISR, nvidia-smi GPU sampling, ICMP,
  PresentMon frame capture.
- Redaction of user name, host name, SIDs and MAC addresses in all written output.
- Profiles `system-b-desktop` (audited, baselined) and `system-a-loq` (untested candidates).
- Research notes, usage/methodology docs, desktop audit and benchmark records, first rollback
  package.

### Fixed during first use on the desktop
- Metrics whose value was exactly 0 were dropped from benchmark output.
- `compare` printed an empty table (case-insensitive variable collided with a typed parameter).
- `export-rollback` failed when the `rollback` folder did not exist.
- `apply` reported "Restore point created" when Windows had only warned that one already existed.
- ICMP results are now flagged when a VPN tunnel answers pings locally.

### Known gaps
- `frames` (PresentMon) and the `registry`, `netadapter` and `task` tweak types have not been
  exercised on real hardware yet; only the `power` type has been applied and rolled back.
- Nothing has been run on System A.
