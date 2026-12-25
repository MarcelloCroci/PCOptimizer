using System.Text;
using Microsoft.Win32;

namespace PCOptimizer.Core;

public sealed record Myth(string Title, string Why);

/// <summary>La libreria. Per aggiungere un'ottimizzazione basta una nuova voce qui.</summary>
public static class Catalog
{
    private const string PerformanceTips = "https://support.microsoft.com/en-us/windows/experience/performance-optimization/tips-to-improve-pc-performance-in-windows";
    private const string SystemFiles = "https://support.microsoft.com/en-us/windows/experience/backup-recovery/use-the-system-file-checker-tool-to-repair-missing-or-corrupted-system-files";
    private const string ComponentStore = "https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/clean-up-the-winsxs-folder?view=windows-11";

    private const string CurrentVersion = @"Software\Microsoft\Windows\CurrentVersion\";
    private const string Content = CurrentVersion + "ContentDeliveryManager";

    private const string PolicyDocs = "https://learn.microsoft.com/en-us/windows/client-management/mdm/";
    private const string ManagedNote = "In Impostazioni comparirà \"Alcune impostazioni sono gestite dall'organizzazione\": è normale.";

    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static readonly string Dism = ProcessRunner.System32("Dism.exe");

    private static RegistryEntry User(string path, string name, object target, object? whenMissing = null) =>
        new(RegistryHive.CurrentUser, path, name, target, whenMissing);

