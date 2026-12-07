using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace LIBER.REVEX.Standalone;

public partial class MainWindow : Window
{
    private LocalRuntime? _runtime;
    private readonly string _dataRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LIBER", "REVEX");
    private string DesktopUrl => "http://127.0.0.1:47821/liber-apps/apps/revex/index.local.html";

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_dataRoot);
            string wwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
            if (!Directory.Exists(Path.Combine(wwwRoot, "liber-apps", "apps", "revex")))
                throw new DirectoryNotFoundException("The bundled REVEX Companion assets were not found in wwwroot.");

            _runtime = new LocalRuntime(wwwRoot, _dataRoot);
            await _runtime.StartAsync();

            string profile = Path.Combine(_dataRoot, "WebView2");
            Directory.CreateDirectory(profile);
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            await Browser.EnsureCoreWebView2Async(environment);

            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            Browser.CoreWebView2.Settings.AreDevToolsEnabled = true;
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
            Browser.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = true;
            Browser.CoreWebView2.WebMessageReceived += Browser_WebMessageReceived;
            Browser.CoreWebView2.NavigationCompleted += (_, args) =>
            {
                RuntimeStatus.Text = args.IsSuccess ? "LOCAL AI READY  /  PROJECT DATA LOCAL" : "LOCAL UI NAVIGATION ERROR";
            };

            // The Revit add-in uses the same local URL and WebView2 profile.
            File.WriteAllText(Path.Combine(_dataRoot, "desktop-url.txt"), DesktopUrl);
            Browser.Source = new Uri(DesktopUrl);
        }
        catch (Exception ex)
        {
            RuntimeStatus.Text = "STARTUP ERROR";
            System.Windows.MessageBox.Show(this,
                "REVEX could not start its local desktop runtime.\n\n" + ex.Message +
                "\n\nCheck the installed WebView2 Runtime and the bundled wwwroot folder.",
                "REVEX Desktop", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Browser_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var root = message.RootElement;
            if (!root.TryGetProperty("type", out var type) || type.GetString() != "revex:host")
                return;
            string action = root.TryGetProperty("action", out var actionValue) ? actionValue.GetString() ?? "" : "";
            string requestId = root.TryGetProperty("requestId", out var idValue) ? idValue.GetString() ?? "" : "";

            if (action == "choose-project-root")
            {
                var dialog = new OpenFolderDialog
                {
                    Title = "Choose the REVEX local project storage folder",
                    Multiselect = false,
                    InitialDirectory = _runtime?.ProjectRoot ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                };
                if (dialog.ShowDialog(this) == true && _runtime is not null)
                {
                    string selected = _runtime.SetProjectRoot(dialog.FolderName);
                    Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                    {
                        type = "revex:host:response", requestId, ok = true, action,
                        projectRoot = selected
                    }));
                }
                else
                {
                    Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                    {
                        type = "revex:host:response", requestId, ok = false, action, cancelled = true
                    }));
                }
            }
            else if (action == "open-project-root" && _runtime is not null)
            {
                Directory.CreateDirectory(_runtime.ProjectRoot);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = _runtime.ProjectRoot,
                    UseShellExecute = true
                });
                Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                {
                    type = "revex:host:response", requestId, ok = true, action,
                    projectRoot = _runtime.ProjectRoot
                }));
            }
        }
        catch (Exception ex)
        {
            try
            {
                Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
                {
                    type = "revex:host:response", ok = false, error = ex.Message
                }));
            }
            catch { }
        }
    }

    private async void MainWindow_Closed(object? sender, EventArgs e)
    {
        try
        {
            string marker = Path.Combine(_dataRoot, "desktop-url.txt");
            if (File.Exists(marker) && string.Equals(File.ReadAllText(marker).Trim(), DesktopUrl, StringComparison.OrdinalIgnoreCase))
                File.Delete(marker);
        }
        catch { }
        if (_runtime is not null)
            await _runtime.DisposeAsync();
    }
}
