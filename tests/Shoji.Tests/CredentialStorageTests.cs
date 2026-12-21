using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Shoji.Core;
using Xunit;

namespace Shoji.Tests;

/// <summary>Saving and loading: credentials go to the store, config.json keeps references and everything else.</summary>
public sealed class SaveAndLoadTests : DataFolderTest
{
    [Fact]
    public void Save_keeps_every_credential_out_of_config_json()
    {
        Assert.True(WithEverySecret().Save());

        AssertNoSecrets(ConfigText, "config.json");
        // One store entry per credential, and nothing else.
        Assert.Equal(AllSecrets.OrderBy(s => s), Store.Items.Values.OrderBy(s => s));
        Assert.Equal(AllSecrets.Length, Secrets.RefsIn(ConfigText).Count);
    }

    [Fact]
    public void Save_leaves_the_other_settings_in_config_json()
    {
        WithEverySecret().Save();

        string text = ConfigText;
        Assert.Contains("http://homeassistant.local:8123", text);
        Assert.Contains("light.desk=Desk lamp", text);
        Assert.Contains("owner/repo", text);
        Assert.Contains("https://api.example.test/v1/value", text);
        Assert.Contains("broker.local", text);
        Assert.Contains("shoji-user", text); // a user name is not a secret
        Assert.Contains("\"Name\": \"Work\"", text);
        // Up to 1.23.0 the MQTT settings were also written as one line, "Signature", password included.
        Assert.DoesNotContain("\"Signature\"", text);
    }

    [Fact]
    public void Load_gives_references_that_read_back_the_credentials()
    {
        WithEverySecret().Save();
        Restart();

        var loaded = AppConfig.Load();

        AssertEverySecretReadable(loaded);
        Assert.Equal("broker.local", loaded.Mqtt.Host);
        Assert.Equal("shoji-user", loaded.Mqtt.User);
        Assert.Null(Secrets.PendingProblem);
    }

    [Fact]
    public void Saving_again_does_not_touch_the_store()
    {
        WithEverySecret().Save();
        string before = ConfigText;
        int sets = Store.Sets;
        Restart();

        Assert.True(AppConfig.Edit(c => c.Theme = "sumi"));

        Assert.Equal(sets, Store.Sets);
        Assert.Equal(AllSecrets.Length, Store.Items.Count);
        Assert.Equal(Secrets.RefsIn(before), Secrets.RefsIn(ConfigText));
    }

    [Fact]
    public void A_credential_typed_in_Settings_is_stored_and_the_old_one_removed()
    {
        WithEverySecret().Save();
        string oldReference = AppConfig.Load().Mqtt.Password!;

        Assert.True(AppConfig.Edit(c => c.Mqtt.Password = "a-new-broker-password"));

        var loaded = AppConfig.Load();
        Assert.NotEqual(oldReference, loaded.Mqtt.Password);
        AssertReveals("a-new-broker-password", loaded.Mqtt.Password);
        Assert.DoesNotContain("a-new-broker-password", ConfigText);
        Assert.DoesNotContain(MqttPassword, Store.Items.Values);
        Assert.False(Store.Items.ContainsKey(oldReference[Secrets.Prefix.Length..]));
    }

    [Fact]
    public void A_new_credential_is_refused_when_the_store_is_unavailable_and_never_written_as_plain_text()
    {
        new AppConfig { LayoutVersion = AppConfig.CurrentLayoutVersion }.Save();
        string before = ConfigText;
        Store.Unavailable = true;

        bool saved = AppConfig.Edit(c => c.Obs.Password = "typed-while-the-store-is-locked");

        Assert.False(saved);
        Assert.NotNull(AppConfig.SaveProblem);
        Assert.Contains("the test store", AppConfig.SaveProblem);
        Assert.Equal(before, ConfigText);
        Assert.DoesNotContain("typed-while-the-store-is-locked", LogText);
    }

    [Fact]
    public void A_store_that_loses_what_it_was_given_is_treated_as_unavailable()
    {
        new AppConfig { LayoutVersion = AppConfig.CurrentLayoutVersion }.Save();
        Store.DropsWrites = true;

        Assert.False(AppConfig.Edit(c => c.Obs.Password = "never-kept"));

        Assert.NotNull(AppConfig.SaveProblem);
        Assert.DoesNotContain("never-kept", ConfigText);
    }

