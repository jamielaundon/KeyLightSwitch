# <img src="src/app.svg" width="40" alt=""> KeyLightSwitch
## Simple .NET App to turn on Elgato Key Light Air

Elgato Key Light Airs are great, but hard to control if you have multiple VLANs that don't support mDNS. This app talks to the light directly by IP address.

Each time you run it, it checks the light's current state and toggles it: off if it's on, or on at your preferred brightness and temperature if it's off. If the device reports more than one light, they switch together, and if any is on they all turn off.

## Download

Get the latest `KeyLightSwitch-win-x64.zip` from the [Releases page](https://github.com/jamielaundon/KeyLightSwitch/releases) and unzip it. It holds a single `KeyLightSwitch.exe`, which doesn't need .NET installed, and its settings file. Keep the two together.

The app isn't signed, so Windows may warn you the first time you run it.

## Settings

Edit `KeyLightSwitch.dll.config`, next to the app, before you first run it. You can also override any of these on the command line.

| Setting | Default | Meaning |
|---|---|---|
| `ip` | placeholder | Address of your light, such as `192.168.1.50`. A full URL such as `http://192.168.1.50:9123/` also works. The port is 9123 if you only give an address. |
| `brightness` | 25 | Brightness when turned on, as a percentage |
| `temperature` | 250 | Colour temperature when turned on, in the light's own units (see below) |

In the settings file, temperature is in mireds, not Kelvin: divide 1,000,000 by the Kelvin value. The light's range is about 143 (7000K, cool) to 344 (2900K, warm), and the default of 250 is 4000K.

Unzipping a new version or building again can overwrite this file, so keep a copy of your settings.

### Upgrading from the .NET Framework version

The settings file used to be called `KeyLightSwitch.exe.config`. Copy your values into the new file rather than renaming the old one.

## Run

Run `KeyLightSwitch.exe` on its own to toggle the light, or add options, for example in a shortcut, script or Stream Deck button:

    KeyLightSwitch on
    KeyLightSwitch off
    KeyLightSwitch on --brightness 60 --temperature 200
    KeyLightSwitch --brightness +10
    KeyLightSwitch --brightness -10
    KeyLightSwitch --temperature +10
    KeyLightSwitch on --temperature 4000K
    KeyLightSwitch status
    KeyLightSwitch save --preset call
    KeyLightSwitch on --preset call
    KeyLightSwitch toggle --ip 192.168.1.51

On Windows 11 24H2 or later, no window opens when you run it from a shortcut. On older versions of Windows, a console window appears briefly.

| Option | Meaning |
|---|---|
| `on` | Turn on at the chosen brightness and temperature. If it's already on, this updates them. |
| `off` | Turn off |
| `toggle` | Turn off if on, or on if off. This is the default. |
| `status` | Show whether the light is on, with its brightness and temperature, without changing anything. From a shortcut, this appears in a pop-up. |
| `save` | Save the light's current brightness and temperature as your defaults, or as a preset if used with `--preset`. The light must be on. |
| `--preset <name>` | Use a saved preset |
| `--ip <address>` | Address of the light |
| `--brightness <n>` | Brightness when turned on, 0 to 100 |
| `--brightness +<n>` or `-<n>` | Make the light brighter or dimmer than it is now, between 3 and 100. If it's off, it stays off. Can't be used with `on`, `off` or `toggle`. |
| `--temperature <n>` | Colour temperature when turned on, 143 (cool) to 344 (warm), or in Kelvin from `7000K` to `2900K` |
| `--temperature +<n>` or `-<n>` | Make the light warmer (`+`) or cooler (`-`) than it is now. The same rules apply as for brightness steps, and steps are in the light's own units, not Kelvin. |
| `--help` | Show the options |

Options you leave out come from the settings file. They only apply to that run, unless you use `save`.

### Presets

Presets are named looks. To make one, set the light how you like it, then run:

    KeyLightSwitch save --preset call

Use it with `KeyLightSwitch on --preset call`. Include `on` for buttons that switch between presets, as without it the light toggles off if it's already on. Any `--brightness` or `--temperature` you add takes priority over the preset.

Names can use letters, numbers, `-` and `_`. Saving to the same name again replaces the preset. To change or delete one by hand, edit the `appSettings` section that appears in the settings file:

    <appSettings>
      <add key="preset.call" value="brightness=40; temperature=250" />
    </appSettings>

Saving needs permission to change the settings file, so keep the app out of protected folders such as `Program Files`.

| Exit code | Meaning |
|---|---|
| 0 | It worked |
| 1 | It couldn't control the light |
| 2 | The command line was wrong |

The reason for any failure is written to the error output. If you ran the app from a shortcut, it appears in a pop-up instead. The app gives up if the light doesn't answer a request within 5 seconds.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

    dotnet publish src -c Release -o publish

This puts the app and its settings file in the `publish` folder. Built this way, it needs the .NET 10 runtime to run.

## Releasing

GitHub Actions builds and tests every push. To publish a release from the GitHub website:

 1. Open [Draft a new release](https://github.com/jamielaundon/KeyLightSwitch/releases/new)
 2. Under the tag menu, type a new version such as `v2.1.0` and choose to create it on publish
 3. Click **Publish release**

The zip is added to the release a few minutes later, once the build and tests pass. The tag must start with `v`, and it sets the app's version number.

Pushing a version tag with git does the same thing, and creates the release for you.

## How it works

 - Controls Elgato Key Light Air API at `http://ip.of.light:9123/elgato/lights`
 - JSON looks like: `{"numberOfLights":1,"lights":[{"on":1,"brightness":5,"temperature":251}]}`
 - GETs the current state, then PUTs the new one

## Licence

[MIT](LICENSE)
