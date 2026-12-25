using System.Windows;

namespace PCOptimizer.App;

public enum SafetyChoice { Cancel, Continue, CreateRestorePoint }

public partial class SafetyDialog : Window
{
    private SafetyChoice _choice = SafetyChoice.Cancel;

    private SafetyDialog() => InitializeComponent();

    /// <param name="restorePointAt">Ora del punto già creato in questa sessione, se c'è: in quel caso non lo si ripropone.</param>
    public static SafetyChoice Ask(Window owner, string heading, string details, bool deletesFiles, DateTime? restorePointAt)
    {
        var dialog = new SafetyDialog { Owner = owner };
        dialog.Heading.Text = heading;
        dialog.Details.Text = details;
        dialog.RestoreText.Text = (restorePointAt is { } time
                ? $"Hai già creato un punto di ripristino alle {time:HH:mm}."
                : "Un punto di ripristino ti permette di riportare Windows a com'è adesso. La creazione può durare qualche minuto.")
            + (deletesFiles ? " Non recupera però i file eliminati dalla pulizia." : "");
        if (restorePointAt is not null)
        {
            dialog.CreateButton.Visibility = Visibility.Collapsed;
            dialog.ContinueButton.Content = "Continua";
        }
        // Nessun pulsante predefinito che proceda: Invio per sbaglio non deve avviare nulla.
        dialog.ShowDialog();
        return dialog._choice;
    }

    private void Create(object sender, RoutedEventArgs e) => Finish(SafetyChoice.CreateRestorePoint);

    private void Continue(object sender, RoutedEventArgs e) => Finish(SafetyChoice.Continue);

    private void Finish(SafetyChoice choice)
    {
        _choice = choice;
        DialogResult = true;
    }
}