    [Fact]
    public void Reading_says_why_when_the_store_is_locked_or_the_entry_is_gone()
    {
        WithEverySecret().Save();
        Restart();
        var loaded = AppConfig.Load();

        Store.Unavailable = true;
        Assert.False(Secrets.TryReveal(loaded.Mqtt.Password, out var secret, out var problem));
        Assert.Null(secret);
        Assert.Contains("the test store is locked", problem);

        Store.Unavailable = false;
        Store.Items.Clear();
        Assert.False(Secrets.TryReveal(loaded.Obs.Password, out secret, out problem));
        Assert.Null(secret);
        Assert.Contains("no longer in the test store", problem);
    }

    [Fact]
    public void A_shared_layout_carries_neither_credentials_nor_references()
    {
        WithEverySecret().Save();
        var loaded = AppConfig.Load();

        string json = LayoutShare.ToJson(LayoutShare.Export(loaded, includeScenes: true));
        string code = LayoutShare.ToCode(LayoutShare.Export(loaded, includeScenes: true));

        AssertNoSecrets(json, "the exported layout");
        Assert.Empty(Secrets.RefsIn(json));
        Assert.Empty(Secrets.RefsIn(LayoutShare.ToJson(LayoutShare.Parse(code))));
    }

    [Fact]
    public void Nothing_secret_is_written_to_the_log()
    {
        WriteLegacyConfig();
        AppConfig.Load();
        AppConfig.Edit(c => c.Mqtt.Password = "another-password-for-the-log-test");
        AppConfig.ForgetCredentials();

        AssertNoSecrets(LogText, "log.txt");
        Assert.DoesNotContain("another-password-for-the-log-test", LogText);
    }
}

/// <summary>The first start after an upgrade: plain-text credentials move out of config.json.</summary>
public sealed class MigrationTests : DataFolderTest
{
    [Fact]
    public void Plain_text_credentials_move_into_the_store_on_the_first_load()
    {
        WriteLegacyConfig();
        AssertContainsEverySecret(ConfigText); // what the older version left

        var loaded = AppConfig.Load();

        AssertNoSecrets(ConfigText, "config.json after the move");
        AssertEverySecretReadable(loaded);
        Assert.Equal(AllSecrets.OrderBy(s => s), Store.Items.Values.OrderBy(s => s));
        Assert.Null(Secrets.PendingProblem);
        Assert.Contains("Moved 8 saved credential(s) out of config.json", LogText);
        // The rest of the settings came through.
        Assert.Equal("broker.local", loaded.Mqtt.Host);
        Assert.Equal("http://homeassistant.local:8123", TileOf(loaded, "homeassistant").Opt("Url"));
    }

    [Fact]
    public void Running_it_twice_changes_nothing_the_second_time()
    {
        WriteLegacyConfig();
        AppConfig.Load();
        string afterFirst = ConfigText;
        var entries = Store.Items.ToDictionary(e => e.Key, e => e.Value);
        int sets = Store.Sets;
        Restart();

        var again = AppConfig.Load();

        Assert.Equal(afterFirst, ConfigText);
        Assert.Equal(sets, Store.Sets);
        Assert.Equal(entries, Store.Items);
        AssertEverySecretReadable(again);
    }

    [Fact]
    public void With_the_store_unavailable_nothing_is_lost_and_it_moves_at_a_later_start()
    {
        WriteLegacyConfig();
        string legacy = ConfigText;
        Store.Unavailable = true;

        var loaded = AppConfig.Load();

        // The file is untouched, the credentials still work, and the user is told.
        Assert.Equal(legacy, ConfigText);
        Assert.True(Secrets.TryReveal(loaded.Mqtt.Password, out var password, out _));
        Assert.Equal(MqttPassword, password);
        Assert.True(Secrets.TryReveal(TileOf(loaded, "github").Opt("Token"), out var token, out _));
        Assert.Equal(GitHubToken, token);
        Assert.NotNull(Secrets.PendingNotice);
        Assert.Contains("the test store is locked", Secrets.PendingNotice);

        // Other loads in the same run don't hammer the store, and still lose nothing.
        AppConfig.Load();
        Assert.Equal(legacy, ConfigText);

        Store.Unavailable = false;
        Restart();
        var later = AppConfig.Load();

        AssertNoSecrets(ConfigText, "config.json after the move");
        AssertEverySecretReadable(later);
        Assert.Null(Secrets.PendingNotice);
    }

