namespace PCOptimizer.Core;

public enum Category { Cleanup, Performance, Privacy, Repair }

public enum FixState
{
    /// <summary>Impostazione non ancora attiva: si può applicare.</summary>
    NotApplied,
    /// <summary>Impostazione già attiva.</summary>
    Applied,
    /// <summary>Operazione eseguibile in qualsiasi momento (pulizia, riparazione).</summary>
    Ready,
    /// <summary>Non utilizzabile su questo PC.</summary>
    Unavailable,
}

public sealed record FixStatus(FixState State, string? Note = null, long? Bytes = null);

/// <summary>Una voce della libreria: descrizione, controllo dello stato, applicazione e ripristino.</summary>
public abstract class Fix
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required Category Category { get; init; }
    /// <summary>Cosa fa, in una frase.</summary>
    public required string Summary { get; init; }
    /// <summary>Che beneficio aspettarsi, senza esagerare.</summary>
    public required string Benefit { get; init; }
    /// <summary>Effetti collaterali da conoscere prima di procedere.</summary>
    public string? Caution { get; init; }
    public string? SourceUrl { get; init; }
    public bool RequiresAdmin { get; init; }
    /// <summary>Agisce sul profilo dell'utente corrente, non sull'intero PC.</summary>
    public bool PerUser { get; init; }
    /// <summary>Incluso in "Applica i consigliati".</summary>
    public bool Recommended { get; init; }

    /// <summary>Non modifica Windows e non elimina file: si esegue senza avviso.</summary>
    public bool Harmless { get; init; }
    /// <summary>Elimina file che nemmeno un punto di ripristino può recuperare.</summary>
    public virtual bool DeletesFiles => false;

    public abstract FixStatus GetStatus();

    /// <returns>Un riepilogo di ciò che è stato fatto.</returns>
    public abstract Task<string> ApplyAsync(BackupStore backups, IProgress<string> log);

    public virtual bool CanRevert(BackupStore backups) => false;

    public virtual Task<string> RevertAsync(BackupStore backups) =>
        throw new NotSupportedException("Questa operazione non si può annullare.");
}

/// <summary>Errore previsto, con un messaggio adatto all'utente.</summary>
public sealed class FixException(string message) : Exception(message);
