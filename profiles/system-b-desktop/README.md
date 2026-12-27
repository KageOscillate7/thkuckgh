# System B: desktop

Ryzen 5 5600, Gigabyte A520M DS3H V2 (BIOS FD, 2024-03-22), 16 GB DDR4-3200 (2 x 8 GB), RTX 3060
12 GB, 1 TB NVMe, LG 27GL650F at 144 Hz + second display at 75 Hz, Windows 11 Pro 25H2.

- Audit: [audits/2026-12-26-initial.md](audits/2026-12-26-initial.md)
- Benchmarks and A/B: [benchmarks/2026-12-26.md](benchmarks/2026-12-26.md)
- Tweak definitions: [profile.json](profile.json)
- Rollback packages: [rollback/](rollback/)

## Final configuration (2026-12-26)

**No setting on this PC differs from how it was found.** One candidate was applied, measured and
rolled back; `verify` passes and the rollback ledger is empty.

| Setting | State | Source |
|---|---|---|
| Game Mode | on (as found) | `baseline`, guarded by `verify` |
| Background recording (Game DVR) | off (as found) | `baseline`, guarded by `verify` |
| Power plan | High performance, as found | not changed |
| USB selective suspend | enabled (as found) | candidate tested, no demonstrated benefit, reverted |
| Everything else | as found | not changed |

The machine was already well configured on the Windows side: startup entries all disabled, Game
Mode on, capture off, pointer acceleration off, XMP active at 3200 MHz, fast startup off, TRIM on,
memory integrity off.

## Findings that matter more than registry tweaks

Ordered by likely impact. None of these was changed; each needs the owner.

1. **Memory pressure.** 13.2 of 15.9 GB in use and 21 GB committed with only desktop apps open;
   one WebView2 app group held 4.7 GB, an anti-detect browser 1.7 GB, another browser 1.1 GB,
   Discord 1.0 GB, and Windows was compressing 1.2-2.4 GB. A game started on top of this will page.
   Closing those apps before playing is the largest free improvement available; 32 GB of RAM is
   the durable fix. (Measured: memory figures. Expected, not measured: the in-game effect.)
2. **Ethernet links at 100 Mbit/s** on a gigabit controller with auto-negotiation and no errors.
   Typical causes: a cable with only two working pairs, or a 100 Mbit router/switch port. Try a
   Cat 5e/6 cable and another port. Affects download speed, not latency.
3. **Hypervisor is active** (Hyper-V, WSL, Virtual Machine Platform installed; VBS running).
   This costs some game performance on some titles. Removing it breaks WSL, Hyper-V VMs and
   anything relying on them, so it is a decision, not a tweak. Not measured here.
4. **Security posture.** Secure Boot off, TPM not ready, Defender tamper protection off. Turning
   these on does not cost performance; Secure Boot and TPM are BIOS settings.
5. **Realtek LAN driver is from 2022** (10.56.119). An update is reasonable maintenance; it is
   unlikely to change the 100 Mbit/s link.
6. **BIOS FD (March 2024).** Whether a newer release exists for this board revision was not
   confirmed. Not flashed; flashing needs explicit authorisation and a stable power supply.

## Hardware-specific items to check by hand

- **FCLK / memory:** Windows reports 3200 MHz. Confirm in BIOS (or ZenTimings) that FCLK is
  1600 MHz and that the XMP profile, not a fallback, is active.
- **PBO / Curve Optimizer:** whether BIOS FD on this A520 board exposes them was not checked. Any
  undervolt needs a stability test and is not part of this toolkit.
- **GPU PCIe link:** reads Gen 1-2 when lightly loaded (driver power management). Check it reads
  Gen 3 x16 during a game: `nvidia-smi --query-gpu=pcie.link.gen.current --format=csv`.
- **NVIDIA Control Panel, per game:** Low Latency Mode / Reflex, and a frame cap a few FPS under
  144 with G-SYNC Compatible on the LG panel. Not scriptable without third-party tools; untested.
- **Mixed refresh:** keep the game on the 144 Hz primary. If the game stutters while video plays
  on the 75 Hz display, that is the thing to capture with `-Tests frames`.

## Open candidates

| Id | Needs | Why it is still open |
|---|---|---|
| `usb-selective-suspend-off` | nothing | No demonstrated benefit in a noisy test; try if a USB device lags after idling |
| `mmcss-responsiveness-10` | reboot | Needs an in-game A/B |
| `hags-on` | reboot | Game-dependent; needs an in-game A/B |
| `nic-interrupt-moderation-off` | adapter reset | Effect too small for ICMP; drops the connection briefly |

Rejected with reasons in `profile.json`: `network-throttling-off`, `priority-separation-26`.

## Install, verify, roll back

```powershell
cd C:\WinTune            # already cloned on this PC
.\toolkit\wintune.ps1 -Mode plan     -Profile system-b-desktop
.\toolkit\wintune.ps1 -Mode verify   -Profile system-b-desktop
.\toolkit\wintune.ps1 -Mode apply    -Profile system-b-desktop -Only <id>
.\toolkit\wintune.ps1 -Mode rollback -Profile system-b-desktop
```

To get real game numbers: put the PresentMon console exe in `C:\WinTune\tools\`, start the game,
then `-Mode bench -Tests frames,gpu -Process <game>.exe -Seconds 60 -Label <name>`.
