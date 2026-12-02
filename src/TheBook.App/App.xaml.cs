using Microsoft.UI.Xaml;
using System.Text;

namespace TheBook_App;

/// <summary>
/// Provides application-specific behavior to supplement the default Application class.
/// </summary>
public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs args) =>
        LogCrash(args);

    /// <summary>Last-resort crash log so a stowed WinUI exception leaves a trace.</summary>
    private static void LogCrash(Microsoft.UI.Xaml.UnhandledExceptionEventArgs args)
    {
        var path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TheBook",
            "crash.log");
        var text = new StringBuilder()
            .AppendLine($"--- {DateTimeOffset.Now:O} ---")
            .AppendLine($"Message: {args.Message}")
            .AppendLine($"Exception: {args.Exception}")
            .AppendLine()
            .ToString();
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(path, text);
        }
        catch
        {
            // Nothing more we can do while crashing.
        }
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        AppHost.Build();

        _window = new MainWindow();
        _window.Activate();
    }
}
