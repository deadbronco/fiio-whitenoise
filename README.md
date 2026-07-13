# fiio-whitenoise

A tiny background utility that feeds an extremely low-amplitude (0.00001) white noise
signal into a WASAPI shared-mode audio endpoint, keeping certain DACs (built and tested
against the FiiO BTR15) from dropping into an idle/sleep state during digital silence.
Without this, the DAC's auto-mute kicks in and the first fraction of a second of
subsequent audio gets faded in or clipped, noticeable and annoying in things like
Discord calls. The noise floor is quiet enough to be effectively inaudible through
normal listening, while still being enough signal to stop the DAC from sleeping.

It also detects and recovers from a related issue: if another application takes over
the device in WASAPI Exclusive mode (e.g. a dedicated player doing bit-perfect
playback) and later releases it, the noise stream is rebuilt automatically rather
than silently staying dead. 

Until FiiO updates the firmware, this is the only workaround (that I know of) that'd
eliminate the fading audio issue. As of Firmware V4.4 of the BTR15, the issue still
isnt fixed, despite the Streaming setting set to "Always On" in the FiiO Control
Panel.

## Notes

1. Continuous low-amplitude white noise on a WASAPI shared-mode stream, to prevent
   DAC auto-mute/sleep during silence
2. Runs quietly in the system tray, with a status line and Exit option. No console
   window or taskbar clutter
3. **Requires .NET 10.0.** Windows-only for now (uses WASAPI directly via NAudio)

## Usage

Right-click the tray icon for current status or to exit. It will automatically
target the default audio device set on Windows. White noise will dynamically resume
and stop playing, depending on the device state as shown below.

![Device on streaming mode](images/streaming.png)

![Device on busy state (in exclusive mode, or any other reason as to why device is inaccessible)](images/busy.png)

## Build

```
dotnet build
```

or, for a standalone executable:

```
dotnet publish -c Release -r win-x64 --self-contained false
```
