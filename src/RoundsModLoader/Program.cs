using Avalonia;

namespace RoundsModLoader;

static class Program
{
    /// <summary>Files dropped onto the app's icon (Windows passes them as arguments): they are added at start.</summary>
    public static string[] StartupFiles { get; private set; } = Array.Empty<string>();

    [STAThread]
    public static void Main(string[] args)
    {
        StartupFiles = args.Where(a => File.Exists(a) || Directory.Exists(a)).ToArray();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
