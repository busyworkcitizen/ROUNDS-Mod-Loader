using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace RoundsModLoader;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow(Program.StartupFiles);
            desktop.MainWindow = window;
            if (Program.SmokeTest)
            {
                window.Opened += (_, _) => DispatcherTimer.RunOnce(() =>
                {
                    Console.WriteLine("smoke test: the window opened");
                    var problem = SmokeTest.CheckModFiles();
                    Console.WriteLine(problem == null
                        ? "smoke test: a zip of mods was made, dropped and put in"
                        : "smoke test FAILED with mod files: " + problem);
                    desktop.Shutdown(problem == null ? 0 : 1);
                }, TimeSpan.FromSeconds(3));
            }
            if (Program.SmokeTestMovedFolder is { } folder)
            {
                window.Opened += (_, _) => DispatcherTimer.RunOnce(() =>
                {
                    Console.WriteLine("smoke test (moved while open): the window opened, waiting to be moved");
                    File.WriteAllText(Path.Combine(folder, "ready"), "");
                    DispatcherTimer.Run(() =>
                    {
                        if (!File.Exists(Path.Combine(folder, "go"))) return true; // keep waiting
                        var noticed = ProgramFile.Changed();
                        Console.WriteLine($"smoke test (moved while open): the app noticed: {noticed}");
                        string? problem;
                        try { problem = SmokeTest.CheckModFiles(); }
                        catch (Exception ex) { problem = ex.GetType().Name; }
                        Console.WriteLine("smoke test (moved while open): zip work " +
                            (problem == null ? "still worked" : "failed: " + problem.Split('\n')[0]));
                        // Exit right away: closing the window properly could need parts that can't load now.
                        Environment.Exit(noticed ? 0 : 1);
                        return false;
                    }, TimeSpan.FromMilliseconds(200));
                }, TimeSpan.FromSeconds(3));
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
