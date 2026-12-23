// KeyLightSwitch by Jamie Laundon
// Simple Elgato Key Light Air Light Switch App
// https://github.com/jamielaundon/KeyLightSwitch
// Elgato Key Light Airs are great, but hard to control if you have multiple VLANs that don't support mDNS
//
// Controls Elgato Key Light Air API at http://ip.of.light:9123/elgato/lights 
// JSON looks like: {"numberOfLights":1,"lights":[{"on":1,"brightness":5,"temperature":251}]}
// Reads preferred brightness/temperature settings from settings file
// Running app GETs the current state, and toggles to preferred brightness and temp, or off.
// Command-line options can override the settings, see Options.cs

using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;


namespace KeyLightSwitch
{
    class Program
    {
        const int DefaultPort = 9123;
        const int LowestStepBrightness = 3; // so that dimming never looks like switching off
        static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);

        static readonly HttpClient client = new HttpClient { Timeout = RequestTimeout };

        static async Task SetLightAsync(KeyLightAir light, string path)
        {
            // StringContent sends a Content-Length. PutAsJsonAsync would send a chunked
            // body, which the light's small embedded web server may not accept.
            using var content = new StringContent(
                JsonSerializer.Serialize(light), Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await client.PutAsync(path, content);
            response.EnsureSuccessStatusCode();
        }

        static async Task<KeyLightAir> GetLightAsync(string path)
        {
            using HttpResponseMessage response = await client.GetAsync(path);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<KeyLightAir>();
        }

        // Accepts a full URL (http://192.168.1.50:9123/) or just an address,
        // with or without a port (192.168.1.50). A bare address uses port 9123.
        static Uri ParseAddress(string setting)
        {
            string address = (setting ?? "").Trim().TrimEnd('/');
            bool isBare = !address.Contains("://");

            if (!Uri.TryCreate((isBare ? "http://" + address : address) + "/", UriKind.Absolute, out Uri uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || uri.Host.Length == 0)
            {
                throw new FormatException(
                    $"\"{setting}\" is not a valid address for the light. Use something like 192.168.1.50 or http://192.168.1.50:{DefaultPort}/");
            }

            if (isBare && uri.IsDefaultPort && !address.EndsWith(":80"))
            {
                uri = new UriBuilder(uri) { Port = DefaultPort }.Uri;
            }
            return uri;
        }

        // Returns 0 on success, 1 on any failure, 2 if the command line is wrong
        static async Task<int> Main(string[] args)
        {
            Console.WriteLine("Key Light Switch");

            try
            {
                Options options = Options.Parse(args);
                if (options.Help)
                {
                    Console.WriteLine(Options.Usage);
                    return 0;
                }

                await RunAsync(options);
                return 0;
            }
            catch (UsageException e)
            {
                Console.Error.WriteLine(e.Message);
                Console.Error.WriteLine();
                Console.Error.WriteLine(Options.Usage);
                Popup.ShowErrorIfNoTerminal(e.Message);
                return 2;
            }
            catch (Exception e)
            {
                string message = Describe(e);
                Console.Error.WriteLine(message);
                Popup.ShowErrorIfNoTerminal(message);
                return 1;
            }
        }

        static string Describe(Exception error)
        {
            switch (error)
            {
                case HttpRequestException e when e.StatusCode != null:
                    return $"The light at {client.BaseAddress} returned an error: {(int)e.StatusCode} {e.StatusCode}";
                case HttpRequestException e:
                    return $"Could not connect to the light at {client.BaseAddress}: {e.Message}";
                case TaskCanceledException:
                    return $"The light at {client.BaseAddress} did not respond within {RequestTimeout.TotalSeconds} seconds";
                case JsonException:
                    return $"The device at {client.BaseAddress} sent a reply that was not understood. Is it a Key Light?";
                default:
                    return error.Message;
            }
        }

        // For example "On, brightness 25%, temperature 250 (about 4000K)"
        static string DescribeLight(Light light)
        {
            string kelvin = light.temperature > 0
                ? $" (about {Math.Round(1000000.0 / light.temperature / 50) * 50}K)"
                : "";
            return $"{(light.on == 1 ? "On" : "Off")}, brightness {light.brightness}%, temperature {light.temperature}{kelvin}";
        }

        // Saves the look of the first light that is on, as a preset or as the defaults
        static void SaveLook(KeyLightAir keylight, string preset)
        {
            Light light = keylight.lights.FirstOrDefault(l => l.on == 1)
                ?? throw new InvalidOperationException("The light is off. Turn it on and set it how you like it, then save.");

            int brightness = Math.Clamp(light.brightness, 0, 100);
            int temperature = Math.Clamp(light.temperature, Options.MinTemperature, Options.MaxTemperature);
            if (preset != null)
            {
                SettingsFile.SavePreset(preset, brightness, temperature);
            }
            else
            {
                SettingsFile.SaveDefaults(brightness, temperature);
            }

            string message = $"Saved brightness {brightness}%, temperature {temperature} as "
                + (preset != null ? $"the preset \"{preset}\"" : "your defaults");
            Console.WriteLine(message);
            Popup.ShowInfoIfNoTerminal(message);
        }

        // Changes the brightness or temperature of lights that are on. Lights that are off stay off.
        static async Task AdjustAsync(KeyLightAir keylight, Options options, string url)
        {
            var lightsOn = keylight.lights.Where(light => light.on == 1).ToList();
            if (lightsOn.Count == 0)
            {
                Console.WriteLine("The light is off, so nothing was changed");
                return;
            }

            foreach (Light light in lightsOn)
            {
                if (options.BrightnessStep is int brightnessStep)
                {
                    light.brightness = Math.Clamp(light.brightness + brightnessStep, LowestStepBrightness, 100);
                }
                if (options.TemperatureStep is int temperatureStep)
                {
                    light.temperature = Math.Clamp(
                        light.temperature + temperatureStep, Options.MinTemperature, Options.MaxTemperature);
                }
                light.brightness = options.Brightness ?? light.brightness;
                light.temperature = options.Temperature ?? light.temperature;
                Console.WriteLine($"Setting brightness {light.brightness}, temperature {light.temperature}...");
            }
            await SetLightAsync(keylight, url);
        }

        static async Task RunAsync(Options options)
        {
            client.BaseAddress = ParseAddress(options.Ip ?? Properties.Settings.Default.ip);
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));

            // Values on the command line come first, then the preset, then the defaults
            int brightness = Properties.Settings.Default.brightness;
            int temperature = Properties.Settings.Default.temperature;
            if (options.Preset != null && options.Action != LightAction.Save)
            {
                (brightness, temperature) = SettingsFile.LoadPreset(options.Preset);
            }
            brightness = options.Brightness ?? brightness;
            temperature = options.Temperature ?? temperature;

            var url = "elgato/lights";

            // Get the current light status
            KeyLightAir keylight = await GetLightAsync(url);

            if (keylight?.lights == null || keylight.lights.Count == 0)
            {
                throw new InvalidOperationException($"The device at {client.BaseAddress} did not report any lights");
            }

            if (options.Action == LightAction.Status)
            {
                string status = string.Join(Environment.NewLine, keylight.lights.Select((light, index) =>
                    (keylight.lights.Count > 1 ? $"Light {index + 1}: " : "") + DescribeLight(light)));
                Console.WriteLine(status);
                Popup.ShowInfoIfNoTerminal(status);
                return;
            }

            if (options.Action == LightAction.Save)
            {
                SaveLook(keylight, options.Preset);
                return;
            }

            if (options.HasStep)
            {
                await AdjustAsync(keylight, options, url);
                return;
            }

            // Toggle turns everything off if any light is on, otherwise turns everything on
            bool turnOff = options.Action == LightAction.Off
                || (options.Action == LightAction.Toggle && keylight.lights.Any(light => light.on == 1));

            if (turnOff)
            {
                Console.WriteLine("Turning off...");
                foreach (Light light in keylight.lights)
                {
                    light.on = 0;
                }
            }
            else
            {
                Console.WriteLine("Turning on...");
                foreach (Light light in keylight.lights)
                {
                    light.on = 1;
                    light.brightness = brightness;
                    light.temperature = temperature;
                }
            }

            await SetLightAsync(keylight, url);
        }
    }
}