    [Fact]
    public void A_store_that_fails_midway_leaves_config_json_as_it_was_and_no_half_moved_entries()
    {
        WriteLegacyConfig();
        string legacy = ConfigText;
        Store.SetsBeforeFailing = 3; // takes three of the eight, then refuses

        var loaded = AppConfig.Load();

        Assert.Equal(legacy, ConfigText);
        Assert.Empty(Store.Items);
        Assert.Equal(MqttPassword, loaded.Mqtt.Password);
        Assert.Equal(HaToken, TileOf(loaded, "homeassistant").Opt("Token"));
        Assert.NotNull(Secrets.PendingProblem);

        Store.SetsBeforeFailing = -1;
        Restart();
        var later = AppConfig.Load();

        AssertNoSecrets(ConfigText, "config.json after the move");
        AssertEverySecretReadable(later);
        Assert.Equal(AllSecrets.Length, Store.Items.Count);
    }

    [Fact]
    public void When_config_json_cannot_be_written_the_move_is_undone_and_tried_again()
    {
        WriteLegacyConfig();
        string legacy = ConfigText;
        // Something in the way of the temporary file the save writes first.
        Directory.CreateDirectory(ConfigPath + ".tmp");

        var loaded = AppConfig.Load();

        Assert.Equal(legacy, ConfigText);
        Assert.Empty(Store.Items);
        Assert.Equal(ObsPassword, loaded.Obs.Password); // still usable from memory
        Assert.NotNull(Secrets.PendingProblem);

        Directory.Delete(ConfigPath + ".tmp");
        Restart();
        var later = AppConfig.Load();

        AssertNoSecrets(ConfigText, "config.json after the move");
        AssertEverySecretReadable(later);
        Assert.Equal(AllSecrets.Length, Store.Items.Count);
    }

    [Fact]
    public void While_the_move_is_pending_other_settings_save_but_no_new_plain_text_is_added()
    {
        WriteLegacyConfig();
        Store.Unavailable = true;
        AppConfig.Load();

        Assert.True(AppConfig.Edit(c => c.Theme = "sumi"));
        Assert.Contains("\"Theme\": \"sumi\"", ConfigText);
        AssertContainsEverySecret(ConfigText); // what was there stays, so nothing is lost

        Assert.False(AppConfig.Edit(c => c.Obs.Password = "brand-new-while-pending"));
        Assert.NotNull(AppConfig.SaveProblem);
        Assert.DoesNotContain("brand-new-while-pending", ConfigText);
    }

    [Fact]
    public void A_credential_typed_into_config_json_by_hand_is_moved_on_the_next_load()
    {
        WithEverySecret().Save();
        string text = ConfigText;
        string reference = AppConfig.Load().Obs.Password!;
        // Tray → "Edit config.json…": the file changes while Shoji runs, and the dashboard reloads it.
        File.WriteAllText(ConfigPath, text.Replace(reference, "typed-by-hand-into-the-file"));

        var loaded = AppConfig.Load();

        Assert.DoesNotContain("typed-by-hand-into-the-file", ConfigText);
        AssertReveals("typed-by-hand-into-the-file", loaded.Obs.Password);
        // The entry the file pointed at before the edit is of no more use.
        Assert.DoesNotContain(ObsPassword, Store.Items.Values);
    }

    [Fact]
    public void A_tile_deleted_from_config_json_by_hand_takes_its_token_with_it()
    {
        WithEverySecret().Save();
        var edited = AppConfig.Load();
        foreach (var page in edited.Pages)
            page.Modules.RemoveAll(m => m.Type == "homeassistant");
        // Written without Shoji's own save, as an editor would.
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(edited, LegacyJson));

        AppConfig.Load();

