using System;

namespace KeyLightSwitch
{
    enum LightAction { Toggle, On, Off }

    class UsageException : Exception
    {
        public UsageException(string message) : base(message) { }
    }

    // Command-line options. Anything left null comes from the settings file.
    class Options
    {
        public const string Usage = @"Usage: KeyLightSwitch [on|off|toggle] [options]

  on                 Turn on at the chosen brightness and temperature
  off                Turn off
  toggle             Turn off if on, or on if off (default)

  --ip <address>     Address of the light, such as 192.168.1.50
  --brightness <n>   Brightness when turned on, 0 to 100
  --brightness +<n>  Make a light that is on brighter by this much, such as +10
  --brightness -<n>  Make a light that is on dimmer by this much, such as -10
  --temperature <n>  Colour temperature when turned on, 143 (cool) to 344 (warm)
  --help             Show this help

Options that are left out are read from the settings file.";

        public LightAction Action { get; private set; } = LightAction.Toggle;
        public string Ip { get; private set; }
        public int? Brightness { get; private set; }
        public int? BrightnessStep { get; private set; }
        public int? Temperature { get; private set; }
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
                        if (actionGiven)
                        {
                            throw new UsageException("Choose only one of on, off or toggle");
                        }
                        options.Action = Enum.Parse<LightAction>(name, ignoreCase: true);
                        actionGiven = true;
                        break;
                    case "--ip":
                        options.Ip = NextValue();
                        break;
                    case "--brightness":
                        string brightness = NextValue();
                        bool isStep = brightness.StartsWith('+') || brightness.StartsWith('-');
                        options.Brightness = isStep ? null : ParseNumber(name, brightness, 0, 100);
                        options.BrightnessStep = isStep ? ParseStep(name, brightness) : null;
                        break;
                    case "--temperature":
                        options.Temperature = ParseNumber(name, NextValue(), 143, 344);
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

            if (options.BrightnessStep != null && actionGiven)
            {
                throw new UsageException("A brightness step such as +10 can't be used with on, off or toggle");
            }
            return options;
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
