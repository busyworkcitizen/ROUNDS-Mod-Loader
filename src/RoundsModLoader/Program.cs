using Avalonia;

namespace RoundsModLoader;

static class Program
{
    /// <summary>Files dropped onto the app's icon (Windows passes them as arguments): they are added at start.</summary>
    public static string[] StartupFiles { get; private set; } = Array.Empty<string>();

    /// <summary>--smoke-test: open the window, check the file work (see SmokeTest), then close by itself: exit
    /// code 0 when it all worked, 1 when not. The build uses it to check the finished app.</summary>
    public static bool SmokeTest { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        SmokeTest = args.Contains("--smoke-test");
        StartupFiles = args.Where(a => File.Exists(a) || Directory.Exists(a)).ToArray();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
