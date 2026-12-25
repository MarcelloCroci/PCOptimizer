using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;

namespace PCOptimizer.App;

public static class Elevation
{
    private const string UserArgument = "--user-sid=";
    private static readonly WindowsIdentity Identity = WindowsIdentity.GetCurrent();

    public static bool IsAdmin { get; } = new WindowsPrincipal(Identity).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>
    /// Vero se l'accesso amministratore è avvenuto con un account diverso da quello che ha aperto l'app:
    /// le impostazioni personali finirebbero nel profilo sbagliato.
    /// </summary>
    public static bool IsOtherUser { get; } =
        Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith(UserArgument)) is { } argument
        && argument[UserArgument.Length..] != Identity.User?.Value;

    /// <returns>false se l'utente ha rifiutato la richiesta di Windows.</returns>
    public static bool Restart()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, UserArgument + Identity.User?.Value)
            {
                UseShellExecute = true,
                Verb = "runas",
            });
            return true;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return false; }
    }
}
