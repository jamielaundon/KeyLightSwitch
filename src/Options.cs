using System;
using System.Linq;

namespace KeyLightSwitch
{
    // Set changes brightness, temperature or both, without toggling
    enum LightAction { Toggle, Set, On, Off, Status, Save }

    class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    // Command-line options. Anything left null comes from the settings file.
    class Options
    {
        public const string Usage = @"Usage: KeyLightSwitch [on|off|toggle|status|save] [options]

  on                 Turn on with the preset called default, or your chosen options
  off                Turn off
  toggle             Turn off if on, or on if off. This is the default if you
                     don't use --preset, --brightness or --temperature
  status             Show the light's current state without changing it
  save               Save the light's current brightness and temperature as the
                     preset called default, or another one if used with --preset.
                     Used with --ip, saves the light's address instead

  --ip <address>     Address of the light, such as 192.168.1.50
  --preset <name>    Use a saved preset, such as: --preset call
  --brightness <n>   Set the brightness, 1 to 100, or 0 to turn off
  --brightness +<n>  Make the light brighter by this much, such as +10
  --brightness -<n>  Make the light dimmer by this much, such as -10.
                     It turns off when it reaches 0, and + turns it back on
  --temperature <n>  Set the colour temperature in Kelvin, 2900 (warm) to 7000 (cool)
  --temperature +<n> Make the light cooler by this many Kelvin, such as +200
  --temperature -<n> Make the light warmer by this many Kelvin, such as -200
  --help             Show this help

Options that are left out come from the preset called default.";

        public LightAction Action { get; private set; } = LightAction.Toggle;
        public string Ip { get; private set; }
        public string Preset { get; private set; }
        public int? Brightness { get; private set; }
        public int? BrightnessStep { get; private set; }
        public int? Temperature { get; private set; }
        public int? TemperatureStep { get; private set; }
        public bool HasStep => BrightnessStep != null || TemperatureStep != null;
        public bool Help { get; private set; }

        public static Options Parse(string[] args)
        {
            var options = new Options();
            bool actionGiven = false;

            for (int i = 0; i < args.Length; i++)
            {
                // Options can be written as "--name value" or "--name=value"
                string name = args[i];
                string value = null;
                int equals = name.IndexOf('=');
                if (name.StartsWith("--") && equals > 0)
                {
                    value = name.Substring(equals + 1);
                    name = name.Substring(0, equals);
                }

                string NextValue()
                {
                    if (value == null && i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                    {
                        value = args[++i];
                    }
                    return string.IsNullOrWhiteSpace(value)
                        ? throw new UsageException($"{name} needs a value")
                        : value;
                }

                switch (name.ToLowerInvariant())
                {
                    case "on":
                    case "off":
                    case "toggle":
                    case "status":
                    case "save":
                        if (actionGiven)
                        {
                            throw new UsageException("Choose only one of on, off, toggle, status or save");
                        }
                        options.Action = Enum.Parse<LightAction>(name, ignoreCase: true);
                        actionGiven = true;
                        break;
                    case "--ip":
                        options.Ip = NextValue();
                        break;
                    case "--preset":
                        options.Preset = NextValue();
                        if (!options.Preset.All(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_'))
                        {
                            throw new UsageException("Preset names can only use letters, numbers, - and _");
                        }
                        break;
                    case "--brightness":
                        string brightness = NextValue();
                        options.Brightness = IsStep(brightness) ? null : ParseNumber(name, brightness, 0, 100);
                        options.BrightnessStep = IsStep(brightness) ? ParseStep(name, brightness, 100) : null;
                        break;
                    case "--temperature":
                        string temperature = NextValue();
                        options.Temperature = IsStep(temperature)
                            ? null : ParseNumber(name, WithoutK(temperature), Kelvin.Min, Kelvin.Max);
                        options.TemperatureStep = IsStep(temperature)
                            ? ParseStep(name, WithoutK(temperature), Kelvin.Max - Kelvin.Min) : null;
                        break;
                    case "--help":
                    case "-h":
                    case "/?":
                        options.Help = true;
                        break;
                    default:
                        throw new UsageException($"Unknown option \"{args[i]}\"");
                }
            }

            bool isReadOnly = options.Action == LightAction.Status || options.Action == LightAction.Save;
            if (isReadOnly && (options.HasStep || options.Brightness != null || options.Temperature != null))
            {
                throw new UsageException("status and save don't change the light, so they can't be used with --brightness or --temperature");
            }
            if (options.Action == LightAction.Status && options.Preset != null)
            {
                throw new UsageException("status can't be used with --preset");
            }
            if (options.HasStep && options.Preset != null)
            {
                throw new UsageException("A step such as +10 can't be used with --preset");
            }
            // Buttons for a particular look must not turn off a light that is already on
            if (!actionGiven && (options.Preset != null || options.HasStep
                || options.Brightness != null || options.Temperature != null))
            {
                options.Action = LightAction.Set;
            }
            if (options.HasStep && actionGiven)
            {
                throw new UsageException("A step such as +10 can't be used with on, off or toggle");
            }
            return options;
        }

        static bool IsStep(string value) => value.StartsWith('+') || value.StartsWith('-');

        // Kelvin, such as 4000 or 4000K
        static string WithoutK(string value) =>
            value.EndsWith("K", StringComparison.OrdinalIgnoreCase) ? value.Substring(0, value.Length - 1) : value;

        static int ParseStep(string name, string value, int max)
        {
            if (!int.TryParse(value, out int step) || step == 0 || step < -max || step > max)
            {
                throw new UsageException($"{name} steps must be from +1 to +{max} or -1 to -{max}");
            }
            return step;
        }

        public static int ParseNumber(string name, string value, int min, int max)
        {
            if (!int.TryParse(value, out int number) || number < min || number > max)
            {
                throw new UsageException($"{name} must be a whole number from {min} to {max}");
            }
            return number;
        }
    }
}
