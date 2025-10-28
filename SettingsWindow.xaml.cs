using System;
using System.IO;
using System.Windows;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using System.Windows.Media;

namespace PoECompanionClient
{
    public partial class SettingsWindow : Window
    {
        // Event for notifying that settings were saved
        public event EventHandler SettingsSaved;

        public SettingsWindow()
        {
            InitializeComponent();

            // Hide window initially
            //this.Visibility = Visibility.Hidden;

            ApplyUIScaling();

            InitializeWebView();

            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
        }

        private async void InitializeWebView()
        {
            try
            {
                var userData = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Affix Appraiser", "WebView2");
                Directory.CreateDirectory(userData);

                var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: userData,
                    options: null);

                await WebViewControl.EnsureCoreWebView2Async(env);

                // Add debugging function to WebView
                await WebViewControl.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                    "window.debug = function(message) { window.chrome.webview.postMessage({debug: message}); }");

                // Handle messages from JavaScript
                WebViewControl.WebMessageReceived += HandleWebMessage;

                // Add NavigationCompleted handler to send settings AFTER page is loaded
                WebViewControl.NavigationCompleted += (s, e) =>
                {
                    System.Diagnostics.Debug.WriteLine("Settings WebView navigation completed");
                    AppSettings.LoadSettings();
                    System.Threading.Thread.Sleep(100);
                    ApplyUIScaling();
                    SendCurrentSettings();
                };

