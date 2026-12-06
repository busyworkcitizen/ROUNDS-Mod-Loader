using Avalonia;

namespace RoundsModLoader;

static class Program
{
    /// <summary>Files dropped onto the app's icon (Windows passes them as arguments): they are added at start.</summary>
    public static string[] StartupFiles { get; private set; } = Array.Empty<string>();

    /// <summary>--smoke-test: open the window, check the file work (see SmokeTest), then close by itself: exit
    /// code 0 when it all worked, 1 when not. The build uses it to check the finished app.</summary>
    public static bool SmokeTest { get; private set; }

    /// <summary>--smoke-test-moved &lt;folder&gt;: open the window, write &lt;folder&gt;/ready, wait for
    /// &lt;folder&gt;/go (the build moves the app in between), then exit with 0 when the app noticed that it
    /// was moved (see ProgramFile).</summary>
    public static string? SmokeTestMovedFolder { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        ProgramFile.Remember();
        SmokeTest = args.Contains("--smoke-test");
        var moved = Array.IndexOf(args, "--smoke-test-moved");
        if (moved >= 0 && moved + 1 < args.Length) SmokeTestMovedFolder = args[moved + 1];
        StartupFiles = args.Where(a => a != SmokeTestMovedFolder && (File.Exists(a) || Directory.Exists(a))).ToArray();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