    /// <summary>Criterio di Windows valido per tutto il PC. Senza la voce, il criterio non è impostato.</summary>
    private static RegistryEntry Policy(string area, string name, int target) =>
        new(RegistryHive.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\" + area, name, target);

    public static IReadOnlyList<Fix> All { get; } =
    [
        // ---------- Pulizia ----------
        new CleanupFix
        {
            Id = "temp-user", Category = Category.Cleanup, PerUser = true, Recommended = true,
            Title = "File temporanei delle app",
            Summary = "Svuota la cartella %TEMP% del tuo utente, saltando i file in uso e quelli delle ultime 24 ore.",
            Benefit = "Libera spazio. Il PC accelera solo se il disco era quasi pieno.",
            SourceUrl = PerformanceTips,
            Roots = [Path.GetTempPath()], MinAge = TimeSpan.FromHours(24), TempOnly = true,
        },
        new CleanupFix
        {
            Id = "temp-windows", Category = Category.Cleanup, RequiresAdmin = true, Recommended = true,
            Title = "File temporanei di Windows",
            Summary = @"Svuota Windows\Temp, saltando i file in uso e quelli delle ultime 24 ore.",
            Benefit = "Libera spazio lasciato da installazioni e servizi.",
            SourceUrl = PerformanceTips,
            Roots = [Path.Combine(Windows, "Temp")], MinAge = TimeSpan.FromHours(24), TempOnly = true,
        },
        new CleanupFix
        {
            Id = "crash-reports", Category = Category.Cleanup, PerUser = true, Recommended = true,
            Title = "Rapporti di errore vecchi",
            Summary = "Elimina i dump e le segnalazioni di arresto anomalo più vecchi di 7 giorni.",
            Benefit = "Libera spazio: un singolo dump può occupare centinaia di MB.",
            Caution = "Se stai facendo analizzare un crash a un tecnico, aspetta prima di eliminarli.",
            Roots =
            [
                Path.Combine(Local, "CrashDumps"),
                Path.Combine(Local, @"Microsoft\Windows\WER\ReportArchive"),
                Path.Combine(Local, @"Microsoft\Windows\WER\ReportQueue"),
            ],
            MinAge = TimeSpan.FromDays(7),
        },
        new UpdateCacheFix
        {
            Id = "update-cache", Category = Category.Cleanup, RequiresAdmin = true,
            Title = "Cache di Windows Update",
            Summary = "Elimina i pacchetti di aggiornamento già scaricati, dopo aver fermato per un momento i servizi.",
            Benefit = "Libera spazio e può sbloccare un aggiornamento che non si installa.",
            Caution = "Gli aggiornamenti scaricati ma non ancora installati verranno scaricati di nuovo.",
            Roots = [Path.Combine(Windows, @"SoftwareDistribution\Download")],
        },
        new CommandFix
        {
            Id = "component-store", Category = Category.Cleanup, RequiresAdmin = true,
            Title = "Vecchi componenti di Windows",
            Summary = "Usa DISM per rimuovere le versioni superate dei componenti dopo gli aggiornamenti.",
            Benefit = "Può liberare diversi GB. Dura vari minuti.",
            Caution = "Dopo la pulizia potresti non poter più disinstallare gli aggiornamenti già installati.",
            SourceUrl = ComponentStore,
            FileName = Dism, Arguments = ["/Online", "/Cleanup-Image", "/StartComponentCleanup"],
            Success = "Archivio componenti ripulito.",
        },
        new RecycleBinFix
        {
            Id = "recycle-bin", Category = Category.Cleanup, PerUser = true,
            Title = "Cestino",
            Summary = "Svuota il Cestino su tutti i dischi.",
            Benefit = "Libera lo spazio occupato dai file che avevi già eliminato.",
            Caution = "I file nel Cestino vengono eliminati per sempre. Controllalo prima.",
        },

        // ---------- Prestazioni ----------
        new PowerPlanFix
        {
            Id = "power-plan", Category = Category.Performance,
            Title = "Combinazione \"Prestazioni elevate\"",
            Summary = "Fa mantenere al processore frequenze più alte.",
            Benefit = "Reattività migliore sotto carico, soprattutto sui PC fissi.",
            Caution = "Consuma di più. Su un portatile riduce l'autonomia e scalda.",
            SourceUrl = PerformanceTips,
        },
        new AnimationsFix
        {
            Id = "animations", Category = Category.Performance, PerUser = true,
            Title = "Disattiva le animazioni",
            Summary = "Toglie gli effetti di apertura e chiusura di finestre e menu.",
            Benefit = "Windows sembra subito più scattante, in particolare sui PC datati.",
            SourceUrl = PerformanceTips,
        },
        new RegistryFix
        {
            Id = "transparency", Category = Category.Performance, PerUser = true,
            Title = "Disattiva la trasparenza",
            Summary = "Rende opachi barra delle applicazioni, Start e finestre.",
            Benefit = "Alleggerisce un po' le schede grafiche integrate. Su quelle recenti non si nota.",
            SourceUrl = PerformanceTips,
            Values = [User(CurrentVersion + @"Themes\Personalize", "EnableTransparency", 0, 1)],
        },
        new RegistryFix
        {
            Id = "game-recording", Category = Category.Performance, PerUser = true,
            Title = "Disattiva la registrazione dei giochi",
            Summary = "Spegne la cattura di Xbox Game Bar, compresa quella in background.",
            Benefit = "Può recuperare qualche FPS se la registrazione in background era attiva.",
            Caution = "Non potrai più registrare clip con Game Bar finché non ripristini.",
            Values =
            [
                User(CurrentVersion + "GameDVR", "AppCaptureEnabled", 0, 1),
                User(@"System\GameConfigStore", "GameDVR_Enabled", 0, 1),
            ],
        },
        new RegistryFix
        {
            Id = "game-mode", Category = Category.Performance, PerUser = true, Recommended = true,
            Title = "Modalità gioco attiva",
            Summary = "Dà la priorità al gioco e rimanda le attività in background di Windows Update.",
            Benefit = "Frame rate più stabile. Di solito è già attiva.",
            Values = [User(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, 1)],
        },
        new CommandFix
        {
            Id = "optimize-drive", Category = Category.Performance, RequiresAdmin = true, Recommended = true,
            Title = "Ottimizza il disco di sistema",
            Summary = "Windows sceglie l'operazione adatta: TRIM sugli SSD, deframmentazione sui dischi meccanici.",
            Benefit = "Mantiene costanti le prestazioni del disco. Windows lo fa già ogni settimana, se non è stato disattivato.",
            Caution = "Su un disco meccanico può richiedere ore.",
            SourceUrl = "https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/defrag",
            FileName = ProcessRunner.System32("defrag.exe"),
            Arguments = [Path.GetPathRoot(Windows)!.TrimEnd('\\'), "/O"],
            Success = "Disco ottimizzato.",
        },

        new RegistryFix
        {
            Id = "end-task", Category = Category.Performance, PerUser = true, Recommended = true,
            Title = "\"Termina attività\" dalla barra delle applicazioni",
            Summary = "Aggiunge la voce al menu del tasto destro sulle icone dei programmi aperti.",
            Benefit = "Chiudi un programma bloccato senza aprire Gestione attività.",
            Caution = "Terminare un programma fa perdere il lavoro non salvato.",
            Values = [User(CurrentVersion + @"Explorer\Advanced\TaskbarDeveloperSettings", "TaskbarEndTask", 1, 0)],
        },
        new RegistryFix
        {
            Id = "folder-discovery", Category = Category.Performance, PerUser = true,
            Title = "Niente rilevamento automatico del tipo di cartella",
            Summary = "Esplora file non analizza più il contenuto per scegliere tra vista foto, musica o documenti.",
            Benefit = "Le cartelle con molti file si aprono prima.",
            Caution = "Le cartelle di foto e musica useranno la vista generica. Quelle già personalizzate non cambiano.",
            AfterApply = "Chiudi e riapri Esplora file.",
            Values = [User(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\Bags\AllFolders\Shell", "FolderType", "NotSpecified")],
        },
        new RegistryFix
        {
            Id = "update-sharing", Category = Category.Performance, RequiresAdmin = true, Recommended = true,
            Title = "Non condividere gli aggiornamenti con altri PC",
            Summary = "Windows scarica gli aggiornamenti solo da Microsoft e non li invia ad altri computer.",
            Benefit = "Libera banda in upload. Gli aggiornamenti continuano ad arrivare.",
            Caution = ManagedNote,
            SourceUrl = PolicyDocs + "policy-csp-deliveryoptimization",
            Values = [Policy("DeliveryOptimization", "DODownloadMode", 0)],
        },

        // ---------- Privacy ----------
        new RegistryFix
        {
            Id = "suggested-apps", Category = Category.Privacy, PerUser = true, Recommended = true,
            Title = "Niente app e suggerimenti sponsorizzati",
            Summary = "Impedisce a Windows di installare app consigliate e di mostrare suggerimenti in Start e Impostazioni.",
            Benefit = "Meno app indesiderate e meno notifiche.",
            Values =
            [
                User(Content, "SilentInstalledAppsEnabled", 0, 1),
                User(Content, "SystemPaneSuggestionsEnabled", 0, 1),
                User(Content, "SoftLandingEnabled", 0, 1),
                User(Content, "SubscribedContent-338388Enabled", 0, 1),
                User(Content, "SubscribedContent-338389Enabled", 0, 1),
                User(Content, "SubscribedContent-338393Enabled", 0, 1),
                User(Content, "SubscribedContent-353694Enabled", 0, 1),
                User(Content, "SubscribedContent-353696Enabled", 0, 1),
            ],
        },
        new RegistryFix
        {
            Id = "advertising-id", Category = Category.Privacy, PerUser = true, Recommended = true,
            Title = "Disattiva l'ID pubblicità",
            Summary = "Le app non possono più usare un identificatore comune per profilarti.",
            Benefit = "Più privacy. Non cambia la velocità.",
            Values = [User(CurrentVersion + "AdvertisingInfo", "Enabled", 0, 1)],
        },
        new RegistryFix
        {
            Id = "tailored-experiences", Category = Category.Privacy, PerUser = true, Recommended = true,
            Title = "Disattiva le esperienze personalizzate",
            Summary = "Microsoft non usa i dati di diagnostica per proporti consigli e annunci.",
            Benefit = "Più privacy. Non cambia la velocità.",
            Values = [User(CurrentVersion + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)],
        },
        new RegistryFix
        {
            Id = "telemetry", Category = Category.Privacy, RequiresAdmin = true, Recommended = true,
            Title = "Telemetria ridotta al minimo",
            Summary = "Windows invia a Microsoft solo i dati di diagnostica obbligatori.",
            Benefit = "Più privacy. Su Home e Pro la telemetria non si può spegnere del tutto.",
            Caution = ManagedNote,
            SourceUrl = PolicyDocs + "policy-csp-system",
            // 0 (nessun dato) vale solo su Enterprise ed Education; altrove equivale a 1.
            Values = [Policy("DataCollection", "AllowTelemetry", 1) with { AlsoAccepted = 0 }],
        },
        new RegistryFix
        {
            Id = "activity-history", Category = Category.Privacy, RequiresAdmin = true, Recommended = true,
            Title = "Disattiva la cronologia attività",
            Summary = "Windows non registra più le app e i file che apri e non li invia a Microsoft.",
            Benefit = "Più privacy. Non cambia la velocità.",
            Caution = ManagedNote,
            SourceUrl = PolicyDocs + "policy-csp-privacy",
            Values =
            [
                Policy("System", "EnableActivityFeed", 0),
                Policy("System", "PublishUserActivities", 0),
                Policy("System", "UploadUserActivities", 0),
            ],
        },
        new RegistryFix
        {
            Id = "location", Category = Category.Privacy, RequiresAdmin = true,
            Title = "Disattiva la posizione",
            Summary = "Nessuna app può conoscere la posizione del PC, per tutti gli utenti.",
            Benefit = "Più privacy. Non cambia la velocità.",
            Caution = "Smettono di funzionare \"Trova il mio dispositivo\", il meteo locale e il fuso orario automatico. " + ManagedNote,
            SourceUrl = PolicyDocs + "policy-csp-system",
            Values = [Policy("LocationAndSensors", "DisableLocation", 1)],
        },
        new RegistryFix
        {
            Id = "file-extensions", Category = Category.Privacy, PerUser = true, Recommended = true,
            Title = "Mostra le estensioni dei file",
            Summary = "Esplora file mostra il nome completo, per esempio \"fattura.pdf.exe\".",
            Benefit = "Riconosci subito i programmi travestiti da documenti.",
            AfterApply = "Se non vedi la differenza, riapri Esplora file.",
            Values = [User(CurrentVersion + @"Explorer\Advanced", "HideFileExt", 0, 1)],
        },

        // ---------- Riparazione ----------
        new CommandFix
        {
            Id = "restore-point", Category = Category.Repair, RequiresAdmin = true,
            Title = "Crea un punto di ripristino",
            Summary = "Salva lo stato di Windows, così puoi tornare indietro.",
            Benefit = "Consigliato prima di qualsiasi altra modifica.",
            FileName = ProcessRunner.PowerShell,
            Arguments = ProcessRunner.PowerShellArgs(
                "Checkpoint-Computer -Description 'PC Optimizer' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningVariable w; if($w){exit 20}"),
            Success = "Punto di ripristino creato.",
            KnownFailures = new Dictionary<int, string>
            {
                [1] = "Punto di ripristino non creato. Controlla che la Protezione sistema sia attiva per il disco C:.",
                [20] = "Windows ne crea al massimo uno ogni 24 ore: ne esiste già uno recente.",
            },
        },
        new CommandFix
        {
            Id = "dism-repair", Category = Category.Repair, RequiresAdmin = true,
            Title = "1. Ripara l'immagine di Windows",
            Summary = "DISM controlla i componenti di sistema e scarica da Windows Update quelli danneggiati.",
            Benefit = "Utile con errori, blocchi o aggiornamenti che falliscono. Non serve su un PC sano.",
            Caution = "Richiede Internet e può durare più di 15 minuti.",
            SourceUrl = SystemFiles,
            FileName = Dism, Arguments = ["/Online", "/Cleanup-Image", "/RestoreHealth"],
            Success = "Immagine di Windows controllata. Ora esegui il passaggio 2.",
        },
        new CommandFix
        {
            Id = "sfc", Category = Category.Repair, RequiresAdmin = true,
            Title = "2. Controlla i file di sistema",
            Summary = "SFC verifica i file protetti di Windows e sostituisce quelli corrotti.",
            Benefit = "Completa la riparazione iniziata da DISM.",
            Caution = "Può durare più di 10 minuti.",
            SourceUrl = SystemFiles,
            FileName = ProcessRunner.System32("sfc.exe"), Arguments = ["/scannow"],
            OutputEncoding = Encoding.Unicode,
            Success = "Controllo terminato. L'esito è nel registro attività.",
        },
        new CommandFix
        {
            Id = "dns-cache", Category = Category.Repair,
            Title = "Svuota la cache DNS",
            Summary = "Windows dimentica gli indirizzi dei siti già visitati e li richiede di nuovo.",
            Benefit = "Risolve alcuni siti che non si aprono. Non velocizza la connessione.",
            FileName = ProcessRunner.System32("ipconfig.exe"), Arguments = ["/flushdns"],
            Success = "Cache DNS svuotata.",
        },
    ];

    public static IReadOnlyList<Myth> Myths { get; } =
    [
        new("Svuotare la cartella Prefetch", "Windows la usa per avviare prima i programmi. Se la svuoti, i primi avvii diventano più lenti, e poi si riempie di nuovo."),
        new("Pulire il registro di sistema", "Le voci orfane non rallentano il PC. Un pulitore che sbaglia può invece bloccare programmi o Windows."),
        new("Disattivare Windows Defender o il firewall", "Il guadagno è minimo e il PC resta esposto. Nessuna ottimizzazione vale questo rischio."),
        new("Bloccare Windows Update", "Restano aperte falle di sicurezza note. Meglio impostare l'orario di attività o una pausa breve."),
        new("Eliminare il file di paging", "Se la RAM si riempie, i programmi si chiudono di colpo. La gestione automatica va bene quasi per tutti."),
        new("Cancellare WinSxS a mano", "Contiene componenti necessari a Windows. Si riduce solo con DISM, dalla sezione Pulizia."),
        new("Impostare il numero di processori in msconfig", "Windows usa già tutti i core. Quell'opzione serve per i test e può soltanto limitarli."),
        new("Disattivare servizi in blocco", "Le liste copiate da Internet rompono stampa, Wi-Fi, Store o accesso, con benefici quasi mai misurabili."),
        new("Programmi che \"liberano la RAM\"", "La RAM usata come cache rende il PC più veloce. Svuotarla costringe Windows a rileggere tutto dal disco."),
        new("Incollare nel terminale comandi presi da un video", "Comandi come \"irm ... | iex\" scaricano uno script e lo eseguono subito, spesso come amministratore. Il contenuto può cambiare in ogni momento."),
    ];
}
