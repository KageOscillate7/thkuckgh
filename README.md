# WinTune: measured, reversible Windows 11 tuning for two PCs

A small PowerShell toolkit plus per-machine profiles and records.

| | System A | System B |
|---|---|---|
| Machine | Lenovo LOQ laptop, i5-13450HX, RTX 4050 Laptop, 16 GB, 500 GB SSD, 144 Hz | Desktop, Ryzen 5 5600, Gigabyte A520M DS3H V2, 16 GB DDR4-3200, RTX 3060 12 GB, 1 TB NVMe, 144 + 75 Hz |
| Profile | [profiles/system-a-loq](profiles/system-a-loq/README.md) | [profiles/system-b-desktop](profiles/system-b-desktop/README.md) |
| Status | Not reachable yet: procedure and untested candidates only | Audited, baselined, one candidate A/B-tested, no persistent change in effect |

## Principles

- **Measure first.** A change is kept only if a benchmark record shows a benefit. Expectations and
  measurements are labelled separately everywhere.
- **Everything is reversible.** The prior state of each setting is written to a ledger before it is
  touched; `-Mode rollback` restores it. A restore point is attempted before any apply.
- **Security stays on.** Nothing here disables Defender, UAC, VBS, mitigations or updates.
- **No firmware or risky actions** without explicit authorisation. BIOS items are documented as
  manual steps only.
- **Profiles are hardware-locked.** A profile refuses to run on a machine it does not match.

## Layout

```
WinTune.bat                  double-click menu (elevates, then runs toolkit/menu.ps1)
toolkit/wintune.ps1          entry point (modes below)
toolkit/lib/                 Common, Audit, Bench, Tweaks
profiles/<system>/profile.json   hardware match + tweak definitions with status and rationale
profiles/<system>/audits/        audit records
profiles/<system>/benchmarks/    benchmark and A/B records
profiles/<system>/rollback/      exported rollback packages (ledgers)
research/references.md       sources, relevance and risk per candidate
docs/                        usage and methodology
CHANGELOG.md, WORKLOG.md     what changed in the repo / what was done on the machines
```

## Install and use

**Easiest:** double-click `WinTune.bat`. It asks for administrator rights, picks the profile that
matches the PC and shows a menu: view tweaks, turn one on or off, undo everything, audit,
benchmark, compare runs, save a rollback package.

**Command line:** elevated Windows PowerShell 5.1 or later, on the target machine:

```powershell
git clone https://github.com/KageOscillate7/thkuckgh.git C:\WinTune
cd C:\WinTune
Set-ExecutionPolicy -Scope Process Bypass

.\toolkit\wintune.ps1 -Mode audit  -Profile system-b-desktop          # read-only inventory
.\toolkit\wintune.ps1 -Mode bench  -Profile system-b-desktop -Label baseline
.\toolkit\wintune.ps1 -Mode plan   -Profile system-b-desktop          # tweaks, status, in effect?
.\toolkit\wintune.ps1 -Mode apply  -Profile system-b-desktop          # baseline + validated only
.\toolkit\wintune.ps1 -Mode apply  -Profile system-b-desktop -Only <id>   # test one candidate
.\toolkit\wintune.ps1 -Mode verify -Profile system-b-desktop          # exit code 1 on drift
.\toolkit\wintune.ps1 -Mode rollback -Profile system-b-desktop [-Only <id>]
.\toolkit\wintune.ps1 -Mode export-rollback -Profile system-b-desktop
.\toolkit\wintune.ps1 -Mode compare -A <bench.json> -B <bench.json>
```

See [docs/usage.md](docs/usage.md) for every mode, the benchmark tests, the A/B procedure and
manual rollback.

## Privacy

Output is written to `out/` (git-ignored). The tool replaces the user name, computer name, SIDs
and MAC addresses before writing. Only short summaries are committed; raw traces are deleted after
parsing because they contain process names and paths.
