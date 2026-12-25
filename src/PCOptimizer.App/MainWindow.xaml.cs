using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using PCOptimizer.Core;

namespace PCOptimizer.App;

public partial class MainWindow : Window
{
    private static readonly Page StartupPage = new("\uE7E8", "Avvio automatico",
        "Meno programmi partono con Windows, più l'accensione è veloce. Disattivarne uno non lo disinstalla.");
    private static readonly Page MythsPage = new("\uE711", "Da evitare",
        "Consigli molto diffusi online che non aiutano o fanno danni. Quest'app non li applica.");

    private const string ReleasesUrl = "https://github.com/MarcelloCroci/PCOptimizer/releases";

    // Dopo il "+" c'è l'identificativo del commit, che all'utente non serve.
    private static string Version => typeof(MainWindow).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    private readonly BackupStore _backups = new(BackupStore.DefaultDirectory);
    private readonly List<FixViewModel> _fixes;
    private bool _busy;
    /// <summary>Quando è stato creato un punto di ripristino in questa sessione.</summary>
    private DateTime? _restorePointAt;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = "Versione " + Version;
        _fixes = [.. Catalog.All.Select(f => new FixViewModel(f, _backups))];

        AdminText.Text = Elevation.IsAdmin
            ? Elevation.IsOtherUser ? "Accesso con un altro account: le impostazioni personali sono bloccate." : "Accesso amministratore attivo"
            : "Le voci con lo scudo richiedono l'accesso amministratore.";
        AdminButton.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;

