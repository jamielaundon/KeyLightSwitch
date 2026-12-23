using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KeyLightSwitch
{
    class Preset
    {
        public int Brightness { get; set; }
        public int Temperature { get; set; } // in Kelvin
    }

    // The settings file, settings.json. It lives in the user's profile (%APPDATA%\KeyLightSwitch
    // on Windows), unless there is one next to the app, which is then used instead.
    class Settings
    {
        public const string DefaultPreset = "default";

        static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            WriteIndented = true
        };

        public string Ip { get; set; }
        public Dictionary<string, Preset> Presets { get; set; } = new Dictionary<string, Preset>();

        public static string FilePath
        {
            get
            {
                string nextToApp = Path.Combine(AppContext.BaseDirectory, "settings.json");
                return File.Exists(nextToApp) ? nextToApp : Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                    "KeyLightSwitch", "settings.json");
            }
        }

        public static Settings Load()
        {
            var settings = new Settings();
            if (File.Exists(FilePath))
            {
                try
                {
                    settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? settings;
                }
                catch (JsonException e)
                {
                    throw new FormatException($"The settings file {FilePath} is not valid. Check line {e.LineNumber + 1}.");
                }
            }

            // Preset names aren't case sensitive
            var presets = new Dictionary<string, Preset>(StringComparer.OrdinalIgnoreCase);
            foreach (var preset in settings.Presets ?? new Dictionary<string, Preset>())
            {
                presets[preset.Key] = preset.Value;
            }
            settings.Presets = presets;
            return settings;
        }

        public Preset GetPreset(string name)
        {
            if (!Presets.TryGetValue(name, out Preset preset) || preset == null)
            {
                if (name.Equals(DefaultPreset, StringComparison.OrdinalIgnoreCase))
                {
                    return new Preset { Brightness = 43, Temperature = 4000 };
                }
                throw new UsageException($"There is no preset called \"{name}\". " + (Presets.Count > 0
                    ? "Your presets are: " + string.Join(", ", Presets.Keys)
                    : $"To make it, set the light how you like it, then run: KeyLightSwitch save --preset {name}"));
            }

            if (preset.Brightness < 0 || preset.Brightness > 100
                || preset.Temperature < Kelvin.Min || preset.Temperature > Kelvin.Max)
            {
                throw new FormatException($"The preset \"{name}\" in {FilePath} is not valid. Brightness must be "
                    + $"from 0 to 100, and temperature from {Kelvin.Min} to {Kelvin.Max}.");
            }
            return preset;
        }

        public void Save()
        {
            string path = FilePath;
            string temporary = path + ".new";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                // Replace the file in one step, so that a failure can't leave it half written
                File.WriteAllText(temporary, JsonSerializer.Serialize(this, JsonOptions) + Environment.NewLine);
                File.Move(temporary, path, overwrite: true);
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException)
            {
                try { File.Delete(temporary); } catch (Exception) { }
                throw new InvalidOperationException($"Could not save the settings file {path}: {e.Message}");
            }
        }
    }
}
