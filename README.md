# KeyLightSwitch
## Simple .NET App to turn on Elgato Key Light Air

Elgato Key Light Airs are great, but hard to control if you have multiple VLANs that don't support mDNS. This app talks to the light directly by IP address.

Each time you run it, it checks the light's current state and toggles it: off if it's on, or on at your preferred brightness and temperature if it's off. If the device reports more than one light, they switch together, and if any is on they all turn off.

## Requirements

 - [.NET 10 SDK](https://dotnet.microsoft.com/download) to build
 - .NET 10 runtime to run (included in the SDK)

## Build

    dotnet publish src -c Release -o publish

This puts the app and its settings file in the `publish` folder. Keep the files together if you move them.

## Settings

Edit `KeyLightSwitch.dll.config`, next to the app, before you first run it:

| Setting | Default | Meaning |
|---|---|---|
| `ip` | placeholder | Address of your light, such as `192.168.1.50`. A full URL such as `http://192.168.1.50:9123/` also works. The port is 9123 if you only give an address. |
| `brightness` | 25 | Brightness when turned on, as a percentage |
| `temperature` | 250 | Colour temperature when turned on, in the light's own units (see below) |

Temperature is in mireds, not Kelvin: divide 1,000,000 by the Kelvin value. The light's range is about 143 (7000K, cool) to 344 (2900K, warm), and the default of 250 is 4000K.

Building again can overwrite this file, so keep a copy of your settings, or set them in `src/App.config` before you build.

### Upgrading from the .NET Framework version

The settings file used to be called `KeyLightSwitch.exe.config`. Copy your values into the new file rather than renaming the old one.

## Run

Run `KeyLightSwitch.exe` from the `publish` folder (`KeyLightSwitch` on macOS and Linux), or from a shortcut or script. There are no command-line options.

The exit code is 0 if it worked and 1 if it didn't, with the reason written to the error output. It gives up if the light doesn't answer a request within 5 seconds.

## How it works

 - Controls Elgato Key Light Air API at `http://ip.of.light:9123/elgato/lights`
 - JSON looks like: `{"numberOfLights":1,"lights":[{"on":1,"brightness":5,"temperature":251}]}`
 - GETs the current state, then PUTs the new one

## Licence

[MIT](LICENSE)
