using System.Diagnostics;
using System.Text;
using Microsoft.UI.Xaml;
using OnyxStudio.Infrastructure.Settings;

namespace OnyxStudio.App;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        LegacyDataMigration.EnsureMigrated();
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new MainWindow();
        _window.Activate();
    }

    private static void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            var root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OnyxStudio",
                "logs");
            Directory.CreateDirectory(root);
            var file = Path.Combine(root, "crash.log");
            File.AppendAllText(
                file,
                $"[{DateTimeOffset.Now:O}] {e.Message}{Environment.NewLine}{e.Exception}{Environment.NewLine}",
                Encoding.UTF8);
            Debug.WriteLine(e.Exception);
        }
        catch
        {
            // Crash logging must never hide the original failure.
        }
    }
}
