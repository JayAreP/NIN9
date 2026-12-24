# NIN9

Windows tray app for the Inphic IN9 mouse. Replaces INPHIC HUB.

![DPI page](screenshots/dpi.png)

## Install

Get the setup exe from [Releases](https://github.com/JayAreP/NIN9/releases/latest).

Only tested with the IN9's wireless dongle (USB id `1D57:FA65`).

## Features

- DPI levels, colors and sensor options
- Polling up to 8000 Hz, with a rate checker
- Lighting and sleep timers
- Button remapping and vibration
- Battery level and low battery alert
- Mouse acceleration, using the [Raw Accel](https://github.com/RawAccelOfficial/rawaccel) driver (optional, needs a restart)

The mouse can't report its settings, so the app shows what it last sent.

![Buttons page](screenshots/buttons.png)

![Polling page](screenshots/polling.png)

![Lighting page](screenshots/lighting.png)

![Acceleration page](screenshots/acceleration.png)

## Build

Needs the .NET 9 SDK, PowerShell 7, Inno Setup 6 and the Visual Studio C++ build tools.

```powershell
./Build.ps1
./Create-Installer.ps1
```

## Credits

Raw Accel is by a1xd, MIT license. Newtonsoft.Json is also MIT. License text is in [RawAccel](RawAccel).

Not made by Inphic. The mouse picture and name are theirs.
