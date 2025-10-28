using System;
using System.IO;
using System.Windows;
using System.Net.Http;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Diagnostics;
using System.Drawing;
using Forms = System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using System.Text.Json;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

using Gma.System.MouseKeyHook;
using System.Windows.Media;
using System.Windows.Controls;

namespace PoECompanionClient
{
    public partial class MainWindow : Window
    {

        private IKeyboardMouseEvents _globalHook;
        private bool isStashScanAvtive = false;

        // Key binding configuration
        private System.Windows.Forms.Keys ScanItemKey = System.Windows.Forms.Keys.E;
        private System.Windows.Forms.Keys ScanItemModifier = System.Windows.Forms.Keys.Shift;
        private System.Windows.Forms.Keys StashScanKey = System.Windows.Forms.Keys.R;
        private System.Windows.Forms.Keys StashScanModifier = System.Windows.Forms.Keys.Shift;
        private System.Windows.Forms.Keys StashScan24Key = System.Windows.Forms.Keys.F;
        private System.Windows.Forms.Keys StashScan24Modifier = System.Windows.Forms.Keys.Shift;
        private System.Windows.Forms.Keys CloseWindowKey = System.Windows.Forms.Keys.Q;
        private System.Windows.Forms.Keys CloseWindowModifier = System.Windows.Forms.Keys.Shift;
        private System.Windows.Forms.Keys AlternateCloseKey = System.Windows.Forms.Keys.Escape;

        [DllImport("user32.dll")]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_RESTORE = 9;

        /// <----------------------> ///

        private AnalysisDataManager analysisDataManager;

        private System.Threading.CancellationTokenSource stashScanCancellationSource;

        private bool isStashScanInProgress = false;

        private bool isOperationInProgress = false;

        public bool IsStashScanInProgress => isStashScanInProgress;

        public SettingsWindow SettingsWindow => settingsWindow;

        private List<System.Drawing.Point> StashGridCoordinates { get; set; }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, IntPtr dwExtraInfo);

        // Constants for mouse_event
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;

        // Structure to store cursor position
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        private double fullWidth;
        private double fullHeight;
        private double fullLeft;
        private double fullTop;
        private readonly double loadingWidth = 400; // Width of the loading window
        private readonly double loadingHeight = 250; // Height of the loading window

        private bool isWebViewInitialized = false;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        // Window position constants
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        // SetWindowPos flags
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        // Window style constants
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        // Add these imports for the key state functions
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private const int VK_CONTROL = 0x11; // VK_CONTROL constant for Ctrl key

        // Add these DLL imports at the top of your MainWindow class where other imports are:
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        // Add this field to the MainWindow class (near the top with other private fields)
        private bool isFirstWindowOpen = true;

        private string pendingJsonResponse = null;
        private string lastJsonResponse = null;

        private string resourcesFolder;
        private List<ItemData> collectedItems = new List<ItemData>();

        private readonly HttpClient httpClient = new HttpClient();

        // System tray components
        private Forms.NotifyIcon trayIcon;
        private Forms.ContextMenuStrip trayMenu;

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

        private const int KEYEVENTF_KEYDOWN = 0x0000;
        private const int KEYEVENTF_KEYUP = 0x0002;
        private const byte VK_MENU = 0x12; // Alt key
        private const byte VK_C = 0x43;

        // Settings window
        private SettingsWindow settingsWindow;

        public MainWindow()
        {
            InitializeComponent();

            this.Title = "Affix Appraiser";

            Debug.WriteLine("Ensuring settings are loaded before keybinding setup");
            AppSettings.LoadSettings(); // Force reload settings again

            RefreshHotkeys();

            // Apply UI scaling
            ApplyUIScaling();

            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;

            // Apply scaling to determine proper sizes
            double scale = GetScaleFromResolution(AppSettings.Resolution);

            // Store scaled dimensions 
            fullWidth = 1010 * scale;
            fullHeight = 720 * scale;

            // Set scaled loading window size
            double scaledLoadingWidth = loadingWidth * scale;
            double scaledLoadingHeight = loadingHeight * scale;
            this.Width = scaledLoadingWidth;
            this.Height = scaledLoadingHeight;

            // Center the loading window
            CenterLoadingWindow();

            // Apply scaling to loading overlay content
            ApplyLoadingOverlayScaling();

            // Hide the WebView control completely until we need it
            WebViewControl.Visibility = Visibility.Collapsed;

            this.ShowInTaskbar = false;

            Loaded += OnLoaded;
            Closed += OnClosed;

            isStashScanAvtive = false;

            MakeWindowAlwaysOnTopWithoutFocus();

            // Initialize everything else
            SetupSystemTray();



            resourcesFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Affix Appraiser",
                "Resources"
            );



            // Create the resources directory if it does not exist ---- Have this be automatically in the install dict
            Directory.CreateDirectory(resourcesFolder);




            // Add this to the constructor after setting resourcesFolder
            analysisDataManager = new AnalysisDataManager(resourcesFolder);

            Debug.WriteLine($"Resources folder set to: {resourcesFolder}");

