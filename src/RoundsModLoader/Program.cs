using Avalonia;

namespace RoundsModLoader;

static class Program
{
    /// <summary>Files dropped onto the app's icon (Windows passes them as arguments): they are added at start.</summary>
    public static string[] StartupFiles { get; private set; } = Array.Empty<string>();

    /// <summary>--smoke-test: open the window, then close by itself (exit code 0). The build uses it to check
    /// that the finished app starts.</summary>
    public static bool SmokeTest { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        SmokeTest = args.Contains("--smoke-test");
        StartupFiles = args.Where(a => File.Exists(a) || Directory.Exists(a)).ToArray();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
