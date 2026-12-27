# Usage and methodology

## Menu (`WinTune.bat`)

Double-click `WinTune.bat`. It relaunches itself as administrator and opens a menu for the profile
that matches the PC. Every option calls the same modes described below.

| Key | Action | Mode used |
|---|---|---|
| 1 | Show tweaks and whether each is on | reads state directly |
| 2 | Turn a tweak on (shows rationale and risk, asks to confirm) | `apply -Only <id>` |
| 3 | Turn a tweak off, restoring the saved original | `rollback -Only <id>` |
| 4 | Undo all changes made by the tool | `rollback` |
| 5 | Check that settings are still in place | `verify` |
| 6 | Audit this PC | `audit` |
| 7 | Benchmark the system (cpu, mem, idle, dpc) | `bench` |
| 8 | Benchmark a running game (needs PresentMon in `tools\`) | `bench -Tests frames` |
| 9 | Compare two benchmark runs picked from a list | `compare` |
| S / O / Q | Save a rollback package / open the results folder / quit | `export-rollback` |

Rejected tweaks are listed under 1 but cannot be turned on from the menu. Started without
administrator rights (`toolkit\menu.ps1` directly) the menu is view-only.

## Modes

| Mode | Changes the system? | What it does |
|---|---|---|
| `audit` | No | Hardware, firmware, drivers, power plan, network adapter, security posture, Windows gaming settings, startup items, background load, boot times, installed apps. Writes `audit.json` and `summary.md`. |
| `bench` | No | Runs the selected tests, records test conditions, writes `bench.json` and `summary.md`. |
| `compare` | No | Prints a delta table for two `bench.json` files, with each run's spread next to the delta. |
| `plan` | No | Lists every tweak in the profile with its status and whether it is currently in effect. |
| `apply` | Yes | Applies `baseline` and `validated` tweaks, or exactly the ids given with `-Only`. Records prior state first. Refuses `rejected` or high-risk tweaks without `-Force`. |
| `verify` | No | Checks that the selected tweaks are in effect and lists what the ledger can still roll back. Exit code 1 on any difference. |
| `rollback` | Yes | Restores recorded prior state, newest first; all entries or `-Only <id>`. `-LedgerFile` restores from an exported package. |
| `export-rollback` | No | Copies the live ledger into `profiles/<system>/rollback/`. |

## Benchmark tests (`-Tests`)

| Test | Tool | Metrics | Repeats |
|---|---|---|---|
| `cpu` | `winsat cpuformal` | compression/encryption throughput, multi- and single-thread (`UP`) | `-Runs` (default 3), median + spread |
| `mem` | `winsat mem` | memory bandwidth MB/s | `-Runs` |
| `disk` | `winsat diskformal` | sequential/random throughput on the system drive | 1 |
| `idle` | CIM performance counters | CPU %, DPC %, ISR %, interrupts/s, context switches/s, memory in use, commit | 1 window of `-Seconds` |
| `dpc` | xperf kernel trace | DPCs/s, ISRs/s, counts over 128 us and 1000 us, worst histogram bucket, worst drivers | 1 window |
| `gpu` | nvidia-smi | temperature, utilisation, power, clock, VRAM (avg/max) | 1 window |
| `net` | ICMP | loss, average, p95, jitter to gateway and 1.1.1.1; link speed | 50 pings each |
| `frames` | PresentMon | average FPS, 1% and 0.1% lows, frame-time stdev and p99, display/input latency estimates, GPU temperature/power/clock under load | 1 window; needs `-Process game.exe` |

`frames` needs PresentMon: download the console build from the
[PresentMon releases](https://github.com/GameTechDev/PresentMon/releases) into `tools\` (or pass
`-PresentMon <path>`), start the game, reach a repeatable scene, then run the test.

## A/B procedure for one candidate

1. Close what you can; note what cannot be closed. Conditions are recorded automatically
   (foreground apps, process count, seconds since last input, uptime, power plan).
2. `bench -Label before` (twice, to learn the run-to-run noise).
3. `apply -Only <id>`; reboot if the tweak says `needs=reboot`.
4. `bench -Label <id>` with the same tests and the same scene.
5. `compare -A before -B <id>`. A delta smaller than the spread between the two "before" runs is
   noise, not a result.
6. Keep it (set `status` to `validated` in `profile.json` and record the evidence in
   `benchmarks/`) or `rollback -Only <id>` and record why.

## Tweak status values

- `baseline`: already in effect when audited and recommended by the vendor; `verify` guards it.
- `validated`: measured benefit on this machine, record in `benchmarks/`.
- `candidate`: plausible, not yet proven here. Never applied unless named with `-Only`.
- `rejected`: shown to be irrelevant or a no-op here; kept so the reasoning is not lost.

## Rollback

- Live ledger: `C:\ProgramData\WinTune\<profile>\ledger.json`. It keeps the oldest recorded state
  per tweak, so applying twice never overwrites the true original.
- Exported packages in `profiles/<system>/rollback/` are self-contained (they embed the tweak
  definition), so they work even if `profile.json` changes later:
  `wintune.ps1 -Mode rollback -Profile <p> -LedgerFile <package.json>`.
- Manual fallback: each ledger entry names the registry value or power setting and its `before`
  state, readable in any text editor. A restore point named `WinTune <profile>` is also attempted
  before each apply (Windows allows one per 24 hours).

## Limits

- Input latency is not measured end to end; that needs LDAT, a Reflex Analyzer display or a
  high-speed camera. PresentMon estimates are software-side only.
- CPU package power and temperature are not read (no bundled kernel sensor driver, by choice).
- xperf histograms are bucketed: "max" means the upper bound of the highest non-empty bucket.
- With a VPN tunnel active, ICMP may be answered locally; the tool flags this and the ping
  figures must then be ignored.
