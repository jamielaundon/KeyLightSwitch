using System;

namespace KeyLightSwitch
{
    // The light stores colour temperature in its own units, 143 (cool) to 344 (warm), which are
    // 1,000,000 divided by Kelvin. Everything the user sees or types is in Kelvin, and this
    // class converts to and from the light's units.
    static class Kelvin
    {
        public const int Min = 2900, Max = 7000;
        const int LightMin = 143, LightMax = 344;

        // To the nearest 50K, for tidy numbers. The difference is too small to see.
        public static int FromLight(int lightValue) =>
            Math.Clamp((int)Math.Round(1000000.0 / Math.Clamp(lightValue, LightMin, LightMax) / 50) * 50, Min, Max);

        public static int ToLight(int kelvin) =>
            Math.Clamp((int)Math.Round(1000000.0 / kelvin), LightMin, LightMax);

        // Changes a light value by a number of Kelvin, always moving by at least one of the
        // light's units so that repeated small steps don't get stuck
        public static int StepLight(int lightValue, int kelvinStep)
        {
            int target = ToLight(Math.Clamp(FromLight(lightValue) + kelvinStep, Min, Max));
            int smallestMove = Math.Clamp(lightValue - Math.Sign(kelvinStep), LightMin, LightMax);
            return kelvinStep > 0 ? Math.Min(target, smallestMove) : Math.Max(target, smallestMove);
        }

        // Settings files from before version 3 hold the light's own units. The two ranges
        // don't overlap, so old values can still be recognised.
        public static int FromSettings(int value, string source)
        {
            if (value >= LightMin && value <= LightMax)
            {
                return FromLight(value);
            }
            return value >= Min && value <= Max
                ? value
                : throw new FormatException($"The temperature in {source} must be from {Min} to {Max}, in Kelvin");
        }
    }
}
