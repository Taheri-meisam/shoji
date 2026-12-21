using System;
using System.IO;
using System.Linq;
using Shoji.Core;
using Xunit;

namespace Shoji.Tests;

/// <summary>
/// The real credential store of this system, under a name used by nothing else: Windows Credential Manager entries
/// starting with "ShojiTest-…:", or keyring items whose application is "shoji-test-…". Each test removes what it made.
/// </summary>
public static class PlatformStore
{
    static readonly string Run = Guid.NewGuid().ToString("N")[..12];
    static string? _unavailable;
    static bool _probed;

    public static ISecretStore Create(string suffix = "") =>
        OperatingSystem.IsWindows() ? new WindowsCredentialStore($"ShojiTest-{Run}{suffix}:") : new SecretServiceStore($"shoji-test-{Run}{suffix}");

    /// <summary>Null when the store works here; otherwise why not (no keyring running, no session bus, another system).</summary>
    public static string? Unavailable
    {
        get
        {
            if (_probed)
                return _unavailable;
            _probed = true;
            if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
                return _unavailable = "Shoji runs on Windows and Linux only";
            var store = Create("-probe");
            try
            {
                store.Set("probe", "probe");
                store.DeleteAll();
            }
            catch (Exception ex)
            {
                _unavailable = $"{store.Name} is not available here: {ex.Message}";
            }
            return _unavailable;
        }
    }
}

/// <summary>A test that needs the system's credential store; skipped (with the reason) where there is none.</summary>
public sealed class PlatformStoreFactAttribute : FactAttribute
{
    public PlatformStoreFactAttribute()
    {
        if (PlatformStore.Unavailable is { } reason)
            Skip = reason;
    }
}

public sealed class PlatformStoreTests : IDisposable
{
    readonly ISecretStore _store = PlatformStore.Create();

    public void Dispose()
    {
        try { _store.DeleteAll(); } catch (SecretStoreException) { /* the test itself has reported it */ }
    }

    [PlatformStoreFact]
    public void A_secret_can_be_saved_read_replaced_and_deleted()
    {
        Assert.Null(_store.Get("one"));

        _store.Set("one", "first value");
        Assert.Equal("first value", _store.Get("one"));

        _store.Set("one", "second value");
        Assert.Equal("second value", _store.Get("one"));

        _store.Delete("one");
        Assert.Null(_store.Get("one"));
        _store.Delete("one"); // not there any more: no error
    }

    [PlatformStoreFact]
    public void Secrets_come_back_exactly_as_they_went_in()
    {
        string[] secrets =
        {
            "ghp_0123456789abcdefghijklmnopqrstuvwxyzAB",
            "pässwörd with spaces, \"quotes\" and a \\ backslash",
            "日本語のパスワード 🔑",
            "Authorization: Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJhYmMifQ.c2lnbmF0dXJl",
            "https://calendar.google.com/calendar/ical/someone%40example.com/private-0123456789abcdef0123456789abcdef/basic.ics",
            new string('x', 2000),
        };
        for (int i = 0; i < secrets.Length; i++)
            _store.Set("s" + i, secrets[i]);
        for (int i = 0; i < secrets.Length; i++)
            Assert.Equal(secrets[i], _store.Get("s" + i));
    }

    [PlatformStoreFact]
    public void Delete_all_removes_every_entry_of_this_app_and_nothing_else()
    {
        var other = PlatformStore.Create("-other");
        try
        {
            other.Set("keep", "belongs to something else");
            _store.Set("a", "1");
            _store.Set("b", "2");
            _store.Set("c", "3");

            _store.DeleteAll();

            Assert.Null(_store.Get("a"));
            Assert.Null(_store.Get("b"));
            Assert.Null(_store.Get("c"));
            Assert.Equal("belongs to something else", other.Get("keep"));
            _store.DeleteAll(); // empty: no error
        }
        finally
        {
            other.DeleteAll();
        }
    }
}

/// <summary>The whole way with the real store: an older config.json is moved, read back, changed and deleted.</summary>
public sealed class PlatformMigrationTests : DataFolderTest
{
    readonly ISecretStore _real = PlatformStore.Create("-config");

    public PlatformMigrationTests() => Secrets.Store = _real;

    public override void Dispose()
    {
        try { _real.DeleteAll(); } catch (SecretStoreException) { /* the test itself has reported it */ }
        Secrets.Store = Store;
        base.Dispose();
    }

    [PlatformStoreFact]
    public void An_older_config_json_is_moved_into_the_real_store_and_deleted_again()
    {
        WriteLegacyConfig();

        var loaded = AppConfig.Load();

        AssertNoSecrets(ConfigText, "config.json after the move");
        Assert.Null(Secrets.PendingProblem);
        Restart(); // read from the store itself, not from memory
        AssertEverySecretReadable(AppConfig.Load());

        // A changed password: the new one is stored, the old entry is gone.
        string oldReference = loaded.Mqtt.Password!;
        Assert.True(AppConfig.Edit(c => c.Mqtt.Password = "changed in Settings"));
        Restart();
        AssertReveals("changed in Settings", AppConfig.Load().Mqtt.Password);
        Assert.Null(_real.Get(oldReference[Secrets.Prefix.Length..]));

        // "Delete saved credentials" / uninstall: nothing of Shoji's is left in the store.
        var references = Secrets.RefsIn(ConfigText).ToList();
        Assert.True(AppConfig.ForgetCredentials());
        foreach (var reference in references)
            Assert.Null(_real.Get(reference[Secrets.Prefix.Length..]));
        Assert.Empty(Secrets.RefsIn(File.ReadAllText(ConfigPath)));
    }
}