            // Then initialize the web view
            InitializeWebViewWithLoading();
        }

        private void RefreshHotkeys()
        {
            try
            {
                // Parse Analyze Item hotkey
                ParseHotkey(AppSettings.AnalyzeItemHotkey, out ScanItemModifier, out ScanItemKey);

                // Parse Stash Scan 24x24 hotkey
                ParseHotkey(AppSettings.ScanStash24Hotkey, out StashScan24Modifier, out StashScan24Key);

                // Parse Stash Scan hotkey
                ParseHotkey(AppSettings.ScanStashHotkey, out StashScanModifier, out StashScanKey);

                // Parse Close Window hotkey
                ParseHotkey(AppSettings.CloseWindowHotkey, out CloseWindowModifier, out CloseWindowKey);

                Debug.WriteLine($"Hotkeys refreshed - Analyze: {AppSettings.AnalyzeItemHotkey}, Stash: {AppSettings.ScanStashHotkey}, Close: {AppSettings.CloseWindowHotkey}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error refreshing hotkeys: {ex.Message}");
            }
        }

        public void ApplyUIScaling()
        {
            double scale = GetScaleFromResolution(AppSettings.Resolution);

            // Apply scaling to window size
            this.Width = 1010 * scale;
            this.Height = 720 * scale;

            // Apply scaling to WebView2 content
            if (isWebViewInitialized && WebViewControl?.CoreWebView2 != null)
            {
                try
                {
                    string zoomScript = $"document.body.style.zoom = '{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}';";
                    WebViewControl.CoreWebView2.ExecuteScriptAsync(zoomScript);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Error applying WebView zoom: {ex.Message}");
                }
            }

            // Update stored dimensions for loading window
            fullWidth = this.Width;
            fullHeight = this.Height;

            Debug.WriteLine($"Applied UI scaling: {AppSettings.Resolution} (scale: {scale})");
        }

        private double GetScaleFromResolution(string resolution)
        {
            switch (resolution?.ToLower())
            {
                case "1080p":
                    return 0.80;
                case "4k":
                    return 1.5;
                case "1440p":
                default:
                    return 1.0;
            }
        }

        private void ApplyLoadingOverlayScaling()
        {
            double scale = GetScaleFromResolution(AppSettings.Resolution);

            // Find the StackPanel inside LoadingOverlay
            if (LoadingOverlay != null && LoadingOverlay.Children.Count > 0)
            {
                var stackPanel = LoadingOverlay.Children[0] as StackPanel;
                if (stackPanel != null)
                {
                    // Apply scaling transform to the StackPanel content
                    var scaleTransform = new ScaleTransform(scale, scale);
                    stackPanel.RenderTransform = scaleTransform;
                    stackPanel.RenderTransformOrigin = new System.Windows.Point(0.5, 0.5);

                    // Adjust margins based on scale
                    var scaledMargin = new Thickness(15 * scale);
                    stackPanel.Margin = scaledMargin;

                    Debug.WriteLine($"Applied loading overlay content scaling: {scale}");
                }
            }
        }

        private void ParseHotkey(string hotkeyString, out System.Windows.Forms.Keys modifier, out System.Windows.Forms.Keys key)
        {
            modifier = System.Windows.Forms.Keys.None;
            key = System.Windows.Forms.Keys.None;

            if (string.IsNullOrEmpty(hotkeyString)) return;

            string[] parts = hotkeyString.Split('+');

            // Handle single key without modifier
            if (parts.Length == 1)
            {
                key = ParseKey(parts[0]);
                return;
            }

            // Handle modifier + key
            for (int i = 0; i < parts.Length - 1; i++)
            {
                switch (parts[i].ToLower())
                {
                    case "ctrl":
                    case "control":
                        modifier |= System.Windows.Forms.Keys.Control;
                        break;
                    case "alt":
                        modifier |= System.Windows.Forms.Keys.Alt;
                        break;
                    case "shift":
                        modifier |= System.Windows.Forms.Keys.Shift;
                        break;
                }
            }

            // Parse the main key
            key = ParseKey(parts[parts.Length - 1]);
        }

        private System.Windows.Forms.Keys ParseKey(string keyString)
        {
            keyString = keyString.Trim().ToUpper();

            // Handle special keys
            switch (keyString)
            {
                case "SPACE":
                    return System.Windows.Forms.Keys.Space;
                case "ESCAPE":
                case "ESC":
                    return System.Windows.Forms.Keys.Escape;
            }

            // Try to parse as enum
            if (Enum.TryParse<System.Windows.Forms.Keys>(keyString, true, out var result))
            {
                return result;
            }

            // If single character, use the character code
            if (keyString.Length == 1)
            {
                return (System.Windows.Forms.Keys)keyString[0];
            }

            Debug.WriteLine($"Could not parse key: {keyString}");
            return System.Windows.Forms.Keys.None;
        }

        private string GetHotkeyDisplayString(string hotkeyString)
        {
            if (string.IsNullOrEmpty(hotkeyString)) return "Not Set";
            return hotkeyString;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            _globalHook = Hook.GlobalEvents();
            _globalHook.KeyDown += OnGlobalKeyDown;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            _globalHook.KeyDown -= OnGlobalKeyDown;
            _globalHook.Dispose();

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
        }

        private async void InitializeWebViewWithLoading()
        {
            Debug.WriteLine("Starting WebView initialization process");

            // Make sure loading overlay is visible and WebView is hidden
            LoadingOverlay.Visibility = Visibility.Visible;
            WebViewControl.Visibility = Visibility.Collapsed;

            // Add flag to track initialization
            isWebViewInitialized = false;

            // Flags to track conditions for hiding the window
            bool minTimeElapsed = false;
            bool webViewReady = false;

            // Function to check if we should hide the window
            void CheckHideConditions()
            {
                if (minTimeElapsed && webViewReady)
                {
                    Debug.WriteLine("Both minimum time elapsed and WebView ready, preparing WebView mode");

                    // Resize to full dimensions and position
                    this.Width = fullWidth;
                    this.Height = fullHeight;
                    this.Left = fullLeft;
                    this.Top = fullTop;

                    // Apply UI scaling to WebView content now
                    ApplyUIScaling();

                    // Hide loading overlay and show WebView
                    LoadingOverlay.Visibility = Visibility.Collapsed;
                    WebViewControl.Visibility = Visibility.Visible;

                    // Hide the window - it will be shown when user activates analysis
                    //this.Hide();
                }
            }

            // Start a timer to track minimum display time (2 seconds)
            DispatcherTimer minTimeTimer = new DispatcherTimer();
            minTimeTimer.Interval = TimeSpan.FromSeconds(2);
            minTimeTimer.Tick += (s, e) =>
            {
                minTimeElapsed = true;
                minTimeTimer.Stop();
                LoadingStatusText.Text = webViewReady ? "Ready!" : "Still initializing components...";
                Debug.WriteLine("Minimum time elapsed");
                CheckHideConditions();
            };
            minTimeTimer.Start();

            // Configure WebView initialization handlers
            WebViewControl.CoreWebView2InitializationCompleted += (sender, e) =>
            {
                Debug.WriteLine("WebView2 initialization completed");
                if (e.IsSuccess)
                {
                    Debug.WriteLine("WebView2 initialization successful");
                    LoadingStatusText.Text = minTimeElapsed ? "Ready!" : "Loading application interface...";

                    // Mark WebView as initialized
                    webViewReady = true;
                    isWebViewInitialized = true;

                    // Check if we should hide now
                    CheckHideConditions();
                }
                else
                {
                    Debug.WriteLine($"WebView2 initialization failed: {e.InitializationException.Message}");
                    LoadingStatusText.Text = "Error: Failed to initialize components";

                    // Still hide after minimum time even if initialization failed
                    webViewReady = true;
                    CheckHideConditions();
                }
            };

            try
            {
                // Begin initialization
                var userData = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Affix Appraiser", "WebView2");
                Directory.CreateDirectory(userData);

                var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: userData,
                    options: null);

                await WebViewControl.EnsureCoreWebView2Async(env);

                // Load HTML file
                string appDirectory = AppDomain.CurrentDomain.BaseDirectory;
                string filePath = Path.Combine(appDirectory, "UI", "index.html");
                if (File.Exists(filePath))
                {
                    Debug.WriteLine($"Loading HTML file: {filePath}");
                    LoadingStatusText.Text = "Loading user interface...";

                    WebViewControl.Source = new Uri(filePath);

                    // Wait for page to load
                    var pageLoadCompletionSource = new TaskCompletionSource<bool>();
                    WebViewControl.NavigationCompleted += (s, e) =>
                    {
                        Debug.WriteLine("WebView navigation completed");
                        LoadingStatusText.Text = "Interface loaded, finalizing...";
                        pageLoadCompletionSource.TrySetResult(true);

                        // Set up message handler
                        SetupWebViewMessageHandler();
                        CheckForUpdates();
                        // WebView is ready but don't apply scaling yet - will be done after hiding
                    };

                    // Wait up to 5 seconds for page to load
                    await Task.WhenAny(pageLoadCompletionSource.Task, Task.Delay(5000));
                }
                else
                {
                    Debug.WriteLine($"HTML file not found: {filePath}");
                    LoadingStatusText.Text = "Error: Interface files not found";
                    System.Windows.MessageBox.Show($"index.html not found! Looking for: {filePath}");

                    // Mark as ready to hide after error, even if WebView failed
                    webViewReady = true;
                    CheckHideConditions();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error initializing WebView: {ex.Message}\n{ex.StackTrace}");
                LoadingStatusText.Text = $"Error: {ex.Message}";

                // Mark as ready to hide after error
                webViewReady = true;
                CheckHideConditions();
            }
        }

        private void OnGlobalKeyDown(object sender, System.Windows.Forms.KeyEventArgs e)
        {

            string foregroundApp = GetForegroundApp();

            if (!string.IsNullOrEmpty(foregroundApp))
            {

                string appNameLower = foregroundApp.ToLower();

                Debug.WriteLine("App name: " + appNameLower);


                if (e.Modifiers == ScanItemModifier &&
                    e.KeyCode == ScanItemKey)
                {
                    Debug.WriteLine("shift+e");
                    if (appNameLower.Contains("pathofexile") || appNameLower.Contains("affixappraiser"))
                    {
                        if (isOperationInProgress) return;
                        e.SuppressKeyPress = true;
                        HandleAnylizeItem();
                    }
                }

                if (e.Modifiers == StashScanModifier &&
                    e.KeyCode == StashScanKey)
                {
                    Debug.WriteLine("Shift+r");

                    string currentProcessName = Process.GetCurrentProcess().ProcessName.ToLower();

                    if (appNameLower.Contains("pathofexile") || appNameLower.Contains("affixappraiser"))
                    {
                        if (isOperationInProgress) return;
                        e.SuppressKeyPress = true;
                        HandleStashScan(12);
                    }
                }

                if (e.Modifiers == StashScan24Modifier &&
                    e.KeyCode == StashScan24Key)
                {
                    Debug.WriteLine("Shift+f");

                    string currentProcessName = Process.GetCurrentProcess().ProcessName.ToLower();

                    if (appNameLower.Contains("pathofexile") || appNameLower.Contains("affixappraiser"))
                    {
                        if (isOperationInProgress) return;
                        e.SuppressKeyPress = true;
                        HandleStashScan(24);
                    }
                }

                if (e.Modifiers == CloseWindowModifier &&
                    e.KeyCode == CloseWindowKey)
                {
                    Debug.WriteLine("Shif+q");

                    if (isStashScanAvtive)
                    {
                        e.SuppressKeyPress = true;

                        if (stashScanCancellationSource != null)
                        {
                            Debug.WriteLine("stashScanCancellationSource not null");
                            // Check if we have items to process
                            bool hadItemsCollected = collectedItems.Count > 0;
                            stashScanCancellationSource.Cancel();

                            isStashScanAvtive = false;

                            Debug.WriteLine("Scan stopped");

                            // Wait for scan to stop
                            System.Threading.Thread.Sleep(100);
                            // Process collected items
                            if (hadItemsCollected)
                            {
                                Debug.WriteLine($"Processing {collectedItems.Count} items");
                                SaveItemDataToJson();
                                ShowMessage("Analyzing item data...", MessageType.Loading);
                                FetchItemAnalysisData();
                            }
                            else {
                                ShowMessage("No items found in stash tab", MessageType.Info, 2000);
                            }
                        }

                    }
                    else
                    {
                        string currentProcessName = Process.GetCurrentProcess().ProcessName.ToLower();
                        if (appNameLower.Contains("pathofexile") || appNameLower == currentProcessName)
                        {

                            if (settingsWindow != null && settingsWindow.IsLoaded && settingsWindow.IsVisible)
                            {
                                Debug.WriteLine("CloseWindow: Closing settings window");
                                settingsWindow.Close();
                                e.SuppressKeyPress = true;
                            }
                            else if (this.IsVisible)
                            {
                                Debug.WriteLine("CloseWindow: Hiding main window");
                                this.Hide();
                                e.SuppressKeyPress = true;
                            }

                        }
                    }

                }

                // Escape
                if (e.KeyCode == AlternateCloseKey)
                {
                    Debug.WriteLine("Escape");

                    if (isStashScanAvtive)
                    {
                        e.SuppressKeyPress = true;

                        if (stashScanCancellationSource != null)
                        {
                            Debug.WriteLine("stashScanCancellationSource not null");
                            // Check if we have items to process
                            bool hadItemsCollected = collectedItems.Count > 0;
                            stashScanCancellationSource.Cancel();

                            isStashScanAvtive = false;

                            Debug.WriteLine("Scan stopped");

                            // Wait for scan to stop
                            System.Threading.Thread.Sleep(100);
                            // Process collected items
                            if (hadItemsCollected)
                            {
                                Debug.WriteLine($"Processing {collectedItems.Count} items");
                                SaveItemDataToJson();
                                ShowMessage("Analyzing item data...", MessageType.Loading);
                                FetchItemAnalysisData();
                            }
                            else {
                                ShowMessage("No items found in stash tab", MessageType.Info, 2000);
                            }
                        }

                    }
                    else
                    {
                        string currentProcessName = Process.GetCurrentProcess().ProcessName.ToLower();
                        if (appNameLower.Contains("pathofexile") || appNameLower == currentProcessName)
                        {

                            if (settingsWindow != null && settingsWindow.IsLoaded && settingsWindow.IsVisible)
                            {
                                Debug.WriteLine("CloseWindow: Closing settings window");
                                settingsWindow.Close();
                                e.SuppressKeyPress = true;
                            }
                            else if (this.IsVisible)
                            {
                                Debug.WriteLine("CloseWindow: Hiding main window");
                                this.Hide();
                                e.SuppressKeyPress = true;
                            }

                        }
                    }

                }
            }

        }

        private void HandleAnylizeItem()
        {
            isOperationInProgress = true;

            ShowAnalysisWindow();

            ShowMessage("Analyzing item data...", MessageType.Loading);

            CollectClipboardItemData();
        }

        private void HandleStashScan(int gridSize)
        {

            isOperationInProgress = true;

            try
            {
                Debug.WriteLine("Scan Stash hotkey pressed: Setting up stash grid");

                // Focus the PoE window before sending keyboard commands
                FocusPoEWindow();

                // Get current mouse position or use stored position based on setting
                System.Drawing.Point firstCellCenter;
                if (AppSettings.UseStoredStashPosition)
                {
                    // Use the stored position from settings
                    firstCellCenter = new System.Drawing.Point(AppSettings.StashPositionX, AppSettings.StashPositionY);
                    Debug.WriteLine($"Using stored position X: {firstCellCenter.X}, Y: {firstCellCenter.Y} as first cell center");
                }
                else
                {
                    // Use current mouse position
                    POINT cursorPos1;
                    if (GetCursorPos(out cursorPos1))
                    {
                        firstCellCenter = new System.Drawing.Point(cursorPos1.X, cursorPos1.Y);
                        Debug.WriteLine($"Using mouse position X: {firstCellCenter.X}, Y: {firstCellCenter.Y} as first cell center");

                        // Store this position in settings for future use
                        AppSettings.StashPositionX = firstCellCenter.X;
                        AppSettings.StashPositionY = firstCellCenter.Y;
                        AppSettings.SaveSettings(); // Save to persist the position

                        // Notify settings window if open
                        NotifySettingsWindowOfPositionChange();
                    }
                    else
                    {
                        Debug.WriteLine("Failed to get cursor position");
                        ShowMessage("Failed to get cursor position", MessageType.Error);
                        return;
                    }
                }

                // Calculate all grid coordinates
                StashGridCoordinates = CalculateGridCoordinates(firstCellCenter, gridSize);

                // Check if grid coordinates are available
                if (StashGridCoordinates == null || StashGridCoordinates.Count == 0)
                {
                    Debug.WriteLine("No stash grid coordinates defined");
                    ShowMessage("Please define stash grid first while hovering over first cell", MessageType.Error);
                    return;
                }

                ShowAnalysisWindow();

                // Create new cancellation token source
                stashScanCancellationSource = new System.Threading.CancellationTokenSource();

                // Start the stash scan with the token
                CollectStashItemData(stashScanCancellationSource.Token, gridSize);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in Scan Stash hotkey handler: {ex.Message}");
                ShowMessage($"Error scanning the stash", MessageType.Error);
                isStashScanAvtive = false;
                isOperationInProgress = false;
            }

        }

        private List<System.Drawing.Point> CalculateGridCoordinates(System.Drawing.Point firstCellCenter, int gridSize)
        {
            Debug.WriteLine($"Calculating grid coordinates with first cell at: {firstCellCenter.X}, {firstCellCenter.Y}");

            int CELL_SIZE = gridSize == 24 ? AppSettings.StashCellSize24 : AppSettings.StashCellSize;

            List<System.Drawing.Point> gridCoordinates = new List<System.Drawing.Point>();

            // Calculate the top-left corner of the grid based on the first cell's center
            int gridStartX = firstCellCenter.X - (CELL_SIZE / 2);
            int gridStartY = firstCellCenter.Y - (CELL_SIZE / 2);

            // Calculate center coordinates for all cells
            for (int row = 0; row < gridSize; row++)
            {
                for (int col = 0; col < gridSize; col++)
                {
                    // For the first cell (0,0), this will return the original firstCellCenter
                    int cellCenterX = gridStartX + (col * CELL_SIZE) + (CELL_SIZE / 2);
                    int cellCenterY = gridStartY + (row * CELL_SIZE) + (CELL_SIZE / 2);

                    gridCoordinates.Add(new System.Drawing.Point(cellCenterX, cellCenterY));

                    // Log every 20th coordinate to avoid flooding the debug output
                    if ((row * gridSize + col) % 20 == 0 || row == 0 && col == 0 || row == gridSize - 1 && col == gridSize - 1)
                    {
                        Debug.WriteLine($"Cell ({row},{col}) center: {cellCenterX}, {cellCenterY}");
                    }
                }
            }

            Debug.WriteLine($"Calculated {gridCoordinates.Count} grid cells using cell size: {CELL_SIZE}px");
            return gridCoordinates;
        }

        private async void CollectStashItemData(System.Threading.CancellationToken cancellationToken = default, int gridSize = 12) 
        { 
            
            if (StashGridCoordinates == null || StashGridCoordinates.Count == 0)
            {
                Debug.WriteLine("No stash grid coordinates defined. First press the stash scan shortcut while hovering over the first cell.");
                ShowMessage("No stash grid coordinates defined. First press the stash scan shortcut while hovering over the first cell.", MessageType.Error);
                return;
            }

            try
            {
                // Set flag to indicate scan is in progress
                isStashScanInProgress = true;

                isStashScanAvtive = true;

                // Add flag to track if this is the first mouse movement
                bool isFirstMouseMovement = true;

                Debug.WriteLine($"Starting stash scan of {StashGridCoordinates.Count} cells");
                Debug.WriteLine($"Using scan settings: CellSize={AppSettings.StashCellSize}, Pause={AppSettings.StashScanPauseSeconds:F1}s");

                string stopScanHotkey = GetHotkeyDisplayString(AppSettings.CloseWindowHotkey);

                ShowMessage($"<div style=\"text-align:center\">Scanning stash...</div><div style=\"text-align:center\">Don't move the mouse while scanning!</div><div style=\"text-align:center\">Press <strong style='color:#C6A66C'>ESC</strong> to stop the scan and analyze collected items</div>", MessageType.Loading);
                
                // Clear previous items before batch processing
                collectedItems.Clear();

                // Grid tracking for occupied cells
                bool[,] gridTaken = new bool[gridSize, gridSize];

                // Track progress
                int processedCells = 0;
                int foundItems = 0;

                // Calculate pause duration in milliseconds
                int pauseDuration = (int)(AppSettings.StashScanPauseSeconds * 1000);

                // Try to process each cell
                for (int index = 0; index < StashGridCoordinates.Count; index++)
                {
                    // Check for cancellation request
                    if (cancellationToken.IsCancellationRequested)
                    {
                        Debug.WriteLine("Stash scan cancelled by user");
                        //ShowMessage("Stash scan cancelled", MessageType.Info, 2000);
                        return;
                    }

                    int row = index / gridSize;
                    int col = index % gridSize;

                    // Skip if cell is already known to be part of a larger item
                    if (gridTaken[row, col])
                    {
                        Debug.WriteLine($"Skipping cell ({row},{col}) - already part of another item");
                        continue;
                    }

                    var cellPosition = StashGridCoordinates[index];

                    // Apply offsets based on position
                    int xPos = cellPosition.X;
                    int yPos = cellPosition.Y;

                    Debug.WriteLine($"Processing cell ({row},{col}) at {xPos}, {yPos}");

                    // Move mouse to the adjusted cell position
                    System.Windows.Forms.Cursor.Position = new System.Drawing.Point(xPos, yPos);

                    //if (isFirstMouseMovement)
                    //{
                    //    POINT cursorPos2;
                    //    if (GetCursorPos(out cursorPos2))
                    //    {
                    //        Debug.WriteLine($"Simulating right-click at position X: {cursorPos2.X}, Y: {cursorPos2.Y}");
                    //        mouse_event(MOUSEEVENTF_RIGHTDOWN, (uint)cursorPos2.X, (uint)cursorPos2.Y, 0, IntPtr.Zero);
                    //        System.Threading.Thread.Sleep(50);
                    //        mouse_event(MOUSEEVENTF_RIGHTUP, (uint)cursorPos2.X, (uint)cursorPos2.Y, 0, IntPtr.Zero);
                    //        System.Threading.Thread.Sleep(100);
                    //    }
                    //    else
                    //    {
                    //        Debug.WriteLine("Failed to get cursor position for right-click");
                    //    }

                    //    // Set flag to false after the first right-click
                    //    isFirstMouseMovement = false;
                    //}

                    // Pause at each cell
                    await Task.Delay(pauseDuration, cancellationToken);

                    // Clear the clipboard before copying
                    try
                    {
                        System.Windows.Clipboard.Clear();
                        // Small delay to ensure clipboard is cleared
                        await Task.Delay(50, cancellationToken);
                    }
                    catch (Exception clipEx)
                    {
                        Debug.WriteLine($"Error clearing clipboard: {clipEx.Message}");
                    }

                    keybd_event(VK_MENU, 0, KEYEVENTF_KEYDOWN, 0); // Press Alt
                    System.Threading.Thread.Sleep(30);
                    keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, 0); // Press Ctrl
                    System.Threading.Thread.Sleep(30);
                    keybd_event(VK_C, 0, KEYEVENTF_KEYDOWN, 0); // Press C
                    System.Threading.Thread.Sleep(30);
                    keybd_event(VK_C, 0, KEYEVENTF_KEYUP, 0); // Release C
                    System.Threading.Thread.Sleep(30);
                    keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, 0); // Release Ctrl
                    System.Threading.Thread.Sleep(30);
                    keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, 0); // Release Alt

                    // Wait for clipboard to update
                    await Task.Delay(100, cancellationToken);

                    // Check if clipboard contains text
                    if (System.Windows.Clipboard.ContainsText())
                    {
                        string clipboardData = System.Windows.Clipboard.GetText();

                        if (!string.IsNullOrWhiteSpace(clipboardData))
                        {
                            // Parse item data
                            ItemData item = ParseItemData(clipboardData);

                            if (item != null)
                            {
                                Debug.WriteLine($"Found item: {item.name} ({item.item_class})");

                                // Add to collection
                                collectedItems.Add(item);
                                foundItems++;

                                // Mark cells as taken based on item size
                                MarkCellsAsTaken(gridTaken, row, col, GetItemSize(item.item_class));
                            }
                        }
                    }

                    // Update progress counter
                    processedCells++;

                    // Every 12 cells, update the progress message
                    if (processedCells % 12 == 0)
                    {
                        //ShowMessage($"Scanning... {processedCells}/{StashGridCoordinates.Count} cells, {foundItems} items found", MessageType.Loading);
                    }
                }

                // All cells processed, but check for cancellation before saving
                if (cancellationToken.IsCancellationRequested)
                {
                    Debug.WriteLine("Scan was completed but cancelled before processing results");
                    return;
                }

                // Only proceed if items were found and not cancelled
                Debug.WriteLine($"Stash scan complete. Found {foundItems} items across {processedCells} cells");

                if (foundItems > 0)
                {
                    // Save all collected items to JSON
                    SaveItemDataToJson();

                    ShowMessage("Analyzing item data...", MessageType.Loading);

                    // Send data to backend for analysis
                    FetchItemAnalysisData();
                }
                else
                {
                    ShowMessage("No items found in stash tab", MessageType.Info, 2000);
                }
            }
            catch (System.Threading.Tasks.TaskCanceledException)
            {
                Debug.WriteLine("Stash scan cancelled (TaskCanceledException)");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in CollectStashItemData: {ex.Message}\n{ex.StackTrace}");
                ShowMessage($"Error scanning stash", MessageType.Error);
            }
            finally
            {
                // Always reset the scan status when complete or cancelled
                isStashScanInProgress = false;
                isStashScanAvtive = false;
                isOperationInProgress = false;
            }
        }

        // Helper method to mark cells as taken based on item size
        private void MarkCellsAsTaken(bool[,] gridTaken, int startRow, int startCol, (int width, int height) itemSize)
        {
            int width = itemSize.width;
            int height = itemSize.height;
            int gridSize = gridTaken.GetLength(0); // Get actual grid size from array dimension

            for (int r = 0; r < height && startRow + r < gridSize; r++)
            {
                for (int c = 0; c < width && startCol + c < gridSize; c++)
                {
                    gridTaken[startRow + r, startCol + c] = true;
                }
            }
        }

        private async void FetchItemAnalysisData()
        {
            try
            {
                Debug.WriteLine("FetchItemAnalysisData started");

                // Use the API URL from settings
                string apiUrl = AppSettings.ApiUrl;
                Debug.WriteLine($"Using API URL: {apiUrl}");

                // Path to the item data JSON file
                string jsonFilePath = Path.Combine(resourcesFolder, "item_data.json");
                if (!File.Exists(jsonFilePath))
                {
                    Debug.WriteLine("JSON file not found");
                    HideMessage(); // Hide the loading message first
                    ShowMessage("Item data file: item_data.json not found in resources folder.", MessageType.Error);
                    return;
                }

                // Read the JSON content directly
                Debug.WriteLine($"Reading JSON file: {jsonFilePath}");
                string jsonContent = File.ReadAllText(jsonFilePath);

                // Create StringContent with JSON and send with Bearer token
                using (var content = new StringContent(jsonContent, System.Text.Encoding.UTF8, "application/json"))
                using (var request = new HttpRequestMessage(HttpMethod.Post, apiUrl))
                {
                    request.Content = content;

                    // Attach Authorization: Bearer <token>
                    var token = AppSettings.ApiToken;
                    if (!string.IsNullOrWhiteSpace(token))
                    {
                        request.Headers.Authorization =
                            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                    }

                    // Send the JSON request
                    Debug.WriteLine("Sending POST request with JSON content");
                    var response = await httpClient.SendAsync(request);

                    // Read and process the response
                    var jsonResponse = await response.Content.ReadAsStringAsync();
                    Debug.WriteLine($"Received response, status: {response.StatusCode}");

                    // Always store for later use
                    lastJsonResponse = jsonResponse;
                    pendingJsonResponse = jsonResponse;

                    // Try to parse the response first to check for a top-level "message"
                    string topLevelMessage = null;
                    try
                    {
                        using (var jsonDoc = System.Text.Json.JsonDocument.Parse(jsonResponse))
                        {
                            var root = jsonDoc.RootElement;
                            if (root.TryGetProperty("message", out var messageProp) &&
                                messageProp.ValueKind == System.Text.Json.JsonValueKind.String)
                            {
                                topLevelMessage = messageProp.GetString();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"JSON parse (message probe) failed: {ex.Message}");
                    }

                    // If backend sent a non-null/non-empty message, show it and stop.
                    if (!string.IsNullOrEmpty(topLevelMessage))
                    {
                        HideMessage();
                        isOperationInProgress = false;
                        ShowMessage(topLevelMessage, MessageType.Error);
                        return;
                    }

                    // If successful, process the response as item analysis
                    if (response.IsSuccessStatusCode)
                    {
                        Debug.WriteLine("Request successful");

                        // Hide the loading message
                        HideMessage();
                        isOperationInProgress = false;

                        try
                        {
                            using (var jsonDoc = System.Text.Json.JsonDocument.Parse(jsonResponse))
                            {
                                var jsonObj = jsonDoc.RootElement;

                                // Check if we have item analysis data
                                if (jsonObj.TryGetProperty("itemAnalysisList", out var itemsProperty) &&
                                    itemsProperty.ValueKind == System.Text.Json.JsonValueKind.Array &&
                                    itemsProperty.GetArrayLength() > 0)
                                {
                                    analysisDataManager.SaveAnalysisData(jsonResponse);

                                    // Try to send to WebView if it's ready
                                    bool sent = TrySendJsonToWebView(jsonResponse);
                                    Debug.WriteLine($"Delayed attempt to send response: {(sent ? "Success" : "Failed - Will retry later")}");
                                }
                                else
                                {
                                    // No items and no top-level message (already handled), show generic info
                                    Debug.WriteLine("No item data found, showing message: No item data available.");
                                    ShowMessage("No item data available.", MessageType.Info);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Error parsing JSON response: {ex.Message}");

                            // Show generic success but with fallback to analysis window
                            ShowMessage("Analysis completed with warnings. Opening results.", MessageType.Success, 2000);

                            // Show the analysis window anyway
                            ShowAnalysisWindow();
                            TrySendJsonToWebView(jsonResponse);
                        }
                    }
                    else
                    {
                        Debug.WriteLine($"Request failed: {response.StatusCode}");

                        // Hide loading message
                        HideMessage();
                        isOperationInProgress = false;

                        // If we didn't get a top-level message (already shown), show status-based error
                        ShowMessage($"Request failed, try again.", MessageType.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                HideMessage();
                isOperationInProgress = false;
                ShowMessage($"Request failed, try again.", MessageType.Error);
                Debug.WriteLine($"Error in FetchItemAnalysisData: {ex.Message}\n{ex.StackTrace}");
            }
            finally
            {
                isOperationInProgress = false;
            }
        }

        private void CollectClipboardItemData(bool isBatchProcessing = false)
        {
            Debug.WriteLine("CollectClipboardItemData started");
            // Create resources folder if it doesn't exist
            Directory.CreateDirectory(resourcesFolder);

            try
            {
                Debug.WriteLine("Sending Ctrl+C command to active window");

                // Focus the PoE window before sending keyboard commands
                FocusPoEWindow();

                // Clear the clipboard before copying
                try
                {
                    System.Windows.Clipboard.Clear();
                }
                catch (Exception clipEx)
                {
                    Debug.WriteLine($"Error clearing clipboard: {clipEx.Message}");
                }

                // Simulate Alt+Ctrl+C to copy data from game
                keybd_event(VK_MENU, 0, KEYEVENTF_KEYDOWN, 0); // Press Alt
                System.Threading.Thread.Sleep(30);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYDOWN, 0); // Press Ctrl
                System.Threading.Thread.Sleep(30);
                keybd_event(VK_C, 0, KEYEVENTF_KEYDOWN, 0); // Press C (0x43 is VK_C)
                System.Threading.Thread.Sleep(30);
                keybd_event(VK_C, 0, KEYEVENTF_KEYUP, 0); // Release C
                System.Threading.Thread.Sleep(30);
                keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, 0); // Release Ctrl
                System.Threading.Thread.Sleep(30);
                keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, 0); // Release Alt

                // Wait a moment for the clipboard to be updated
                Debug.WriteLine("Setting up timer to read clipboard");
                DispatcherTimer timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(300); // Increased delay
                timer.Tick += (s, e) =>
                {
                    Debug.WriteLine("Timer tick - attempting to read clipboard");
                    timer.Stop();

                    try
                    {
                        // Check if clipboard contains text in a safe way
                        bool hasText = false;
                        try
                        {
                            hasText = System.Windows.Clipboard.ContainsText();
                            Debug.WriteLine($"Clipboard contains text: {hasText}");
                        }
                        catch (Exception clipEx)
                        {
                            Debug.WriteLine($"Error checking clipboard: {clipEx.Message}");
                            if (!isBatchProcessing)
                            {
                                ShowMessage($"Error checking clipboard", MessageType.Error);
                            }
                            return;
                        }

                        if (hasText)
                        {
                            string clipboardData = null;
                            try
                            {
                                clipboardData = System.Windows.Clipboard.GetText();
                                Debug.WriteLine($"Got clipboard text, length: {clipboardData?.Length ?? 0}");
                            }
                            catch (Exception clipEx)
                            {
                                Debug.WriteLine($"Error getting clipboard text: {clipEx.Message}");
                                if (!isBatchProcessing)
                                {
                                    ShowMessage($"Error getting clipboard text", MessageType.Error);
                                }
                                return;
                            }

                            if (!string.IsNullOrWhiteSpace(clipboardData))
                            {
                                Debug.WriteLine("Clipboard data is valid, processing item data");
                                // Process the item data and save to JSON
                                ProcessItemData(clipboardData, isBatchProcessing);
                            }
                            else
                            {
                                Debug.WriteLine("Clipboard text was empty or whitespace");
                                ShowMessage($"No item data found", MessageType.Info, 2000);
                            }
                        }
                        else
                        {
                            Debug.WriteLine("Clipboard does not contain text");
                            ShowMessage($"No item data found", MessageType.Info, 2000);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Error in timer callback: {ex.Message}\n{ex.StackTrace}");
                        if (!isBatchProcessing)
                        {
                            ShowMessage($"Error reading clipboard", MessageType.Error);
                        }
                    }
                };
                timer.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in CollectClipboardItemData: {ex.Message}\n{ex.StackTrace}");
                if (!isBatchProcessing)
                {
                    ShowMessage($"Error collecting item data.", MessageType.Error);
                }
            }
            finally
            {
                isOperationInProgress = false;
            }
        }

        private void ProcessItemData(string clipboardData, bool isBatchProcessing = false)
        {
            Debug.WriteLine("ProcessItemData started");

            // Check if data is empty
            if (string.IsNullOrWhiteSpace(clipboardData))
            {
                Debug.WriteLine("Clipboard data is null or empty");
                if (!isBatchProcessing)
                {
                    ShowMessage("No item data found in clipboard. Make sure an item is selected in the game.",
                        MessageType.Error);
                }
                return;
            }

            Debug.WriteLine($"Clipboard data: \n{clipboardData.Substring(0, Math.Min(100, clipboardData.Length))}...");

            try
            {
                // Parse the clipboard data into item structure
                Debug.WriteLine("Parsing item data");
                ItemData item = ParseItemData(clipboardData);

                if (item == null)
                {
                    Debug.WriteLine("ParseItemData returned null");
                    if (!isBatchProcessing)
                    {
                        ShowMessage("Failed to parse item data. Please try again.",
                            MessageType.Error);
                    }
                    return;
                }

                Debug.WriteLine($"Parsed item: {item.name} ({item.base_type})");

                // Only clear previous items if not batch processing
                if (!isBatchProcessing)
                {
                    collectedItems.Clear();
                    Debug.WriteLine("Cleared previous items from collection");
                }

                // Add the current item
                collectedItems.Add(item);
                Debug.WriteLine($"Added item to collection, total items: {collectedItems.Count}");

                // Take screenshot for applicable item types
                if (item.item_class != null &&
                    item.item_class != "Rings" &&
                    item.item_class != "Amulets" &&
                    item.item_class != "Jewels" &&
                    item.rarity == "Rare" &&
                    !isBatchProcessing) // Skip screenshots during batch processing
                {
                    Debug.WriteLine($"Taking screenshot for {item.item_class}");
                    //string screenshotPath = CaptureAndSaveItemWindow(item.name, item.base_type);
                    //if (screenshotPath != null)
                    //{
                    //    Debug.WriteLine($"Screenshot saved: {screenshotPath}");
                    //}
                    //else
                    //{
                    //    Debug.WriteLine("Failed to save screenshot");
                    //}
                }
                else
                {
                    Debug.WriteLine($"Skipping screenshot for item type: {item.item_class}");
                }

                // Save to JSON file
                Debug.WriteLine("Saving item data to JSON");
                SaveItemDataToJson();

                // Send data to backend for analysis only if not batch processing
                if (!isBatchProcessing)
                {
                    Debug.WriteLine("Sending single item data to backend for analysis");
                    FetchItemAnalysisData();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in ProcessItemData: {ex.Message}\n{ex.StackTrace}");
                if (!isBatchProcessing)
                {
                    ShowMessage($"Error processing item data",
                        MessageType.Error);
                }
            }
        }

        private string GetForegroundApp()
        {
            IntPtr hwnd = GetForegroundWindow();
            GetWindowThreadProcessId(hwnd, out uint pid);
            try
            {
                var proc = Process.GetProcessById((int)pid);
                return proc.ProcessName;
            }
            catch
            {
                return "Unknown";
            }
        }

        private void FocusPoEWindow()
        {
            try
            {
                // Find the Path of Exile window
                IntPtr poeWindow = FindWindow(null, "Path of Exile");

                if (poeWindow == IntPtr.Zero)
                {
                    // Try alternative window title
                    poeWindow = FindWindow(null, "Path of Exile 2");
                }

                if (poeWindow != IntPtr.Zero)
                {
                    // Restore window if minimized
                    ShowWindow(poeWindow, SW_RESTORE);
                    // Set it as foreground window
                    SetForegroundWindow(poeWindow);
                    // Small delay to ensure focus
                    System.Threading.Thread.Sleep(100);
                    Debug.WriteLine("Successfully focused Path of Exile window");
                }
                else
                {
                    Debug.WriteLine("Path of Exile window not found");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error focusing PoE window: {ex.Message}");
            }
        }

        private void CenterLoadingWindow()
        {
            // Center the scaled loading window on screen
            double screenWidth = SystemParameters.PrimaryScreenWidth;
            double screenHeight = SystemParameters.PrimaryScreenHeight;

            double scale = GetScaleFromResolution(AppSettings.Resolution);
            double scaledLoadingWidth = loadingWidth * scale;
            double scaledLoadingHeight = loadingHeight * scale;

            this.Left = (screenWidth - scaledLoadingWidth) / 2;
            this.Top = (screenHeight - scaledLoadingHeight) / 2;

            // Store the intended position for the full-size window
            fullLeft = (screenWidth * 0.55) - (fullWidth / 2);
            fullTop = (screenHeight * 0.65) - (fullHeight / 2);
        }

        private void SetupWebViewMessageHandler()
        {
            // Handle messages from JavaScript
            WebViewControl.WebMessageReceived += (sender, args) =>
            {
                try
                {
                    string messageFromJS = args.WebMessageAsJson;

                    // Try to parse as JSON first to check for console messages
                    try
                    {
                        using (var jsonDoc = System.Text.Json.JsonDocument.Parse(messageFromJS))
                        {
                            var jsonObj = jsonDoc.RootElement;
                            if (jsonObj.TryGetProperty("type", out var typeProperty) &&
                                typeProperty.ValueKind == System.Text.Json.JsonValueKind.String &&
                                typeProperty.GetString() == "console")
                            {
                                // This is a console message
                                string method = "info";
                                string message = "";

                                if (jsonObj.TryGetProperty("method", out var methodProperty) &&
                                    methodProperty.ValueKind == System.Text.Json.JsonValueKind.String)
                                {
                                    method = methodProperty.GetString();
                                }

                                if (jsonObj.TryGetProperty("message", out var messageProperty) &&
                                    messageProperty.ValueKind == System.Text.Json.JsonValueKind.String)
                                {
                                    message = messageProperty.GetString();
                                }

                                Debug.WriteLine($"WebView Console ({method}): {message}");
                                return;
                            }
                        }
                    }
                    catch
                    {
                        // Not a JSON object or not a console message, continue with normal processing
                    }

                    // Handle regular string messages
                    if (messageFromJS.StartsWith("\"") && messageFromJS.EndsWith("\""))
                    {
                        messageFromJS = messageFromJS.Substring(1, messageFromJS.Length - 2);
                    }

                    Debug.WriteLine($"Message from JavaScript: {messageFromJS}");

                    if (messageFromJS == "FetchApiData")
                    {
                        FetchItemAnalysisData();
                    }
                    else if (messageFromJS == "GetLastResponse")
                    {
                        // Check if we have a last response to resend
                        if (!string.IsNullOrEmpty(pendingJsonResponse))
                        {
                            Debug.WriteLine("Re-sending last JSON response to WebView");
                            WebViewControl.CoreWebView2.PostWebMessageAsString(pendingJsonResponse);
                        }
                        else
                        {
                            Debug.WriteLine("No pending JSON response to resend");
                            WebViewControl.CoreWebView2.PostWebMessageAsString("{\"error\":\"No data available to resend\"}");
                        }
                    }
                    else if (messageFromJS == "GetAvailableFiles")
                    {
                        SendAvailableFilesToWebView();
                    }
                    else if (messageFromJS.StartsWith("LoadFile:"))
                    {
                        string filename = messageFromJS.Substring("LoadFile:".Length);
                        LoadFileDataAndSendToWebView(filename);
                    }
                    else if (messageFromJS == "OpenSettings")
                    {
                        // Create settings window if it doesn't exist or is closed
                        if (settingsWindow == null || !settingsWindow.IsLoaded)
                        {
                            settingsWindow = new SettingsWindow();

                            // Register for settings saved event - using different parameter name
                            settingsWindow.SettingsSaved += (s, eventArgs) =>
                            {
                                System.Diagnostics.Debug.WriteLine("SettingsSaved event received in MainWindow");

                                // Use Dispatcher to delay this a bit to make sure settings are fully applied
                                Dispatcher.BeginInvoke(new Action(() => {
                                    
                                    // Completely re-register all hotkeys with the new settings
                                    RefreshHotkeys();

                                }), DispatcherPriority.Background);
                            };

                            settingsWindow.Show();
                        }
                        else
                        {
                            // If it exists but is minimized, restore it
                            if (settingsWindow.WindowState == WindowState.Minimized)
                            {
                                settingsWindow.WindowState = WindowState.Normal;
                            }

                            // Bring to front
                            settingsWindow.Activate();
                        }
                    }
                    else if (messageFromJS.StartsWith("loadAffixData"))
                    {
                        string itemClass = messageFromJS.Substring("loadAffixData ".Length);
                        Debug.WriteLine("*** Getting AffixData for: " + itemClass);
                        LoadAffixDataForItem(itemClass);
                    }
                    else if (messageFromJS == "UpdateNow")
                    {
                        DownloadAndInstallUpdate();
                    }
                    else
                    {
                        // Send a response back to JavaScript
                        WebViewControl.CoreWebView2.PostWebMessageAsString("Hello from C#!");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Error processing message from JavaScript: {ex.Message}");
                }
            };

            // After setting up the message handler, send available files
            Debug.WriteLine("WebView message handler set up, sending available files");
            SendAvailableFilesToWebView();
        }

        private bool TrySendJsonToWebView(string json)
        {
            try
            {
                if (WebViewControl?.CoreWebView2 != null)
                {
                    Debug.WriteLine("WebView is initialized, posting message");
                    WebViewControl.CoreWebView2.PostWebMessageAsString(json);
                    return true;
                }
                else
                {
                    Debug.WriteLine("WebView is not yet initialized for sending message");
                    return false;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error sending JSON to WebView: {ex.Message}");
                return false;
            }
        }

        private void MakeWindowAlwaysOnTopWithoutFocus()
        {
            // Get window handle
            var windowHelper = new WindowInteropHelper(this);
            var hwnd = windowHelper.Handle;

            // Make window a tool window so it doesn't show in alt+tab
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            exStyle |= WS_EX_TOOLWINDOW;
            exStyle |= WS_EX_NOACTIVATE;  // Don't activate when clicked
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

            // Set window as topmost
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);

            // Also set WPF's TopMost property
            this.Topmost = true;

            // Tell WPF not to activate the window when shown
            this.ShowActivated = false;
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            this.DragMove();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }

        private void SetupSystemTray()
        {
            // Create tray menu
            trayMenu = new Forms.ContextMenuStrip();
            trayMenu.Items.Add("Appraisal", null, OnAnalyzerClick);
            trayMenu.Items.Add("Settings", null, OnSettingsClick);
            trayMenu.Items.Add("-"); // Separator
            trayMenu.Items.Add("Exit", null, OnExitClick);

            // Create tray icon
            trayIcon = new Forms.NotifyIcon()
            {
                Text = "Affix Appraiser",
                ContextMenuStrip = trayMenu,
                Visible = true
            };

            // Load icon from Resources folder inside project
            try
            {
                var uri = new Uri("pack://application:,,,/Resources/AppIcon.ico");
                var res = System.Windows.Application.GetResourceStream(uri); // WPF Application
                using (var stream = res.Stream)
                {
                    trayIcon.Icon = new System.Drawing.Icon(stream);
                }
            }
            catch
            {
                trayIcon.Icon = System.Drawing.SystemIcons.Application;
            }

            trayIcon.DoubleClick += (s, e) => OnSettingsClick(s, e);
        }

        private void NotifySettingsWindowOfPositionChange()
        {
            // Check if settings window is open
            if (settingsWindow != null && settingsWindow.IsLoaded)
            {
                Debug.WriteLine("Settings window is open, notifying about position change");
                // Tell settings window to refresh settings
                settingsWindow.RefreshSettings();
            }
        }

        private void OnAnalyzerClick(object sender, EventArgs e)
        {
            // Show the main window
            ShowAnalysisWindow();
        }

        private void OnSettingsClick(object sender, EventArgs e)
        {
            // Create settings window if it doesn't exist or is closed
            if (settingsWindow == null || !settingsWindow.IsLoaded)
            {
                settingsWindow = new SettingsWindow();

                // Register for settings saved event
                settingsWindow.SettingsSaved += (s, args) =>
                {
                    System.Diagnostics.Debug.WriteLine("SettingsSaved event received in MainWindow");

                    // Use Dispatcher to delay this a bit to make sure settings are fully applied
                    Dispatcher.BeginInvoke(new Action(() => {
                        // Completely re-register all hotkeys with the new settings

                        RefreshHotkeys();

                    }), DispatcherPriority.Background);
                };

                settingsWindow.Show();
            }
            else
            {
                // If it exists but is minimized, restore it
                if (settingsWindow.WindowState == WindowState.Minimized)
                {
                    settingsWindow.WindowState = WindowState.Normal;
                }

                // Bring to front
                settingsWindow.Activate();
            }
        }

        private void OnExitClick(object sender, EventArgs e)
        {
            // Set shutdown mode and exit
            System.Windows.Application.Current.Shutdown();
        }

        // Helper method to determine item size based on item class
        private (int width, int height) GetItemSize(string itemClass)
        {
            // Default to 1x1 if no match
            if (string.IsNullOrEmpty(itemClass)) return (1, 1);

            // Define size map based on item class
            switch (itemClass)
            {
                case "Two Hand Maces": return (2, 4);
                case "Two Hand Swords": return (2, 4);
                case "Two Hand Axes": return (2, 4);
                case "Staves": return (1, 4);
                case "Quarterstaves": return (2, 4);
                case "Bows": return (2, 4);
                case "Crossbows": return (2, 4);
                case "Body Armours": return (2, 3);
                case "Foci": return (2, 3);
                case "One Hand Maces": return (2, 3);
                case "One Hand Swords": return (2, 3);
                case "One Hand Axes": return (2, 3);
                case "Wands": return (1, 3);
                case "Daggers": return (1, 3);
                case "Claws": return (1, 3);
                case "Shields": return (2, 3);
                case "Bucklers": return (2, 2);
                case "Helmets": return (2, 2);
                case "Gloves": return (2, 2);
                case "Boots": return (2, 2);
                case "Belts": return (2, 1);
                case "Quivers": return (2, 3);
                case "Flasks": return (1, 2);
                case "Rings": return (1, 1);
                case "Amulets": return (1, 1);
                case "Jewels": return (1, 1);
                case "Spears": return (1, 4);
                case "Sceptres": return (2, 3);
                default: return (1, 1);
            }
        }

        private ItemData ParseItemData(string clipboardData)
        {
            Debug.WriteLine("ParseItemData started");

            try
            {
                ItemData item = new ItemData();
                string[] lines = clipboardData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

                Debug.WriteLine($"Split clipboard data into {lines.Length} lines");

                bool processingExplicitMods = false;
                int lineIndex = 0;
                bool nameProcessed = false;

                while (lineIndex < lines.Length)
                {
                    string line = lines[lineIndex++].Trim();
                    Debug.WriteLine($"Processing line {lineIndex - 1}: {line}");

                    // Skip separator lines
                    if (line == "--------")
                    {
                        if (item.name != null && !nameProcessed)
                        {
                            // For magic items, we need to handle differently 
                            // as they don't have separate base_type line
                            if (item.rarity == "Magic" && item.base_type == null)
                            {
                                // Magic items have the format "PrefixName BaseName of SuffixName"
                                nameProcessed = true;
                            }
                        }

                        if (item.name != null && !processingExplicitMods)
                        {
                            // Once we've passed item name and we hit a separator, we're getting to explicit mods section
                            processingExplicitMods = true;
                        }
                        continue;
                    }

                    // Item Class
                    if (line.StartsWith("Item Class:"))
                    {
                        item.item_class = line.Replace("Item Class:", "").Trim();
                        Debug.WriteLine($"Found item class: {item.item_class}");
                        continue;
                    }

                    // Rarity
                    if (line.StartsWith("Rarity:"))
                    {
                        item.rarity = line.Replace("Rarity:", "").Trim();
                        Debug.WriteLine($"Found rarity: {item.rarity}");
                        continue;
                    }

                    // Name and Base Type handling
                    if (item.rarity != null && item.name == null)
                    {
                        item.name = line;
                        Debug.WriteLine($"Found name: {item.name}");

                        // For rare items, next line is the base type
                        if (item.rarity == "Rare" && lineIndex < lines.Length && !lines[lineIndex].StartsWith("--------"))
                        {
                            item.base_type = lines[lineIndex++].Trim();
                            nameProcessed = true;
                            Debug.WriteLine($"Found base type: {item.base_type}");
                        }
                        // For magic items, we don't have a separate base_type line
                        else if (item.rarity == "Magic" || item.rarity == "Normal")
                        {
                            item.base_type = "";
                            nameProcessed = true;
                        }
                        continue;
                    }

                    // Armour
                    if (line.StartsWith("Armour:"))
                    {
                        var match = Regex.Match(line, @"Armour: (\d+)");
                        if (match.Success)
                        {
                            item.properties.armour = int.Parse(match.Groups[1].Value);
                            item.properties.armour_augmented = line.Contains("augmented");
                            Debug.WriteLine($"Found armour: {item.properties.armour}, augmented: {item.properties.armour_augmented}");
                        }
                        continue;
                    }

                    // Evasion
                    if (line.StartsWith("Evasion Rating:"))
                    {
                        var match = Regex.Match(line, @"Evasion Rating: (\d+)");
                        if (match.Success)
                        {
                            item.properties.evasion_rating = int.Parse(match.Groups[1].Value);
                            item.properties.evasion_augmented = line.Contains("augmented");
                            Debug.WriteLine($"Found evasion: {item.properties.evasion_rating}, augmented: {item.properties.evasion_augmented}");
                        }
                        continue;
                    }

                    // Energy Shield
                    if (line.StartsWith("Energy Shield:"))
                    {
                        var match = Regex.Match(line, @"Energy Shield: (\d+)");
                        if (match.Success)
                        {
                            item.properties.energy_shield = int.Parse(match.Groups[1].Value);
                            item.properties.energy_shield_augmented = line.Contains("augmented");
                            Debug.WriteLine($"Found energy shield: {item.properties.energy_shield}, augmented: {item.properties.energy_shield_augmented}");
                        }
                        continue;
                    }

                    // Requirements
                    if (line.StartsWith("Requires:"))
                    {
                        var levelMatch = Regex.Match(line, @"Level (\d+)");
                        if (levelMatch.Success)
                        {
                            item.requirements.level = int.Parse(levelMatch.Groups[1].Value);
                            Debug.WriteLine($"Found level requirement: {item.requirements.level}");
                        }

                        var strMatch = Regex.Match(line, @"(\d+) Str");
                        if (strMatch.Success)
                        {
                            item.requirements.strength = int.Parse(strMatch.Groups[1].Value);
                            Debug.WriteLine($"Found strength requirement: {item.requirements.strength}");
                        }

                        var dexMatch = Regex.Match(line, @"(\d+) Dex");
                        if (dexMatch.Success)
                        {
                            item.requirements.dexterity = int.Parse(dexMatch.Groups[1].Value);
                            Debug.WriteLine($"Found dexterity requirement: {item.requirements.dexterity}");
                        }

                        var intMatch = Regex.Match(line, @"(\d+) Int");
                        if (intMatch.Success)
                        {
                            item.requirements.intelligence = int.Parse(intMatch.Groups[1].Value);
                            Debug.WriteLine($"Found intelligence requirement: {item.requirements.intelligence}");
                        }
                        continue;
                    }

                    // Sockets
                    if (line.StartsWith("Sockets:"))
                    {
                        item.sockets = line.Replace("Sockets:", "").Trim();
                        Debug.WriteLine($"Found sockets: {item.sockets}");
                        continue;
                    }

                    // Item Level
                    if (line.StartsWith("Item Level:"))
                    {
                        var match = Regex.Match(line, @"Item Level: (\d+)");
                        if (match.Success)
                        {
                            item.item_level = int.Parse(match.Groups[1].Value);
                            Debug.WriteLine($"Found item level: {item.item_level}");
                        }
                        continue;
                    }

                    // Implicit Modifiers (with rune type)
                    if (line.EndsWith("(rune)"))
                    {
                        var runeModifier = new RuneModifier { modifier = line };
                        item.implicit_modifiers.Add(runeModifier);
                        Debug.WriteLine($"Found rune implicit: {line}");
                        continue;
                    }

                    // Implicit Modifiers (regular)
                    if (line.EndsWith("(implicit)"))
                    {
                        string modText = line.Replace("(implicit)", "").Trim();
                        item.implicit_modifiers.Add(modText);
                        Debug.WriteLine($"Found implicit: {modText}");
                        continue;
                    }

                    // Explicit Modifiers - collect all remaining lines that aren't special headers
                    // For magic items, this is critical as they contain the affixes
                    if (processingExplicitMods)
                    {
                        if (!line.StartsWith("Item Class:") && !line.StartsWith("Rarity:") &&
                            !line.StartsWith("Quality:") && !line.StartsWith("Requires:") &&
                            !line.StartsWith("Sockets:") && !line.StartsWith("Item Level:") &&
                            !line.StartsWith("Armour:") && !line.StartsWith("Evasion Rating:") &&
                            !line.StartsWith("Energy Shield:"))
                        {
                            item.explicit_modifiers.Add(line);
                            Debug.WriteLine($"Found explicit mod: {line}");
                        }
                    }
                }

                Debug.WriteLine("ParseItemData completed successfully");
                return item;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error in ParseItemData: {ex.Message}\n{ex.StackTrace}");
                ShowMessage($"Error parsing item data: {ex.Message}", MessageType.Error);
                return null;
            }
        }

        private void SaveItemDataToJson()
        {
            try
            {
                // Make sure the Resources folder exists
                Debug.WriteLine($"Resources folder path: {resourcesFolder}");
                if (!Directory.Exists(resourcesFolder))
                {
                    Debug.WriteLine("Resources folder doesn't exist, creating it");
                    Directory.CreateDirectory(resourcesFolder);
                }

                string jsonPath = Path.Combine(resourcesFolder, "item_data.json");
                Debug.WriteLine($"Saving JSON to: {jsonPath}");

                // Create options for prettier JSON output with no escaping of special characters
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string jsonString = JsonSerializer.Serialize(collectedItems, options);
                Debug.WriteLine($"Serialized JSON (first 100 chars): {jsonString.Substring(0, Math.Min(100, jsonString.Length))}...");
                Debug.WriteLine($"Serialized {collectedItems.Count} items to JSON");

                // Write the file with explicit encoding and FileMode.Create to ensure it always overwrites
                using (FileStream fs = new FileStream(jsonPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (StreamWriter writer = new StreamWriter(fs, System.Text.Encoding.UTF8))
                {
                    writer.Write(jsonString);
                    writer.Flush();
                }

                // Verify the file was created
                if (File.Exists(jsonPath))
                {
                    Debug.WriteLine($"JSON file successfully saved at {jsonPath}");
                }
                else
                {
                    Debug.WriteLine("JSON file was not created for some reason");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error saving JSON: {ex.Message}\n{ex.StackTrace}");
                ShowMessage($"Error saving item data to JSON: {ex.Message}", MessageType.Error);
            }
        }

        private void ShowAnalysisWindow()
        {

            // IMPORTANT: Hide the loading overlay and show the WebView
            LoadingOverlay.Visibility = Visibility.Collapsed;
            WebViewControl.Visibility = Visibility.Visible;

            // Make the window visible
            this.Show();
            this.WindowState = WindowState.Normal;

            SendAvailableFilesToWebView();

            // Tell the WebView to refresh data if initialized
            if (isWebViewInitialized && WebViewControl?.CoreWebView2 != null)
            {
                // Tell the WebView to refresh but use the existing data
                WebViewControl.CoreWebView2.PostWebMessageAsString("RefreshData");
            }
            else
            {
                Debug.WriteLine("WebView not fully initialized when showing window");
            }
        }

        private void SendAvailableFilesToWebView()
        {
            try
            {
                // Print resources folder path for debugging
                Debug.WriteLine($"Looking for files in folder: {resourcesFolder}");

                // List all files in directory regardless of pattern
                var allFiles = Directory.GetFiles(resourcesFolder, "*.json");
                Debug.WriteLine($"All JSON files in directory: {string.Join(", ", allFiles.Select(Path.GetFileName))}");

                // Get available files
                var files = analysisDataManager.GetAvailableFiles();
                Debug.WriteLine($"Files matching date pattern: {string.Join(", ", files)}");

                // Get current date file (default selection)
                string currentFile = analysisDataManager.GetCurrentDateFilename();
                Debug.WriteLine($"Current date filename: {currentFile}");

                // Create response object
                var response = new
                {
                    type = "availableFiles",
                    files = files,
                    currentFile = files.Contains(currentFile) ? currentFile : (files.Count > 0 ? files[0] : null)
                };

                // Serialize to JSON
                var options = new JsonSerializerOptions
                {
                    WriteIndented = false,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string json = JsonSerializer.Serialize(response, options);

                Debug.WriteLine($"Sending available files to WebView: {json}");

                // Send to WebView
                if (WebViewControl?.CoreWebView2 != null)
                {
                    WebViewControl.CoreWebView2.PostWebMessageAsString(json);
                }
                else
                {
                    Debug.WriteLine("WebView is not ready to receive messages");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error sending available files: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void LoadFileDataAndSendToWebView(string filename)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filename))
                {
                    Debug.WriteLine("Invalid filename");
                    return;
                }

                Debug.WriteLine($"Loading file: {filename}");

                // Load data from file
                string jsonData = analysisDataManager.LoadAnalysisData(filename);

                if (string.IsNullOrWhiteSpace(jsonData))
                {
                    Debug.WriteLine("No data found in file or file doesn't exist");
                    SendErrorToWebView($"No data found in file {filename}");
                    return;
                }

                // Send the JSON data to WebView
                if (WebViewControl?.CoreWebView2 != null)
                {
                    WebViewControl.CoreWebView2.PostWebMessageAsString(jsonData);
                    Debug.WriteLine("File data sent to WebView");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error loading file data: {ex.Message}");
                SendErrorToWebView($"Error loading file: {ex.Message}");
            }
        }

        private void SendErrorToWebView(string errorMessage)
        {
            try
            {
                var error = new { error = errorMessage };
                var options = new JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                string json = JsonSerializer.Serialize(error, options);

                if (WebViewControl?.CoreWebView2 != null)
                {
                    WebViewControl.CoreWebView2.PostWebMessageAsString(json);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error sending error message: {ex.Message}");
            }
        }

        void LoadAffixDataForItem(string itemClass)
        {
            try
            {
                string dataFolder = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
                string jsonPath = System.IO.Path.Combine(dataFolder, $"{itemClass}.json");

                Debug.WriteLine("*** dataFolder: " + dataFolder);
                Debug.WriteLine("*** jsonPath: " + jsonPath);
                if (!System.IO.File.Exists(jsonPath))
                {
                    System.Diagnostics.Debug.WriteLine($"Affix data file not found: {jsonPath}");
                    return;
                }

                string jsonContent = System.IO.File.ReadAllText(jsonPath);

                var message = new
                {
                    type = "affixData",
                    itemClass = itemClass,
                    data = jsonContent
                };

                // Serialize to JSON
                var options = new JsonSerializerOptions
                {
                    WriteIndented = false,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string messageJson = JsonSerializer.Serialize(message, options);

                Debug.WriteLine($"Sending available files to WebView: {messageJson}");

                // Send to WebView
                if (WebViewControl?.CoreWebView2 != null)
                {
                    WebViewControl.CoreWebView2.PostWebMessageAsString(messageJson);
                }
                else
                {
                    Debug.WriteLine("WebView is not ready to receive messages");
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading affix data: {ex.Message}");
            }
        }

        private async void CheckForUpdates()
        {
            Debug.WriteLine("*** Checking!");

            try
            {
                var client = new HttpClient();
                string latestVersion = await client.GetStringAsync("https://affixappraiser.com/downloads/version.txt");

                var version = System.Reflection.Assembly
                              .GetExecutingAssembly()
                              .GetName()
                              .Version;
                string currentVersion = $"{version.Major}.{version.Minor}.{version.Build}";

                Debug.WriteLine("*** latestVersion: " + latestVersion);
                Debug.WriteLine("*** currentVersion: " + currentVersion);

                if (latestVersion.Trim() != currentVersion)
                {
                    ShowUpdatePrompt(latestVersion.Trim(), currentVersion.Trim());
                }
                else {
                    Debug.WriteLine("*** App is up to date");
                }
            }
            catch { Debug.WriteLine("*** Error!"); }
        }

        private void DownloadAndInstallUpdate()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://affixappraiser.com/downloads/AffixAppraiserSetup.exe",
                    UseShellExecute = true
                });

                HideMessage();
            }
            catch (Exception ex)
            {
                ShowMessage($"Could not open browser: {ex.Message}", MessageType.Error);
            }
        }

        // Add this enum inside the MainWindow class if not already present
        public enum MessageType
        {
            Loading,
            Success,
            Error,
            Info
        }

        // Add these methods to show messages via WebView
        private async void ShowMessage(string message, MessageType type = MessageType.Info, int autoCloseDelay = 0)
        {
            try
            {
                if (WebViewControl?.CoreWebView2 == null)
                {
                    Debug.WriteLine("WebView not initialized, can't show message");
                    return;
                }

                string typeString = type.ToString().ToLower();

                // Modify autoCloseDelay to ensure -1 is treated as "no auto-close"
                string delayParam = (autoCloseDelay < 0) ? "0" : autoCloseDelay.ToString();

                // Don't escape the HTML in the message
                var options = new JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };
                string serializedMessage = JsonSerializer.Serialize(message, options);

                string script = $@"
            showMessage(
                {serializedMessage}, 
                {JsonSerializer.Serialize(typeString)}, 
                {delayParam}
            );";

                await WebViewControl.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error showing message via WebView: {ex.Message}");
            }
        }

        private async void HideMessage()
        {
            Debug.WriteLine($"2");
            try
            {
                if (WebViewControl?.CoreWebView2 != null)
                {
                    await WebViewControl.CoreWebView2.ExecuteScriptAsync("hideMessage();");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error hiding message: {ex.Message}");
            }
        }

        private async void ShowUpdatePrompt(string version, string current)
        {
            try
            {
                if (WebViewControl?.CoreWebView2 == null) return;

                var message = new
                {
                    command = "showUpdatePrompt",
                    version = version,
                    current = current
                };

                var options = new JsonSerializerOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                };

                string json = JsonSerializer.Serialize(message, options);
                await WebViewControl.CoreWebView2.ExecuteScriptAsync(
                    $"window.postMessage({json}, '*');"
                );
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error showing update prompt: {ex.Message}");
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // If this is a regular window close (not application shutdown)
            if (!System.Windows.Application.Current.ShutdownMode.Equals(ShutdownMode.OnExplicitShutdown))
            {
                // Cancel the close
                e.Cancel = true;

                // Hide the window instead
                this.Hide();
                this.ShowInTaskbar = false;

                return;
            }


            // Rest of cleanup code...
        }

        // Override window state change to hide in tray when minimized
        protected override void OnStateChanged(EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                this.Hide();
            }

            base.OnStateChanged(e);
        }
    }

    public class ItemData
    {
        public string item_class { get; set; }
        public string rarity { get; set; }
        public string name { get; set; }
        public string base_type { get; set; }
        public ItemProperties properties { get; set; } = new ItemProperties();
        public ItemRequirements requirements { get; set; } = new ItemRequirements();
        public string sockets { get; set; }
        public int item_level { get; set; }
        public List<object> implicit_modifiers { get; set; } = new List<object>();
        public List<string> explicit_modifiers { get; set; } = new List<string>();
    }

    public class ItemProperties
    {
        public int armour { get; set; }
        public int evasion_rating { get; set; }
        public int energy_shield { get; set; }
        public bool armour_augmented { get; set; }
        public bool evasion_augmented { get; set; }
        public bool energy_shield_augmented { get; set; }
    }

    public class ItemRequirements
    {
        public int level { get; set; }
        public int strength { get; set; }
        public int dexterity { get; set; }
        public int intelligence { get; set; }
    }

    public class RuneModifier
    {
        public string modifier { get; set; }
        public string type { get; set; } = "rune";
    }

}