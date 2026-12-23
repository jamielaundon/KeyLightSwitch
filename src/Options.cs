using System;

namespace KeyLightSwitch
{
    enum LightAction { Toggle, On, Off, Status }

    class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    // Command-line options. Anything left null comes from the settings file.
    class Options
    {
        public const int MinTemperature = 143, MaxTemperature = 344;
        const int MinKelvin = 2900, MaxKelvin = 7000;

        public const string Usage = @"Usage: KeyLightSwitch [on|off|toggle|status] [options]

  on                 Turn on at the chosen brightness and temperature
  off                Turn off
  toggle             Turn off if on, or on if off (default)
  status             Show the light's current state without changing it

  --ip <address>     Address of the light, such as 192.168.1.50
  --brightness <n>   Brightness when turned on, 0 to 100
  --brightness +<n>  Make a light that is on brighter by this much, such as +10
  --brightness -<n>  Make a light that is on dimmer by this much, such as -10
  --temperature <n>  Colour temperature when turned on, 143 (cool) to 344 (warm),
                     or in Kelvin from 7000K (cool) to 2900K (warm)
  --temperature +<n> Make a light that is on warmer by this much, such as +10
  --temperature -<n> Make a light that is on cooler by this much, such as -10
  --help             Show this help

Options that are left out are read from the settings file.";

        public LightAction Action { get; private set; } = LightAction.Toggle;
        public string Ip { get; private set; }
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
                        if (actionGiven)
                        {
                            throw new UsageException("Choose only one of on, off, toggle or status");
                        }
                        options.Action = Enum.Parse<LightAction>(name, ignoreCase: true);
                        actionGiven = true;
                        break;
                    case "--ip":
                        options.Ip = NextValue();
                        break;
                    case "--brightness":
                        string brightness = NextValue();
                        options.Brightness = IsStep(brightness) ? null : ParseNumber(name, brightness, 0, 100);
                        options.BrightnessStep = IsStep(brightness) ? ParseStep(name, brightness) : null;
                        break;
                    case "--temperature":
                        string temperature = NextValue();
                        options.Temperature = IsStep(temperature) ? null : ParseTemperature(name, temperature);
                        options.TemperatureStep = IsStep(temperature) ? ParseStep(name, temperature) : null;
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

            if (options.Action == LightAction.Status
                && (options.HasStep || options.Brightness != null || options.Temperature != null))
            {
                throw new UsageException("status only shows the light's state, so it can't be used with --brightness or --temperature");
            }
            if (options.HasStep && actionGiven)
            {
                throw new UsageException("A step such as +10 can't be used with on, off or toggle");
            }
            return options;
        }

        static bool IsStep(string value) => value.StartsWith('+') || value.StartsWith('-');

        // Accepts the light's own units (mireds) or Kelvin, such as 250 or 4000K
        static int ParseTemperature(string name, string value)
        {
            bool isKelvin = value.EndsWith("K", StringComparison.OrdinalIgnoreCase);
            int min = isKelvin ? MinKelvin : MinTemperature;
            int max = isKelvin ? MaxKelvin : MaxTemperature;

            if (!int.TryParse(isKelvin ? value.Substring(0, value.Length - 1) : value, out int number)
                || number < min || number > max)
            {
                throw new UsageException(
                    $"{name} must be from {MinTemperature} to {MaxTemperature}, or from {MinKelvin}K to {MaxKelvin}K");
            }
            return isKelvin
                ? Math.Clamp((int)Math.Round(1000000.0 / number), MinTemperature, MaxTemperature)
                : number;
        }

        static int ParseStep(string name, string value)
        {
            if (!int.TryParse(value, out int step) || step == 0 || step < -100 || step > 100)
            {
                throw new UsageException($"{name} steps must be from +1 to +100 or -1 to -100");
            }
            return step;
        }

        static int ParseNumber(string name, string value, int min, int max)
        {
            if (!int.TryParse(value, out int number) || number < min || number > max)
            {
                throw new UsageException($"{name} must be a whole number from {min} to {max}");
            }
            return number;
        }
    }
}
