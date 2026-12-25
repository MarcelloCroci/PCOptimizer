using Microsoft.Win32;
using PCOptimizer.Core;
using Xunit;

namespace PCOptimizer.Tests;

/// <summary>I test usano solo cartelle temporanee e una chiave di registro dedicata: nessuna impostazione reale cambia.</summary>
public sealed class CoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("pcopt-test-").FullName;
    private readonly string _key = $@"Software\PCOptimizer.Tests\{Guid.NewGuid():N}";
    private readonly IProgress<string> _log = new Progress<string>();

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\PCOptimizer.Tests", throwOnMissingSubKey: false);
    }

    private string AddFile(string relative, int ageHours, int size = 10)
    {
        var path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[size]);
        var time = DateTime.UtcNow.AddHours(-ageHours);
        File.SetCreationTimeUtc(path, time);
        File.SetLastWriteTimeUtc(path, time);
        return path;
    }

    private RegistryFix MakeFix(params RegistryDword[] values) => new()
    {
        Id = "t", Title = "t", Summary = "t", Benefit = "t", Category = Category.Privacy, Values = values,
    };

    private RegistryDword Value(string name, int target) => new(RegistryHive.CurrentUser, _key, name, target);

    [Fact]
    public void Cleaner_deletes_only_old_files_and_measure_matches()
    {
        var old = AddFile(@"a\old.tmp", 48, 100);
        var recent = AddFile(@"a\new.tmp", 1);
        var age = TimeSpan.FromHours(24);

        Assert.Equal(100, SafeCleaner.Measure(_dir, age).Bytes);
        Assert.True(File.Exists(old));
        Assert.Equal(new CleanupResult(100, 1, 0), SafeCleaner.Clean(_dir, age));
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(recent));
    }

    [Fact]
    public void Cleaner_keeps_a_recently_created_file_with_an_old_write_date()
    {
        var file = AddFile("extracted.dll", 48);
        File.SetCreationTimeUtc(file, DateTime.UtcNow);
        SafeCleaner.Clean(_dir, TimeSpan.FromHours(24));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Cleaner_skips_files_in_use()
    {
        var file = AddFile("locked.tmp", 48);
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(new CleanupResult(0, 0, 1), SafeCleaner.Clean(_dir, TimeSpan.Zero));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task Cleaner_does_not_follow_junctions()
    {
        var precious = AddFile(@"outside\precious.txt", 48);
        var root = Directory.CreateDirectory(Path.Combine(_dir, "root")).FullName;
        var code = await ProcessRunner.RunAsync(ProcessRunner.System32("cmd.exe"),
            ["/c", "mklink", "/J", Path.Combine(root, "link"), Path.GetDirectoryName(precious)!], _log);
        Assert.Equal(0, code);

        SafeCleaner.Clean(root, TimeSpan.Zero);
        Assert.True(File.Exists(precious));
        Directory.Delete(Path.Combine(root, "link"));
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32\..")]
    [InlineData(@"\\server\share\temp")]
    [InlineData("temp")]
    [InlineData("")]
    public void Dangerous_roots_are_refused(string path) => Assert.False(SafeCleaner.IsSafeRoot(path));

    [Fact]
    public void Personal_folders_are_refused_and_temp_is_accepted()
    {
        Assert.False(SafeCleaner.IsSafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(SafeCleaner.IsSafeRoot(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));
        Assert.False(SafeCleaner.IsSafeTempRoot(@"D:\Lavoro"));
        Assert.True(SafeCleaner.IsSafeTempRoot(@"C:\Windows\Temp"));
        Assert.True(SafeCleaner.IsSafeTempRoot(Path.GetTempPath()));
    }

    [Fact]
    public async Task Registry_fix_restores_existing_and_missing_values_after_a_restart()
    {
        Value("existing", 0).Write(7);
        var fix = MakeFix(Value("existing", 1), Value("missing", 1));

        await fix.ApplyAsync(new BackupStore(_dir), _log);
        Assert.Equal(FixState.Applied, fix.GetStatus().State);

        var reopened = new BackupStore(_dir);
        Assert.True(fix.CanRevert(reopened));
        await fix.RevertAsync(reopened);
        Assert.Equal(7, Value("existing", 0).Read());
        Assert.Null(Value("missing", 0).Read());
        Assert.False(fix.CanRevert(new BackupStore(_dir)));
    }

    [Fact]
    public async Task Applying_twice_keeps_the_first_original()
    {
        Value("v", 0).Write(5);
        var fix = MakeFix(Value("v", 1));
        var store = new BackupStore(_dir);
        await fix.ApplyAsync(store, _log);
        await fix.ApplyAsync(store, _log);
        await fix.RevertAsync(store);
        Assert.Equal(5, Value("v", 0).Read());
    }

    [Fact]
    public async Task Failed_apply_rolls_back()
    {
        Value("v", 0).Write(5);
        // Il secondo valore usa un nome di chiave troppo lungo: la scrittura fallisce.
        var fix = MakeFix(Value("v", 1), new RegistryDword(RegistryHive.CurrentUser, _key + "\\" + new string('x', 300), "z", 1));
        var store = new BackupStore(_dir);
        await Assert.ThrowsAnyAsync<Exception>(() => fix.ApplyAsync(store, _log));
        Assert.Equal(5, Value("v", 0).Read());
        Assert.False(store.Has("t"));
    }

    [Fact]
    public void Corrupt_backup_is_kept_aside()
    {
        File.WriteAllText(Path.Combine(_dir, "backup.json"), "{ rotto");
        Assert.False(new BackupStore(_dir).Has("t"));
        Assert.Single(Directory.GetFiles(_dir, "*.bad"));
    }

    [Fact]
    public void Startup_flag_round_trips()
    {
        Assert.True(StartupApps.Decode(null));
        Assert.True(StartupApps.Decode(StartupApps.Encode(true, DateTime.UtcNow)));
        Assert.False(StartupApps.Decode(StartupApps.Encode(false, DateTime.UtcNow)));
    }

    [Fact]
    public void Catalog_is_consistent()
    {
        Assert.Equal(Catalog.All.Count, Catalog.All.Select(f => f.Id).Distinct().Count());
        foreach (var fix in Catalog.All)
        {
            fix.GetStatus(); // sola lettura: non deve lanciare eccezioni
            if (fix is RegistryFix r)
                Assert.Equal(fix.RequiresAdmin, r.Values.Any(v => v.Hive == RegistryHive.LocalMachine));
        }
        Assert.DoesNotContain(Catalog.All, f => f is RecycleBinFix && f.Recommended);
    }

    [Fact]
    public void Native_settings_accept_their_current_value()
    {
        // Riscrive il valore già attivo: verifica le chiamate a Windows senza cambiare nulla.
        var animations = Native.GetAnimations();
        Native.SetAnimations(animations);
        Assert.Equal(animations, Native.GetAnimations());

        var plan = Native.GetPowerPlan();
        Assert.True(Native.PowerPlanExists(plan));
        Assert.False(Native.PowerPlanExists(Guid.NewGuid()));
        Native.SetPowerPlan(plan);
        Assert.Equal(plan, Native.GetPowerPlan());
    }

    [Fact]
    public async Task Failing_command_reports_the_known_message()
    {
        var fix = new CommandFix
        {
            Id = "c", Title = "c", Summary = "c", Benefit = "c", Category = Category.Repair, Success = "ok",
            FileName = ProcessRunner.PowerShell, Arguments = ProcessRunner.PowerShellArgs("exit 20"),
            KnownFailures = new Dictionary<int, string> { [20] = "messaggio noto" },
        };
        var error = await Assert.ThrowsAsync<FixException>(() => fix.ApplyAsync(new BackupStore(_dir), _log));
        Assert.Equal("messaggio noto", error.Message);
    }
}