        Assert.DoesNotContain(HaToken, Store.Items.Values);
        Assert.Equal(AllSecrets.Length - 1, Store.Items.Count);
    }

    [Fact]
    public void The_same_token_on_two_tiles_becomes_one_entry()
    {
        var config = new AppConfig { LayoutVersion = AppConfig.CurrentLayoutVersion };
        config.Pages[0].Modules.Add(Tile("github", ("Repos", "owner/one"), ("Token", GitHubToken)));
        config.Pages[1].Modules.Add(Tile("github", ("Repos", "owner/two"), ("Token", GitHubToken)));
        WriteLegacyConfig(config);

        var loaded = AppConfig.Load();

        Assert.Single(Store.Items);
        var tiles = loaded.AllModules.Where(m => m.Type == "github").ToList();
        Assert.Equal(tiles[0].Opt("Token"), tiles[1].Opt("Token"));

        // Taken off one tile, the other still has it; taken off both, it is gone.
        AppConfig.Edit(c => c.AllModules.First(m => m.Type == "github").SetOpt("Token", null));
        Assert.Single(Store.Items);
        AppConfig.Edit(c => c.AllModules.Last(m => m.Type == "github").SetOpt("Token", null));
        Assert.Empty(Store.Items);
    }

    [Fact]
    public void Old_copies_of_the_settings_that_held_plain_text_are_removed()
    {
        WriteLegacyConfig();
        string invalid = Path.Combine(Folder, "config.invalid.json");
        string temp = ConfigPath + ".tmp";
        File.WriteAllText(invalid, ConfigText + " not json any more");
        File.WriteAllText(temp, ConfigText);
        File.SetLastWriteTimeUtc(temp, DateTime.UtcNow.AddHours(-1)); // a save that was cut off a while ago

        AppConfig.Load();

        Assert.False(File.Exists(invalid));
        Assert.False(File.Exists(temp));
        foreach (var file in Directory.GetFiles(Folder).Where(f => !f.EndsWith("log.txt", StringComparison.Ordinal)))
            AssertNoSecrets(File.ReadAllText(file), Path.GetFileName(file));
    }

    static void AssertContainsEverySecret(string text)
    {
        foreach (var secret in AllSecrets)
            Assert.Contains(JsonSerializer.Serialize(secret, LegacyJson).Trim('"'), text);
    }
}

/// <summary>Deleting: a cleared field, a removed tile or calendar, a reset, "Delete saved credentials", uninstall.</summary>
public sealed class DeletionTests : DataFolderTest
{
    [Fact]
    public void Clearing_a_field_removes_its_entry()
    {
        WithEverySecret().Save();

        AppConfig.Edit(c => c.Mqtt.Password = null);
        AppConfig.Edit(c => TileOf(c, "homeassistant").SetOpt("Token", null));

        Assert.DoesNotContain(MqttPassword, Store.Items.Values);
        Assert.DoesNotContain(HaToken, Store.Items.Values);
        Assert.Equal(AllSecrets.Length - 2, Store.Items.Count);
        Assert.Null(AppConfig.Load().Mqtt.Password);
    }

    [Fact]
    public void Removing_a_tile_or_a_calendar_removes_its_entry()
    {
        WithEverySecret().Save();

        AppConfig.Edit(c =>
        {
            foreach (var page in c.Pages)
                page.Modules.RemoveAll(m => m.Type is "github" or "webvalue");
            c.Calendars.Clear();
        });

        Assert.DoesNotContain(GitHubToken, Store.Items.Values);
        Assert.DoesNotContain(Header, Store.Items.Values);
        Assert.DoesNotContain(SharedCalendar, Store.Items.Values);
        Assert.Equal(AllSecrets.Length - 3, Store.Items.Count);
    }

    [Fact]
    public void A_new_phone_dashboard_key_replaces_the_old_entry()
    {
        WithEverySecret().Save();
        string newKey = WebServer.NewKey();

        AppConfig.Edit(c => c.Web.Key = newKey);

        Assert.DoesNotContain(WebKey, Store.Items.Values);
        Assert.Contains(newKey, Store.Items.Values);
        Assert.DoesNotContain(newKey, ConfigText);
        Assert.EndsWith("?key=" + newKey, WebServer.Url(AppConfig.Load().Web));
    }

