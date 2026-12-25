using System.Windows;

namespace PCOptimizer.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "PC Optimizer", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
            // Senza finestra principale il processo resterebbe attivo e invisibile.
            if (MainWindow is not { IsLoaded: true }) Shutdown(1);
        };
        base.OnStartup(e);
    }
}
