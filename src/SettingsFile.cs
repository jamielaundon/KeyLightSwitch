using System;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace KeyLightSwitch
{
    // Reads presets from, and saves values to, the settings file next to the app.
    //
    // Settings.Default.Save() isn't used because it writes to a separate file under AppData,
    // which would then override any changes made by hand to the file next to the app.
    //
    // Presets are stored as: <appSettings><add key="preset.call" value="brightness=40; temperature=4000K" />
    static class SettingsFile
    {
        const string PresetPrefix = "preset.";

        static string FilePath => Path.Combine(AppContext.BaseDirectory, "KeyLightSwitch.dll.config");

        public static (int Brightness, int Temperature) LoadPreset(string name)
        {
            string value = ConfigurationManager.AppSettings[PresetPrefix + name];
            if (value == null)
            {
                var names = ConfigurationManager.AppSettings.AllKeys
                    .Where(key => key.StartsWith(PresetPrefix, StringComparison.OrdinalIgnoreCase))
                    .Select(key => key.Substring(PresetPrefix.Length))
                    .ToList();
                throw new UsageException($"There is no preset called \"{name}\". " + (names.Count > 0
                    ? "Your presets are: " + string.Join(", ", names)
                    : $"To make it, set the light how you like it, then run: KeyLightSwitch save --preset {name}"));
            }

            Match match = Regex.Match(value, @"^\s*brightness\s*=\s*(\w+)\s*;\s*temperature\s*=\s*(\d{1,5})K?\s*;?\s*$", RegexOptions.IgnoreCase);
            try
            {
                if (match.Success)
                {
                    return (Options.ParseNumber("brightness", match.Groups[1].Value, 0, 100),
                        Kelvin.FromSettings(int.Parse(match.Groups[2].Value), $"the preset \"{name}\""));
                }
            }
            catch (UsageException e)
            {
                throw new FormatException($"The preset \"{name}\" in the settings file is not valid: {e.Message}");
            }
            throw new FormatException(
                $"The preset \"{name}\" in the settings file is not valid. It should look like: brightness=40; temperature=4000K");
        }

        public static void SaveDefaults(int brightness, int temperature)
        {
            Edit(root =>
            {
                SetDefault(root, "brightness", brightness);
                SetDefault(root, "temperature", temperature);
            });
        }

        public static void SavePreset(string name, int brightness, int temperature)
        {
            Edit(root =>
            {
                XElement appSettings = root.Element("appSettings");
                if (appSettings == null)
                {
                    appSettings = new XElement("appSettings", "\n  ");
                    root.Add("  ", appSettings, "\n");
                }

                string key = PresetPrefix + name;
                XElement preset = appSettings.Elements("add").FirstOrDefault(element =>
                    string.Equals((string)element.Attribute("key"), key, StringComparison.OrdinalIgnoreCase));
                if (preset == null)
                {
                    preset = new XElement("add", new XAttribute("key", key));
                    appSettings.Add("  ", preset, "\n  ");
                }
                preset.SetAttributeValue("value", $"brightness={brightness}; temperature={temperature}K");
            });
        }

        static void SetDefault(XElement root, string name, int value)
        {
            XElement setting = root.Elements("userSettings").Descendants("setting")
                .FirstOrDefault(element => (string)element.Attribute("name") == name)
                ?? throw new InvalidOperationException($"Could not find the {name} setting in {FilePath}");
            setting.SetElementValue("value", value);
        }

        static void Edit(Action<XElement> change)
        {
            string temporary = FilePath + ".new";
            try
            {
                XDocument document = XDocument.Load(FilePath, LoadOptions.PreserveWhitespace);
                change(document.Root);

                // Replace the file in one step, so that a failure can't leave it half written
                document.Save(temporary, SaveOptions.DisableFormatting);
                File.Move(temporary, FilePath, overwrite: true);
            }
            catch (FileNotFoundException)
            {
                throw new InvalidOperationException($"Could not save, because the settings file is missing: {FilePath}");
            }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException)
            {
                File.Delete(temporary);
                throw new InvalidOperationException($"Could not save to the settings file {FilePath}: {e.Message}");
            }
        }
    }
}
