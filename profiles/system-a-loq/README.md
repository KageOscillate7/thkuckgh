# System A: Lenovo LOQ laptop

Core i5-13450HX, RTX 4050 Laptop GPU, 16 GB RAM, 500 GB SSD, 144 Hz panel.

**Status: not audited, not benchmarked, nothing applied.** This machine was not reachable when the
toolkit was built (only the desktop was connected). Everything below is a procedure and a list of
untested candidates; no result for this laptop exists yet and none is claimed.

## Run the audit and baseline

In an elevated PowerShell, on the laptop, plugged in, Lenovo performance mode selected (Fn+Q):

```powershell
git clone https://github.com/KageOscillate7/thkuckgh.git C:\WinTune
cd C:\WinTune
Set-ExecutionPolicy -Scope Process Bypass
.\toolkit\wintune.ps1 -Mode audit -Profile system-a-loq -Label initial
.\toolkit\wintune.ps1 -Mode bench -Profile system-a-loq -Tests cpu,mem,disk,idle,dpc,gpu,net -Label baseline-ac
.\toolkit\wintune.ps1 -Mode plan  -Profile system-a-loq
```

Results land in `out\system-a-loq\`. Copy the two `summary.md` files into
`profiles\system-a-loq\audits\` and `benchmarks\` to record them (identifiers are redacted on write).
Repeat the bench on battery with label `baseline-dc` if battery behaviour matters.

## What to look at first (laptop-specific)

1. **Firmware power mode and charger.** Record which Fn+Q mode each benchmark used. This usually
   moves CPU/GPU power limits far more than any Windows setting.
2. **GPU working mode.** Check Lenovo Vantage/BIOS for hybrid vs. discrete-only. Discrete-only
   removes the iGPU copy from the presentation path at the cost of battery life.
3. **Thermals.** Run `-Tests gpu` during a game and compare `gpu.tempC.max` and
   `gpu.clockMHz.avg` between runs; falling clocks at high temperature mean thermal throttling,
   which is fixed by cleaning/pad/stand, not software.
4. **Hybrid CPU.** Leave E-cores and core parking to Windows unless a specific game measures
   better otherwise. The audit records the power plan's heterogeneous policy for reference.
5. **Windows power mode** (Settings > Power): Best performance on AC.
6. **500 GB SSD.** Keep free space above roughly 15-20%; the audit reports it.

## Candidates (all untested here)

See `profile.json`. All entries are `candidate`, so `-Mode apply` without `-Only` changes nothing.
Test one at a time:

```powershell
.\toolkit\wintune.ps1 -Mode apply    -Profile system-a-loq -Only <id>
.\toolkit\wintune.ps1 -Mode bench    -Profile system-a-loq -Tests frames -Process <game.exe> -Label <id>
.\toolkit\wintune.ps1 -Mode rollback -Profile system-a-loq -Only <id>
```

## Final configuration

None yet.