    [Fact]
    public void Reset_everything_empties_the_store()
    {
        WithEverySecret().Save();

        new AppConfig { LayoutVersion = AppConfig.CurrentLayoutVersion }.Save(); // what Settings → Reset everything does

        Assert.Empty(Store.Items);
        Assert.Empty(Secrets.RefsIn(ConfigText));
    }

    [Fact]
    public void Delete_saved_credentials_empties_the_store_and_the_settings()
    {
        WriteLegacyConfig();
        AppConfig.Load();
        Store.Items["left-behind-by-a-crash"] = "an entry nothing points at";

        Assert.True(AppConfig.ForgetCredentials());

        Assert.Empty(Store.Items);
        Assert.Empty(Secrets.RefsIn(ConfigText));
        AssertNoSecrets(ConfigText, "config.json");
        var loaded = AppConfig.Load();
        Assert.Null(loaded.Mqtt.Password);
        Assert.Null(loaded.Obs.Password);
        Assert.Null(loaded.Web.Key);
        Assert.False(loaded.Web.Enabled);
        Assert.Empty(loaded.Calendars);
        Assert.Null(TileOf(loaded, "github").Opt("Token"));
        Assert.Equal("owner/repo", TileOf(loaded, "github").Opt("Repos")); // the tile itself stays
    }

    [Fact]
    public void Delete_saved_credentials_also_removes_plain_text_that_was_never_moved()
    {
        WriteLegacyConfig();
        Store.Unavailable = true;
        AppConfig.Load();
        Store.Unavailable = false;

        Assert.True(AppConfig.ForgetCredentials());

        AssertNoSecrets(ConfigText, "config.json");
        Assert.Empty(Store.Items);
    }

    [Fact]
    public void Uninstall_empties_the_store_and_kept_settings_then_ask_for_the_credentials_again()
    {
        WithEverySecret().Save();

        Secrets.DeleteAll(); // what "--uninstall" calls on both systems

        Assert.Empty(Store.Items);
        Restart();
        var kept = AppConfig.Load(); // a later reinstall with the settings kept
        Assert.False(Secrets.TryReveal(kept.Mqtt.Password, out var secret, out var problem));
        Assert.Null(secret);
        Assert.Contains("enter it again", problem);
        AssertNoSecrets(ConfigText, "config.json");
    }

    [Fact]
    public void Uninstall_reports_a_store_that_cannot_be_emptied()
    {
        WithEverySecret().Save();
        Store.Unavailable = true;

        Assert.Throws<SecretStoreException>(Secrets.DeleteAll);
    }
}

/// <summary>The layout saved before a setup (before-setup.json) is a copy of the pages: it must not hold tokens either.</summary>
public sealed class SetupBackupTests : DataFolderTest
{
    static SetupDef Setup(string id) => Setups.All.First(s => s.Id == id);

    SetupBackup Backup => JsonSerializer.Deserialize<SetupBackup>(File.ReadAllText(BackupPath))!;

    [Fact]
    public void The_saved_layout_holds_references_and_keeps_its_tokens_alive_until_brought_back()
    {
        WithEverySecret().Save();

        // "Gaming" has no Home Assistant, GitHub, Web value or Agenda tile: their tokens are only in the saved layout now.
        Assert.True(AppConfig.Edit(c => Setups.Apply(c, Setup("gaming"))));

        AssertNoSecrets(File.ReadAllText(BackupPath), "before-setup.json");
        Assert.DoesNotContain(AppConfig.Load().AllModules, m => m.Type == "homeassistant");
        Assert.Contains(HaToken, Store.Items.Values);
        Assert.Contains(GitHubToken, Store.Items.Values);

        Assert.True(AppConfig.Edit(c => Assert.True(Setups.Restore(c))));

        var restored = AppConfig.Load();
        AssertEverySecretReadable(restored);
        Assert.False(File.Exists(BackupPath));
    }