                // Load HTML file
                string appDirectory = AppDomain.CurrentDomain.BaseDirectory;
                string filePath = Path.Combine(appDirectory, "UI", "settings.html");
                if (File.Exists(filePath))
                {
                    System.Diagnostics.Debug.WriteLine($"Loading settings HTML file: {filePath}");
                    WebViewControl.Source = new Uri(filePath);
                }
                else
                {
                    System.Diagnostics.Debug.WriteLine($"Settings HTML file not found: {filePath}");
                    // Fallback to string if file doesn't exist
                    WebViewControl.NavigateToString("<h1>Settings HTML file not found!</h1>");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error initializing settings WebView: {ex.Message}");
                System.Windows.MessageBox.Show($"Error loading settings: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ApplyUIScaling()
        {
            double scale = GetScaleFromResolution(AppSettings.Resolution);

            // Apply scaling to window size
            this.Width = 700 * scale;
            this.Height = 500 * scale;

            // Apply scaling to WebView2 content  
            if (WebViewControl?.CoreWebView2 != null)
            {
                try
                {
                    string zoomScript = $"document.body.style.zoom = '{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}';";
                    WebViewControl.CoreWebView2.ExecuteScriptAsync(zoomScript);
                    //this.Visibility = Visibility.Visible;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error applying WebView zoom: {ex.Message}");
                }
            }

            System.Diagnostics.Debug.WriteLine($"Applied UI scaling to settings: {AppSettings.Resolution} (scale: {scale})");
        }

        private double GetScaleFromResolution(string resolution)
        {
            switch (resolution?.ToLower())
            {
                case "1080p":
                    return 0.75;
                case "4k":
                    return 1.5;
                case "1440p":
                default:
                    return 1.0;
            }
        }

        private void HandleWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            try
            {
                string messageJson = args.WebMessageAsJson;
                System.Diagnostics.Debug.WriteLine($"Message from settings JS: {messageJson}");

                // Check for debug messages
                using (JsonDocument doc = JsonDocument.Parse(messageJson))
                {
                    if (doc.RootElement.TryGetProperty("debug", out JsonElement debugElement))
                    {
                        System.Diagnostics.Debug.WriteLine($"DEBUG from JS: {debugElement.GetString()}");
                        return;
                    }
                }

                // Parse the JSON message
                using (JsonDocument doc = JsonDocument.Parse(messageJson))
                {
                    if (doc.RootElement.TryGetProperty("command", out JsonElement commandElement))
                    {
                        string command = commandElement.GetString();
                        System.Diagnostics.Debug.WriteLine($"Processing command: {command}");

                        switch (command)
                        {
                            case "getSettings":
                                System.Diagnostics.Debug.WriteLine("Received getSettings command from JavaScript");

                                // Force reload settings to ensure we have the latest
                                AppSettings.LoadSettings();

                                SendCurrentSettings();
                                break;

                            case "saveSettings":
                                if (doc.RootElement.TryGetProperty("settings", out JsonElement settingsElement))
                                {
                                    SaveSettings(settingsElement);
                                }
                                break;
                            case "openResourcesFolder":
                                OpenResourcesFolder();
                                break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error handling web message: {ex.Message}");
            }
        }

        private void OpenResourcesFolder()
        {
            try
            {
                string resourcesFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Affix Appraiser",
                    "Resources"
                );

                if (!Directory.Exists(resourcesFolder))
                {
                    Directory.CreateDirectory(resourcesFolder);
                }

                System.Diagnostics.Process.Start("explorer.exe", resourcesFolder);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error opening resources folder: {ex.Message}");
            }
        }

        private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            this.DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        public void RefreshSettings()
        {
            System.Diagnostics.Debug.WriteLine("Refreshing settings in settings window");
            // Reload settings from file
            AppSettings.LoadSettings();
            // Send updated settings to the WebView
            SendCurrentSettings();
        }

        private void SendCurrentSettings()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine("SendCurrentSettings called - direct access to AppSettings");

                // Force reload settings to ensure we have the latest
                AppSettings.LoadSettings();

                // Log what's stored in AppSettings
                System.Diagnostics.Debug.WriteLine($"Direct AppSettings values: " +
                    $"CloseWindow={AppSettings.CloseWindowHotkey}, " +
                    $"AnalyzeItem={AppSettings.AnalyzeItemHotkey}, " +
                    $"ScanStash={AppSettings.ScanStashHotkey}, " +
                    $"PauseSeconds={AppSettings.StashScanPauseSeconds}");

                // Log stash position settings specifically
                System.Diagnostics.Debug.WriteLine($"Direct stash position values: " +
                    $"StashPositionX={AppSettings.StashPositionX}, " +
                    $"StashPositionY={AppSettings.StashPositionY}, " +
                    $"UseStoredStashPosition={AppSettings.UseStoredStashPosition}");

                // Create response object directly from AppSettings
                var response = new
                {
                    command = "settings",
                    settings = new
                    {
                        token = AppSettings.ApiToken, // <— NEW
                        resolution = AppSettings.Resolution,
                        hotkeys = new
                        {
                            closeWindow = AppSettings.CloseWindowHotkey,
                            analyzeItem = AppSettings.AnalyzeItemHotkey,
                            scanStash = AppSettings.ScanStashHotkey,
                            scanStash24 = AppSettings.ScanStash24Hotkey
                        },
                        stashScan = new
                        {
                            cellSize = AppSettings.StashCellSize,
                            cellSize24 = AppSettings.StashCellSize24,
                            pauseSeconds = AppSettings.StashScanPauseSeconds,
                            positionX = AppSettings.StashPositionX,
                            positionY = AppSettings.StashPositionY,
                            useStoredPosition = AppSettings.UseStoredStashPosition
                        }
                    }
                };

                // Create JSON serializer options with camelCase naming
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                    WriteIndented = true
                };

                // Convert to JSON and log it
                string json = JsonSerializer.Serialize(response, options);
                System.Diagnostics.Debug.WriteLine($"JSON object to send: {json}");

                // Send to WebView
                WebViewControl.CoreWebView2.PostWebMessageAsString(json);
                System.Diagnostics.Debug.WriteLine("Settings JSON sent to WebView");

                // Also inject debug script to check what the UI receives
                string debugScript = $@"
                    console.log('Received settings from C#:', {json});
                    if (window.debug) {{
                        window.debug('Received settings: ' + JSON.stringify({json}));
                    }}
                ";
                WebViewControl.CoreWebView2.ExecuteScriptAsync(debugScript);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error sending settings: {ex.Message}");
            }
        }

