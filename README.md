# <img src="src/app.svg" width="40" alt=""> KeyLightSwitch
## Simple .NET App to turn on Elgato Key Light Air

Elgato Key Light Airs are great, but hard to control if you have multiple VLANs that don't support mDNS. This app talks to the light directly by IP address.

Each time you run it, it checks the light's current state and toggles it: off if it's on, or on at your preferred brightness and temperature if it's off. If the device reports more than one light, they switch together, and if any is on they all turn off.

## Download

Get the latest `KeyLightSwitch-win-x64.zip` from the [Releases page](https://github.com/jamielaundon/KeyLightSwitch/releases) and unzip it. The program is a single file, `KeyLightSwitch.exe`, which doesn't need .NET installed. The other files are licences.

The app isn't signed, so Windows may warn you the first time you run it.

## Set up

Tell the app where your light is, while the light is plugged in:

    KeyLightSwitch save --ip 192.168.1.50

Then set the light how you like it, and save that as your default look:

    KeyLightSwitch save

## Settings

Settings are kept apart from the app, so updating never overwrites them. On Windows they are in `%APPDATA%\KeyLightSwitch\settings.json`, and `KeyLightSwitch --help` shows the exact path. You can edit the file by hand:

```json
{
  "ip": "192.168.1.50",
  "presets": {
    "default": {
      "brightness": 43,
      "temperature": 4000
    }
  }
}
```

| Setting | Meaning |
|---|---|
| `ip` | Address of your light, such as `192.168.1.50`. A full URL such as `http://192.168.1.50:9123/` also works. The port is 9123 if you only give an address. |
| `brightness` | Brightness, as a percentage |
| `temperature` | Colour temperature in Kelvin, from 2900 (warm) to 7000 (cool) |

The preset called `default` is used whenever you turn the light on without choosing another. If you haven't saved one, it's 43% and 4000K.

To keep the settings with the app instead, for example on a USB stick, put a `settings.json` next to it.

## Run

Run `KeyLightSwitch.exe` on its own to toggle the light, or add options, for example in a shortcut, script or Stream Deck button:

    KeyLightSwitch on
    KeyLightSwitch off
    KeyLightSwitch on --brightness 60 --temperature 5000
    KeyLightSwitch --brightness +10
    KeyLightSwitch --brightness -10
    KeyLightSwitch --temperature 4000
    KeyLightSwitch --temperature +200
    KeyLightSwitch status
    KeyLightSwitch save --preset call
    KeyLightSwitch --preset call
    KeyLightSwitch toggle --ip 192.168.1.51

On Windows 11 24H2 or later, no window opens when you run it from a shortcut. On older versions of Windows, a console window appears briefly.

| Option | Meaning |
|---|---|
| `on` | Turn on with your default look. If it's already on, this goes back to that look. |
| `off` | Turn off |
| `toggle` | Turn off if on, or on if off. This is the default if you don't use `--preset`, `--brightness` or `--temperature`. |
| `status` | Show whether the light is on, with its brightness and temperature, without changing anything. From a shortcut, this appears in a pop-up. |
| `save` | Save the light's current brightness and temperature as the preset called `default`, or as another with `--preset`. The light must be on. With `--ip`, it saves the light's address instead. |
| `--preset <name>` | Use a saved preset |
| `--ip <address>` | Address of the light, for this run only unless used with `save` |
| `--brightness <n>` | Set the brightness, 1 to 100, or 0 to turn off |
| `--brightness +<n>` or `-<n>` | Make the light brighter or dimmer than it is now. It turns off when it reaches 0, and `+` turns it back on. |
| `--temperature <n>` | Set the colour temperature in Kelvin, 2900 (warm) to 7000 (cool) |
| `--temperature +<n>` or `-<n>` | Make the light cooler (`+`) or warmer (`-`) than it is now, in Kelvin. If it's off, it stays off. |
| `--help` | Show the options |

`--brightness`, `--temperature` and `--preset` never toggle the light, so they suit Stream Deck buttons. If the light is on, they change only what you ask for. If it's off, they turn it on, using your default preset for the rest. Steps such as `+10` can't be used with `on`, `off`, `toggle` or `--preset`.

Options only apply to that run, unless you use `save`.

### Presets

Presets are named looks. To make one, set the light how you like it, then run:

    KeyLightSwitch save --preset call

Use it with `KeyLightSwitch --preset call`. Any `--brightness` or `--temperature` you add takes priority over the preset.

Names can use letters, numbers, `-` and `_`. Saving to the same name again replaces the preset. To change or delete one by hand, edit the settings file.

| Exit code | Meaning |
|---|---|
| 0 | It worked |
| 1 | It couldn't control the light |
| 2 | The command line was wrong |

The reason for any failure is written to the error output. If you ran the app from a shortcut, it appears in a pop-up instead. The app gives up if the light doesn't answer a request within 5 seconds.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet publish src -c Release -o publish

This puts the app in the `publish` folder. Built this way, it needs the .NET 10 runtime to run.

## Releasing

GitHub Actions builds and tests every push. Before a release, add the new version to the [version history](#version-history) and merge it. Then, to publish from the GitHub website:

 1. Open [Draft a new release](https://github.com/jamielaundon/KeyLightSwitch/releases/new)
 2. Under the tag menu, type a new version such as `v2.1.0` and choose to create it on publish
 3. Click **Publish release**

The zip is added to the release a few minutes later, once the build and tests pass. The tag must start with `v`, and it sets the app's version number.

Pushing a version tag with git does the same thing, and creates the release for you.

## How it works

 - Controls Elgato Key Light Air API at `http://ip.of.light:9123/elgato/lights`
 - JSON looks like: `{"numberOfLights":1,"lights":[{"on":1,"brightness":5,"temperature":251}]}`
 - GETs the current state, then PUTs the new one

## Version history

### 3.3.0 (26 December 2026)

 - The download now includes the licences of the third-party software it contains

### 3.2.0 (23 December 2026)

 - The output now starts with the light's address
 - Corrected the file name and copyright year in the program's file details

### 3.1.0 (23 December 2026)

 - Settings moved to `settings.json` in your user profile, so updating no longer overwrites them. Settings from earlier versions aren't imported.
 - Added `save --ip` to save the light's address
 - Your normal look is now the preset called `default`. Until you save one, it's 43% and 4000K.

### 3.0.0 (23 December 2026)

 - `--brightness`, `--temperature` and `--preset` no longer toggle the light
 - Temperature is always in Kelvin, from 2900 to 7000
 - Brightness steps can go down to 0, which turns the light off. A step up turns it back on.

### 2.2.0 (23 December 2026)

 - Added `save` and `--preset`, to save the light's current look and use it again

### 2.1.0 (23 December 2026)

 - Added `status`
 - Added brightness and temperature steps, such as `--brightness +10`
 - Added an icon
 - Running from a shortcut no longer opens a console window on Windows 11 24H2 or later, and errors appear in a pop-up

### 2.0.0 (23 December 2026)

 - Moved from .NET Framework to .NET 10. The app no longer needs .NET installed.
 - Added `on`, `off` and `toggle`, with `--ip`, `--brightness` and `--temperature`
 - All the lights that a device reports are controlled, not only the first
 - Errors are clearer, and the app gives up after 5 seconds if the light doesn't answer

### Original version (September 2020)

 - Turned the light on or off, using a settings file

## Licence

[MIT](LICENSE). The download also contains other software, listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) with its licences.
