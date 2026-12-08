using System.Windows;

namespace TramaRamo.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
        var path = e.Args.FirstOrDefault(x => x.EndsWith(".story", StringComparison.OrdinalIgnoreCase));
        if (path is not null) window.Dispatcher.InvokeAsync(() => window.OpenProject(path));
    }
}
