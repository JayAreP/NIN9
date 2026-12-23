# NIN9

A Windows tray app for the Inphic IN9 mouse. It sets DPI, polling rate, lighting and buttons over the wireless dongle, so you don't need INPHIC HUB.

![DPI page](screenshots/dpi.png)

## Install

Download the setup exe from [Releases](https://github.com/JayAreP/NIN9/releases/latest) and run it. You need 64-bit Windows 10 or 11.

The installer isn't signed, so SmartScreen will warn you. Click More info, then Run anyway.

## What it does

- Eight DPI levels from 50 to 30000, each with its own color
- Lift-off distance, ripple control, angle snap and motion sync
- Polling up to 8000 Hz wireless and 1000 Hz on the cable
- A poll rate checker that works with any mouse
- Lighting modes, brightness, speed and sleep timers
- Button remapping to mouse actions, media keys or a keyboard key
- Vibration strength, and which buttons buzz
- Battery level in the tray, with an alert at a percent you pick
- Optional mouse acceleration through Raw Accel, applied to the IN9 only

Nothing goes to the mouse until you click Apply.

![Buttons page](screenshots/buttons.png)

![Polling page](screenshots/polling.png)

![Lighting page](screenshots/lighting.png)

## Acceleration

This part uses the [Raw Accel](https://github.com/RawAccelOfficial/rawaccel) driver. The installer has an unticked option for it, or you can add it later from the Accel page. It needs admin rights and a restart. Everything else works without it.

![Acceleration page](screenshots/acceleration.png)

## Limits

- It only talks to the dongle with USB id `1D57:FA65`. I've tested it on one IN9. Other Inphic mice probably won't work.
- The mouse doesn't report its settings back. The app shows what it last sent, so the first Apply on a page replaces whatever INPHIC HUB had set there.
- Colors are capped at 50% luminance because brighter ones look washed out on this mouse.
- If the lights don't react at all, check the switch on the bottom of the mouse.

Settings and the log are in `%LOCALAPPDATA%\NIN9`.

## Build

You need the .NET 9 SDK, PowerShell 7, Inno Setup 6 and the Visual Studio Build Tools with the C++ workload. `Build.ps1` looks for the tools in the VS 18 folder, so change `$vcRoot` if yours are somewhere else.

```powershell
./Build.ps1
./Create-Installer.ps1
```

## Credits

Raw Accel is copyright 2020 a1xd and used under the MIT license. Its files are in [RawAccel](RawAccel) with the license text. That folder also has Newtonsoft.Json, which is MIT too.

NIN9 isn't made or endorsed by Inphic. The mouse picture and the Inphic name belong to them.