        Navigation.ItemsSource = new[]
        {
            new Page("\uE74D", "Pulizia", "Libera spazio su disco. I file personali non vengono toccati, tranne quelli già nel Cestino se scegli di svuotarlo.", Category.Cleanup),
            new Page("\uEC4A", "Prestazioni", "Ogni impostazione salva il valore originale e si può ripristinare.", Category.Performance),
            StartupPage,
            new Page("\uE72E", "Privacy e sicurezza", "Meno pubblicità e più controllo. Tutto si può ripristinare.", Category.Privacy),
            new Page("\uE90F", "Riparazione", "Strumenti ufficiali di Windows, da usare quando qualcosa non funziona.", Category.Repair),
            MythsPage,
        };
        Navigation.SelectedIndex = 0;
    }

    private async void Navigate(object sender, SelectionChangedEventArgs e)
    {
        if (Navigation.SelectedItem is not Page page) return;
        PageTitle.Text = page.Title;
        PageIntro.Text = page.Intro;
        EmptyText.Visibility = Visibility.Collapsed;
        Scroller.ScrollToTop();
        PageButton.Visibility = Visibility.Collapsed;

        if (page.Category is { } category)
        {
            var fixes = _fixes.Where(f => f.Fix.Category == category).ToList();
            Items.ItemsSource = fixes;
            if (fixes.Any(f => f.Fix.Recommended))
            {
                PageButton.Content = category == Category.Cleanup ? "Pulisci i consigliati" : "Applica i consigliati";
                PageButton.Visibility = Visibility.Visible;
            }
            await Task.WhenAll(fixes.Where(f => !f.Running).Select(f => f.RefreshAsync()));
        }
        else if (page == StartupPage)
        {
            Items.ItemsSource = null;
            PageButton.Content = "Altre app nelle Impostazioni";
            PageButton.Visibility = Visibility.Visible;
            var apps = await Task.Run(StartupApps.List);
            if (Navigation.SelectedItem != (object)page) return;
            Items.ItemsSource = apps.Select(a => new StartupViewModel(a)).ToList();
            EmptyText.Text = "Nessun programma classico parte con Windows.";
            EmptyText.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            Items.ItemsSource = Catalog.Myths;
        }
    }

    private async void RunPageAction(object sender, RoutedEventArgs e)
    {
        if (Navigation.SelectedItem is not Page page) return;
        if (page.Category is not { } category)
        {
            Open("ms-settings:startupapps");
            return;
        }
        if (IsBusy()) return;

        var recommended = _fixes.Where(f => f.Fix.Category == category && f.Fix.Recommended && f.CanApply).ToList();
        var ready = recommended.Where(f => Elevation.IsAdmin || !f.Fix.RequiresAdmin).ToList();
        var skipped = recommended.Count - ready.Count;
        var needsAdmin = skipped == 0 ? "" : $"\n\n{skipped} voci con lo scudo restano escluse: richiedono l'accesso amministratore.";
        if (ready.Count == 0)
        {
            Inform("Non c'è altro da fare tra le voci consigliate." + needsAdmin);
            return;
        }
        var cautions = string.Join("\n", ready.Where(f => f.Fix.Caution is not null).Select(f => f.Fix.Caution).Distinct());
        if (await PrepareAsync("Procedo con queste voci?",
                string.Join("\n", ready.Select(f => "• " + f.Fix.Title))
                + (cautions.Length == 0 ? "" : "\n\nAttenzione: " + cautions) + needsAdmin,
                ready.Any(f => f.Fix.DeletesFiles)))
            await RunAsync(ready, f => f.Fix.ApplyAsync(_backups, Logger));
    }

    private async void Apply(object sender, RoutedEventArgs e)
    {
        var item = Of<FixViewModel>(sender);
        if (IsBusy()) return;
        if (item.Fix.RequiresAdmin && !Elevation.IsAdmin)
        {
            Elevate(sender, e);
            return;
        }
        // Con un punto di ripristino già creato, le impostazioni reversibili senza effetti collaterali non chiedono altro.
        var safe = item.Fix.Harmless || (_restorePointAt is not null && item.Fix is SettingFix && item.Fix.Caution is null);
        var details = item.Fix.Summary + (item.Fix.Caution is null ? "" : "\n\nAttenzione: " + item.Fix.Caution);
        if (safe || await PrepareAsync(item.Fix.Title, details, item.Fix.DeletesFiles))
            await RunAsync([item], f => f.Fix.ApplyAsync(_backups, Logger));
    }

    private async void Revert(object sender, RoutedEventArgs e) =>
        await RunAsync([Of<FixViewModel>(sender)], f => f.Fix.RevertAsync(_backups));

    /// <summary>Avvisa prima di modificare il PC e, se richiesto, crea un punto di ripristino.</summary>
    /// <returns>true se si può procedere.</returns>
    private async Task<bool> PrepareAsync(string heading, string details, bool deletesFiles)
    {
        var choice = SafetyDialog.Ask(this, heading, details, deletesFiles, _restorePointAt);
        if (choice != SafetyChoice.CreateRestorePoint) return choice == SafetyChoice.Continue;

        SetBusy(true);
        StatusBar.Text = "Creazione del punto di ripristino…";
        string? error = null;
        try
        {
            await RestorePoint.CreateAsync(Elevation.IsAdmin, Logger);
            _restorePointAt = DateTime.Now;
            Log(RestorePoint.Success);
        }
        catch (Exception e)
        {
            error = e.Message;
            Log("ERRORE: " + error);
        }
        finally { SetBusy(false); }
        StatusBar.Text = error ?? RestorePoint.Success;
        return error is null || Confirm(error + "\n\nContinuo lo stesso?");
    }

    private bool IsBusy()
    {
        if (_busy) Inform("C'è già un'operazione in corso. Attendi che finisca.");
        return _busy;
    }

    /// <summary>Esegue le operazioni una alla volta e riporta l'esito di ciascuna.</summary>
    private async Task RunAsync(IReadOnlyList<FixViewModel> items, Func<FixViewModel, Task<string>> action)
    {
        if (IsBusy()) return;
        SetBusy(true);
        var failures = new List<string>();
        var last = "";
        try
        {
            foreach (var item in items)
            {
                item.Running = true;
                StatusBar.Text = $"{item.Fix.Title}: in corso…";
                Log($"--- {item.Fix.Title}");
                try
                {
                    last = await action(item);
                    if (item.Fix.Id == "restore-point") _restorePointAt = DateTime.Now;
                    Log(last);
                }
                catch (Exception e)
                {
                    failures.Add($"{item.Fix.Title}: {e.Message}");
                    Log("ERRORE: " + e.Message);
                }
                item.Running = false;
                await item.RefreshAsync();
            }
        }
        finally { SetBusy(false); }

        StatusBar.Text = failures.Count > 0 ? "Non riuscito. " + string.Join(" ", failures)
            : items.Count == 1 ? last
            : $"Completate {items.Count} operazioni. I dettagli sono nel registro attività.";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        Progress.IsIndeterminate = busy;
        Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        PageButton.IsEnabled = !busy;
        AdminButton.IsEnabled = !busy;
    }

    private async void ToggleStartup(object sender, RoutedEventArgs e)
    {
        var item = Of<StartupViewModel>(sender);
        var enable = !item.Enabled;
        try
        {
            // Le voci di tutti gli utenti sono spesso driver o programmi di protezione.
            if (IsBusy() || (!enable && item.App.RequiresAdmin && !await PrepareAsync($"Disattivo {item.App.Name} all'avvio?",
                    "Vale per tutti gli utenti. Se appartiene a un driver, all'audio o all'antivirus, quella funzione potrebbe non partire. Puoi riattivarlo da qui.",
                    deletesFiles: false)))
                return;
            item.SetEnabled(enable);
            StatusBar.Text = $"{item.App.Name}: {(enable ? "attivo" : "disattivato")} dal prossimo avvio.";
            Log(StatusBar.Text);
        }
        catch (FixException error) { StatusBar.Text = error.Message; }
        // Il clic ha già cambiato la casella: la si riallinea allo stato reale.
        finally { ((CheckBox)sender).SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, item.Enabled); }
    }

    private void Elevate(object sender, RoutedEventArgs e)
    {
        if (IsBusy()) return;
        if (Confirm("L'app verrà riaperta con l'accesso amministratore. Windows ti chiederà conferma.\n\nContinuo?") && Elevation.Restart())
            Application.Current.Shutdown();
    }

    private void OpenSource(object sender, RoutedEventArgs e) =>
        Open(((FixViewModel)((Hyperlink)sender).DataContext).Fix.SourceUrl!);

    private void OpenReleases(object sender, RoutedEventArgs e) => Open(ReleasesUrl);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_busy && !Confirm("Un'operazione è ancora in corso. Interromperla può lasciarla a metà.\n\nChiudo lo stesso?"))
            e.Cancel = true;
        base.OnClosing(e);
    }

    private IProgress<string> Logger => new Progress<string>(Log);

    private void Log(string text)
    {
        LogBox.AppendText($"{DateTime.Now:HH:mm:ss}  {text}{Environment.NewLine}");
        LogBox.ScrollToEnd();
    }

    private static T Of<T>(object sender) => (T)((FrameworkElement)sender).DataContext;

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    private bool Confirm(string text) =>
        MessageBox.Show(this, text, "PC Optimizer", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void Inform(string text) =>
        MessageBox.Show(this, text, "PC Optimizer", MessageBoxButton.OK, MessageBoxImage.Information);
}
