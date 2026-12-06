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
        }
        base.OnFrameworkInitializationCompleted();
    }
}
