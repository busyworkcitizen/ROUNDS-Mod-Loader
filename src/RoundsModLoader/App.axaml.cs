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
                    desktop.Shutdown(0);
                }, TimeSpan.FromSeconds(3));
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