        private void SaveSettings(JsonElement settingsElement)
        {
            try
            {
                // Parse hotkeys
                if (settingsElement.TryGetProperty("hotkeys", out JsonElement hotkeysElement))
                {
                    if (hotkeysElement.TryGetProperty("closeWindow", out JsonElement closeWindowElement))
                    {
                        AppSettings.CloseWindowHotkey = closeWindowElement.GetString();
                    }

                    if (hotkeysElement.TryGetProperty("analyzeItem", out JsonElement analyzeItemElement))
                    {
                        AppSettings.AnalyzeItemHotkey = analyzeItemElement.GetString();
                    }

                    if (hotkeysElement.TryGetProperty("scanStash", out JsonElement scanStashElement))
                    {
                        AppSettings.ScanStashHotkey = scanStashElement.GetString();
                    }
                    if (hotkeysElement.TryGetProperty("scanStash24", out JsonElement scanStash24Element))
                    {
                        AppSettings.ScanStash24Hotkey = scanStash24Element.GetString();
                    }

                }

                if (settingsElement.TryGetProperty("token", out JsonElement tokenElement))
                {
                    AppSettings.ApiToken = tokenElement.GetString();
                }

                if (settingsElement.TryGetProperty("resolution", out JsonElement resolutionElement))
                {
                    AppSettings.Resolution = resolutionElement.GetString();
                }

                // Parse stash scan settings
                if (settingsElement.TryGetProperty("stashScan", out JsonElement stashScanElement))
                {
                    if (stashScanElement.TryGetProperty("cellSize", out JsonElement cellSizeElement))
                    {
                        AppSettings.StashCellSize = cellSizeElement.GetInt32();
                    }
                    if (stashScanElement.TryGetProperty("cellSize24", out JsonElement cellSize24Element))
                    {
                        AppSettings.StashCellSize24 = cellSize24Element.GetInt32();
                    }
                    if (stashScanElement.TryGetProperty("pauseSeconds", out JsonElement pauseSecondsElement))
                    {
                        AppSettings.StashScanPauseSeconds = pauseSecondsElement.GetDouble();
                    }

                    if (stashScanElement.TryGetProperty("positionX", out JsonElement positionXElement))
                    {
                        AppSettings.StashPositionX = positionXElement.GetInt32();
                    }

                    if (stashScanElement.TryGetProperty("positionY", out JsonElement positionYElement))
                    {
                        AppSettings.StashPositionY = positionYElement.GetInt32();
                    }

                    if (stashScanElement.TryGetProperty("useStoredPosition", out JsonElement useStoredPositionElement))
                    {
                        AppSettings.UseStoredStashPosition = useStoredPositionElement.GetBoolean();
                    }
                }

                // Log final stash position settings
                System.Diagnostics.Debug.WriteLine($"Stash position settings saved: " +
                    $"StashPositionX={AppSettings.StashPositionX}, " +
                    $"StashPositionY={AppSettings.StashPositionY}, " +
                    $"UseStoredStashPosition={AppSettings.UseStoredStashPosition}");

                // Save to file
                AppSettings.SaveSettings();

                // Apply scaling to this window immediately
                ApplyUIScaling();

                // Notify MainWindow to apply scaling
                if (System.Windows.Application.Current.MainWindow is MainWindow mainWindow)
                {
                    mainWindow.ApplyUIScaling();
                }

                // Log final settings
                System.Diagnostics.Debug.WriteLine($"Settings saved: " +
                    $"CloseWindow={AppSettings.CloseWindowHotkey}, " +
                    $"AnalyzeItem={AppSettings.AnalyzeItemHotkey}, " +
                    $"ScanStash={AppSettings.ScanStashHotkey}, " +
                    $"PauseSeconds={AppSettings.StashScanPauseSeconds}");

                // Send success response
                var response = new
                {
                    command = "saveResult",
                    success = true
                };

                string json = JsonSerializer.Serialize(response);

                // Log that settings were saved and event is being raised
                System.Diagnostics.Debug.WriteLine("Settings saved, raising SettingsSaved event");

                // Notify that settings were saved
                SettingsSaved?.Invoke(this, EventArgs.Empty);
                System.Diagnostics.Debug.WriteLine("SettingsSaved event raised");

                WebViewControl.CoreWebView2.PostWebMessageAsString(json);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error saving settings: {ex.Message}");

                // Send error response
                var response = new
                {
                    command = "saveResult",
                    success = false,
                    error = ex.Message
                };

                string json = JsonSerializer.Serialize(response);
                WebViewControl.CoreWebView2.PostWebMessageAsString(json);
            }
        }
    }
}