    [Fact]
    public void Trying_a_second_setup_keeps_the_copy_of_your_own_layout()
    {
        WithEverySecret().Save();
        AppConfig.Edit(c => Setups.Apply(c, Setup("gaming")));
        var saved = Backup.Saved;

        AppConfig.Edit(c => Setups.Apply(c, Setup("office")));

        Assert.Equal(saved, Backup.Saved);
        Assert.Contains(Backup.Pages.SelectMany(p => p.Modules), m => m.Type == "homeassistant");
        Assert.Contains(HaToken, Store.Items.Values);
    }

    [Fact]
    public void A_saved_layout_that_is_replaced_takes_its_tokens_with_it()
    {
        WithEverySecret().Save();
        AppConfig.Edit(c => Setups.Apply(c, Setup("gaming")));
        // The setup's pages are changed, so the next setup saves those instead of the original layout.
        AppConfig.Edit(c => c.Pages[0].Modules.Add(Tile("ping", ("Host", "9.9.9.9"))));

        AppConfig.Edit(c => Setups.Apply(c, Setup("office")));

        Assert.DoesNotContain(Backup.Pages.SelectMany(p => p.Modules), m => m.Type == "homeassistant");
        Assert.DoesNotContain(HaToken, Store.Items.Values);
        Assert.DoesNotContain(GitHubToken, Store.Items.Values);
        // What the settings themselves still use is untouched.
        Assert.Contains(MqttPassword, Store.Items.Values);
        Assert.Contains(ObsPassword, Store.Items.Values);
    }

    [Fact]
    public void A_saved_layout_from_an_older_version_is_moved_too_and_still_recognised()
    {
        // 1.22 – 1.23.0: the pages before the setup, and "Applied" as a second full copy of the pages after it.
        var before = WithEverySecret();
        var after = WithEverySecret();
        after.Pages[0].Modules.Add(Tile("ping", ("Host", "9.9.9.9")));
        File.WriteAllText(BackupPath, JsonSerializer.Serialize(new SetupBackup
        {
            Saved = new DateTime(2026, 11, 20, 8, 0, 0),
            Pages = before.Pages,
            Themed = false,
            Applied = JsonSerializer.Serialize(after.Pages),
        }, new JsonSerializerOptions { WriteIndented = true }));
        WriteLegacyConfig(after);

        AppConfig.Load();

        AssertNoSecrets(File.ReadAllText(BackupPath), "before-setup.json after the move");
        Assert.StartsWith("v2:", Backup.Applied);
        Assert.Contains("out of before-setup.json", LogText);
        foreach (var slot in Secrets.Slots(Backup.Pages))
            Assert.True(Secrets.TryReveal(slot.Get(), out _, out var problem), problem);

        // The pages are still as that setup left them, so another setup keeps the copy of the user's own layout.
        AppConfig.Edit(c => Setups.Apply(c, Setup("gaming")));
        Assert.Equal(new DateTime(2026, 11, 20, 8, 0, 0), Backup.Saved);
    }

    [Fact]
    public void With_the_store_unavailable_the_older_saved_layout_is_kept_and_moved_later()
    {
        var config = WithEverySecret();
        File.WriteAllText(BackupPath, JsonSerializer.Serialize(new SetupBackup { Saved = DateTime.Now, Pages = config.Pages, Themed = false }));
        WriteLegacyConfig(config);
        Store.Unavailable = true;

        AppConfig.Load();

        Assert.True(Setups.BackupPending);
        Assert.Contains(HaToken, File.ReadAllText(BackupPath)); // nothing lost
        Assert.Equal(4, Secrets.Slots(Backup.Pages).Count);

        Store.Unavailable = false;
        Restart();
        AppConfig.Load();

        Assert.False(Setups.BackupPending);
        AssertNoSecrets(File.ReadAllText(BackupPath), "before-setup.json after the move");
    }

    [Fact]
    public void Delete_saved_credentials_takes_them_out_of_the_saved_layout()
    {
        WithEverySecret().Save();
        AppConfig.Edit(c => Setups.Apply(c, Setup("gaming")));

        AppConfig.ForgetCredentials();

        Assert.Empty(Store.Items);
        Assert.Empty(Secrets.RefsIn(File.ReadAllText(BackupPath)));
        Assert.Contains(Backup.Pages.SelectMany(p => p.Modules), m => m.Type == "homeassistant"); // the layout itself stays
    }
}
