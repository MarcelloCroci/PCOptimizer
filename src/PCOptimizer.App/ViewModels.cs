using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using PCOptimizer.Core;

namespace PCOptimizer.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        Raise(name);
    }

    protected void Raise(string? name = null) => PropertyChanged?.Invoke(this, new(name));
}

public sealed class FixViewModel(Fix fix, BackupStore backups) : Observable
{
    private FixStatus? _status;
    private bool _running;

    public Fix Fix => fix;
    public bool Running { get => _running; set { _running = value; Raise(); } }

    private bool WrongUser => fix.PerUser && Elevation.IsOtherUser;
    private bool NeedsElevation => fix.RequiresAdmin && !Elevation.IsAdmin;

    public bool CanApply => !Running && !WrongUser && (_status?.State is FixState.NotApplied or FixState.Ready);
    public bool CanRevert => !Running && !WrongUser && fix.CanRevert(backups);
    public Visibility RevertVisibility => CanRevert ? Visibility.Visible : Visibility.Collapsed;
    public Visibility ApplyVisibility => _status?.State is FixState.Applied ? Visibility.Collapsed : Visibility.Visible;
    public Visibility ShieldVisibility => NeedsElevation ? Visibility.Visible : Visibility.Collapsed;
    public Visibility CautionVisibility => fix.Caution is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility SourceVisibility => fix.SourceUrl is null ? Visibility.Collapsed : Visibility.Visible;
    public Visibility RecommendedVisibility => fix.Recommended ? Visibility.Visible : Visibility.Collapsed;

    public string ApplyLabel => fix.Category switch
    {
        Category.Cleanup => "Pulisci",
        Category.Repair => "Esegui",
        _ => fix is CommandFix ? "Esegui" : "Applica",
    };

    public string ApplyName => $"{ApplyLabel}: {fix.Title}";
    public string RevertName => $"Ripristina: {fix.Title}";

    public string StatusText
    {
        get
        {
            if (Running) return "In corso…";
            if (WrongUser) return "Disponibile solo dal tuo account, senza accesso amministratore";
            return _status switch
            {
                null => "Controllo…",
                { State: FixState.Unavailable } s => s.Note ?? "Non disponibile",
                { State: FixState.Applied } => CanRevert ? "Attivo" : "Già attivo",
                { State: FixState.NotApplied } => "Non attivo",
                { Bytes: { } bytes } s => s.Note is null ? Format.Bytes(bytes) : $"{Format.Bytes(bytes)}, {s.Note}",
                _ => _status.Note ?? "",
            };
        }
    }

    public async Task RefreshAsync()
    {
        try { _status = await Task.Run(fix.GetStatus); }
        catch (Exception e) { _status = new(FixState.Unavailable, e.Message); }
        Raise();
    }
}

public sealed class StartupViewModel(StartupApp app) : Observable
{
    public StartupApp App { get; private set; } = app;
    public bool Enabled => App.Enabled;
    public bool CanToggle => !App.Protected && !(App.RequiresAdmin && !Elevation.IsAdmin) && !(!App.RequiresAdmin && Elevation.IsOtherUser);
    public string Note => App.Protected ? "Protezione di Windows: resta attiva"
        : App.RequiresAdmin ? "Tutti gli utenti (serve l'accesso amministratore)" : "Solo il tuo utente";

    public void SetEnabled(bool enabled)
    {
        try
        {
            StartupApps.SetEnabled(App, enabled);
            App = App with { Enabled = enabled };
        }
        finally { Raise(); } // se fallisce, l'interruttore torna allo stato reale
    }
}

public sealed record Page(string Icon, string Title, string Intro, Category? Category = null);
