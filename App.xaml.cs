using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;



namespace PoECompanionClient
{
    public partial class App : System.Windows.Application
    {
        private static System.Threading.Mutex mutex = null;

        // In App.xaml.cs
        protected override async void OnStartup(StartupEventArgs e)
        {
            // Make sure settings are loaded first, before anything else happens
            System.Diagnostics.Debug.WriteLine("STARTUP: Loading application settings");
            AppSettings.LoadSettings();

            // The rest of your OnStartup code
            base.OnStartup(e);

            // Ensure only one instance is running
            const string appName = "PoECompanionClient";
            bool isNewInstance;
            mutex = new System.Threading.Mutex(true, appName, out isNewInstance);

            if (!isNewInstance)
            {
                // App is already running, just exit this instance
                System.Windows.MessageBox.Show("An instance of PoE Companion is already running.", "Already Running",
                               MessageBoxButton.OK, MessageBoxImage.Information);
                System.Windows.Application.Current.Shutdown();
                return;
            }

            // Pre-initialize WebView2 environment
            try
            {
                var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync();
                Debug.WriteLine("WebView2 environment pre-initialized successfully");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to pre-initialize WebView2 environment: {ex.Message}");
            }

            base.OnStartup(e);

            // Process command line arguments
            bool showWindow = true;
            if (e.Args.Length > 0)
            {
                if (e.Args.Contains("/background") || e.Args.Contains("-background") ||
                    e.Args.Contains("/minimized") || e.Args.Contains("-minimized"))
                {
                    showWindow = false;
                }
            }

            // Create and show the main window
            MainWindow mainWindow = new MainWindow();

            // Set shutdown mode to explicit so closing windows doesn't exit the app
            System.Windows.Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            if (showWindow && !AppSettings.MinimizeToTray)
            {
                mainWindow.Show();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Save any changed settings
            AppSettings.SaveSettings();

            // Release mutex
            if (mutex != null)
            {
                mutex.ReleaseMutex();
                mutex.Close();
            }

            base.OnExit(e);
        }
    }
}