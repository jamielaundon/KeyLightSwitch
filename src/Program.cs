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

        // For example "On, brightness 25%, temperature 4000K"
        static string DescribeLight(Light light) =>
            $"{(light.on == 1 ? "On" : "Off")}, brightness {light.brightness}%, temperature {Kelvin.FromLight(light.temperature)}K";

        // Saves the look of the first light that is on, as a preset or as the defaults
        static void SaveLook(KeyLightAir keylight, string preset)
        {
            Light light = keylight.lights.FirstOrDefault(l => l.on == 1)
                ?? throw new InvalidOperationException("The light is off. Turn it on and set it how you like it, then save.");

            int brightness = Math.Clamp(light.brightness, 0, 100);
            int temperature = Kelvin.FromLight(light.temperature);
            if (preset != null)
            {
                SettingsFile.SavePreset(preset, brightness, temperature);
            }
            else
            {
                SettingsFile.SaveDefaults(brightness, temperature);
            }

            string message = $"Saved brightness {brightness}%, temperature {temperature}K as "
                + (preset != null ? $"the preset \"{preset}\"" : "your defaults");
            Console.WriteLine(message);
            Popup.ShowInfoIfNoTerminal(message);
        }

        // Sets a light to a look. Brightness 0 means off.
        static void ApplyLook(Light light, int brightness, int temperature)
        {
            light.on = brightness > 0 ? 1 : 0;
            if (brightness > 0)
            {
                light.brightness = brightness;
                light.temperature = temperature;
            }
        }

        // Handles --brightness, --temperature and --preset without on, off or toggle. Lights that
        // are on keep anything that wasn't asked to change.
        static async Task SetAsync(KeyLightAir keylight, Options options, (int Brightness, int Temperature)? preset, string url)
        {
            bool wasOn = keylight.lights.Any(light => light.on == 1);
            bool turnsOn = preset != null || options.Brightness != null || options.Temperature != null
                || options.BrightnessStep > 0;
            if (!wasOn && !turnsOn)
            {
                Console.WriteLine("The light is off, so nothing was changed");
                return;
            }

            // If some lights are on, leave the others off
            foreach (Light light in keylight.lights.Where(light => !wasOn || light.on == 1))
            {
                int brightness = options.Brightness ?? preset?.Brightness
                    ?? (options.BrightnessStep is int brightnessStep
                        ? Math.Clamp((wasOn ? light.brightness : 0) + brightnessStep, 0, 100)
                        : wasOn ? light.brightness : Properties.Settings.Default.brightness);

                int temperature;
                if ((options.Temperature ?? preset?.Temperature) is int kelvin)
                {
                    temperature = Kelvin.ToLight(kelvin);
                }
                else if (options.TemperatureStep is int temperatureStep)
                {
                    temperature = Kelvin.StepLight(light.temperature, temperatureStep);
                }
                else
                {
                    // Stepping back up after dimming to off keeps the colour it had
                    temperature = wasOn || options.BrightnessStep != null
                        ? light.temperature
                        : Kelvin.ToLight(DefaultTemperature);
                }

                ApplyLook(light, brightness, temperature);
                Console.WriteLine(light.on == 1
                    ? $"Setting brightness {light.brightness}%, temperature {Kelvin.FromLight(light.temperature)}K..."
                    : "Turning off...");
            }
            await SetLightAsync(keylight, url);
        }

        static int DefaultTemperature =>
            Kelvin.FromSettings(Properties.Settings.Default.temperature, "the settings file");

        static async Task RunAsync(Options options)
        {
            client.BaseAddress = ParseAddress(options.Ip ?? Properties.Settings.Default.ip);
            client.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));

            (int Brightness, int Temperature)? preset = null;
            if (options.Preset != null && options.Action != LightAction.Save)
            {
                preset = SettingsFile.LoadPreset(options.Preset);
            }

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

            if (options.Action == LightAction.Set)
            {
                await SetAsync(keylight, options, preset, url);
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
                // Values on the command line come first, then the preset, then the defaults
                int brightness = options.Brightness ?? preset?.Brightness ?? Properties.Settings.Default.brightness;
                int temperature = options.Temperature ?? preset?.Temperature ?? DefaultTemperature;

                Console.WriteLine(brightness > 0 ? "Turning on..." : "Turning off...");
                foreach (Light light in keylight.lights)
                {
                    ApplyLook(light, brightness, Kelvin.ToLight(temperature));
                }
            }

            await SetLightAsync(keylight, url);
        }
    }
}
