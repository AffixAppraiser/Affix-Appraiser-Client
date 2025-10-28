using System;
using System.IO;
using System.Text.Json;

namespace PoECompanionClient
{
    public static class AppSettings
    {
        // Stash scan settings
        public static int StashCellSize { get; set; } = 70;
        public static int StashCellSize24 { get; set; } = 35;  // For 24x24 grid
        public static int StashPositionX { get; set; } = 51;
        public static int StashPositionY { get; set; } = 200;
        public static bool UseStoredStashPosition { get; set; } = true;

        // Settings values with defaults
        // IMPORTANT: Include scheme (http/https). Defaulting to http here.
        public static string ApiUrl { get; set; } = "http://backend-ip:port/endpoint";

        // NEW: Token to send as Bearer auth header
        public static string ApiToken { get; set; } = string.Empty;

        // UI Scaling
        public static string Resolution { get; set; } = "1440p";

        public static bool MinimizeToTray { get; set; } = true;

        // Stash scan timing
        public static double StashScanPauseSeconds { get; set; } = 0;

        // Hotkey settings
        public static string AnalyzeItemHotkey { get; set; } = "Shift+E";
        public static string ScanStashHotkey { get; set; } = "Shift+R";
        public static string ScanStash24Hotkey { get; set; } = "Shift+F";
        public static string CloseWindowHotkey { get; set; } = "Shift+Q";

        // AppSettings.cs
        private static string SettingsFilePath
        {
            get
            {
                // Per-user app data folder for MSIX-installed WPF apps
                string resourcesFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Affix Appraiser",
                    "Resources"
                );

                if (!Directory.Exists(resourcesFolder))
                {
                    Directory.CreateDirectory(resourcesFolder);
                }

                return Path.Combine(resourcesFolder, "settings.json");
            }
        }

        // Load settings from file
        // In AppSettings.LoadSettings method
        // In AppSettings.cs
        public static void LoadSettings()
        {
            try
            {
                string filePath = SettingsFilePath;
                System.Diagnostics.Debug.WriteLine($"Attempting to load settings from: {filePath}");

                if (File.Exists(filePath))
                {
                    string json = File.ReadAllText(filePath);
                    System.Diagnostics.Debug.WriteLine($"Settings file found, content length: {json.Length}");
                    System.Diagnostics.Debug.WriteLine($"Settings file raw content: {json}");

                    try
                    {
                        var settings = JsonSerializer.Deserialize<SettingsData>(json);

                        if (settings != null)
                        {
                            // Apply the settings
                            ApiUrl = NormalizeApiUrl(settings.ApiUrl);
                            ApiToken = settings.Token ?? string.Empty;
                            MinimizeToTray = settings.MinimizeToTray;
                            Resolution = settings.Resolution ?? "1440p";
                            StashCellSize = settings.StashCellSize;
                            StashCellSize24 = settings.StashCellSize24 > 0 ? settings.StashCellSize24 : 35;
                            StashScanPauseSeconds = settings.StashScanPauseSeconds;
                            AnalyzeItemHotkey = settings.AnalyzeItemHotkey;
                            ScanStashHotkey = settings.ScanStashHotkey;
                            ScanStash24Hotkey = settings.ScanStash24Hotkey ?? "Shift+F";
                            CloseWindowHotkey = settings.CloseWindowHotkey;
                            StashPositionX = settings.StashPositionX;
                            StashPositionY = settings.StashPositionY;
                            UseStoredStashPosition = settings.UseStoredStashPosition;

                            System.Diagnostics.Debug.WriteLine($"Successfully loaded settings: " +
                                $"AnalyzeItem={AnalyzeItemHotkey}, " +
                                $"ScanStash={ScanStashHotkey}, " +
                                $"CloseWindow={CloseWindowHotkey}, " +
                                $"PauseSeconds={StashScanPauseSeconds}");
                        }
                        else
                        {
                            System.Diagnostics.Debug.WriteLine("Deserialized settings object was null");
                        }
                    }
                    catch (Exception deserializeEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"Error deserializing settings: {deserializeEx.Message}");
                        System.Diagnostics.Debug.WriteLine($"Error details: {deserializeEx}");
                    }
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine("Settings file not found, using defaults");
                }
            }
            catch (Exception ex)
            {
                // Use default values if loading fails
                System.Diagnostics.Debug.WriteLine($"Error loading settings: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Error details: {ex}");
            }

            // Log the final state of settings, including stash position settings
            System.Diagnostics.Debug.WriteLine($"Final stash position settings after load: " +
                $"StashPositionX={StashPositionX}, " +
                $"StashPositionY={StashPositionY}, " +
                $"UseStoredStashPosition={UseStoredStashPosition}");

            // Log the final state of settings, whether loaded from file or using defaults
            System.Diagnostics.Debug.WriteLine($"Final settings values after load: " +
                $"AnalyzeItem={AnalyzeItemHotkey}, " +
                $"ScanStash={ScanStashHotkey}, " +
                $"CloseWindow={CloseWindowHotkey}, " +
                $"PauseSeconds={StashScanPauseSeconds}");
        }

        // Save settings to file
        // Update SaveSettings method in AppSettings.cs
        public static void SaveSettings()
        {
            try
            {
                var settings = new SettingsData
                {
                    ApiUrl = ApiUrl,
                    Token = ApiToken,
                    Resolution = Resolution,
                    MinimizeToTray = MinimizeToTray,
                    StashCellSize = StashCellSize,
                    StashCellSize24 = StashCellSize24,
                    StashScanPauseSeconds = StashScanPauseSeconds,
                    AnalyzeItemHotkey = AnalyzeItemHotkey,
                    ScanStashHotkey = ScanStashHotkey,
                    ScanStash24Hotkey = ScanStash24Hotkey,
                    CloseWindowHotkey = CloseWindowHotkey,
                    StashPositionX = StashPositionX,
                    StashPositionY = StashPositionY,
                    UseStoredStashPosition = UseStoredStashPosition
                };

                string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });

                // Ensure directory exists
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsFilePath));

                // Write settings
                File.WriteAllText(SettingsFilePath, json);

                System.Diagnostics.Debug.WriteLine($"Settings saved to: {SettingsFilePath}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving settings: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Error details: {ex}");
            }
        }

        // Ensure ApiUrl always includes a scheme.
        private static string NormalizeApiUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return ApiUrl;
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }
            // Default to http if scheme is missing
            return "http://" + url;
        }

        // Settings data container for serialization
        private class SettingsData
        {
            public string ApiUrl { get; set; } = "http://77.37.51.235:3000/rank";
            public string Token { get; set; } = "";
            public string Resolution { get; set; } = "1440p";
            public bool MinimizeToTray { get; set; } = true;
            public int StashCellSize { get; set; } = 70;
            public int StashCellSize24 { get; set; } = 35;
            public double StashScanPauseSeconds { get; set; } = 0;
            public string AnalyzeItemHotkey { get; set; } = "Shift+E";
            public string ScanStashHotkey { get; set; } = "Shift+R";
            public string ScanStash24Hotkey { get; set; } = "Shift+F";
            public string CloseWindowHotkey { get; set; } = "Shift+Q";
            public int StashPositionX { get; set; } = 51;
            public int StashPositionY { get; set; } = 200;
            public bool UseStoredStashPosition { get; set; } = true;
        }
    }
}