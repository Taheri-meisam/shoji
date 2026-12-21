using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shoji.Core;
using Xunit;

// The settings code keeps state per process (the data folder, the credential store, the last file read), so the
// tests take turns.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Shoji.Tests;

/// <summary>A credential store in memory that can be made to fail the ways a real one does.</summary>
public sealed class FakeStore : ISecretStore
{
    public readonly Dictionary<string, string> Items = new();

    /// <summary>Locked / not running: every call throws.</summary>
    public bool Unavailable;

    /// <summary>The store takes this many more secrets and then starts refusing (-1 = no limit).</summary>
    public int SetsBeforeFailing = -1;

    /// <summary>Accepts a secret without keeping it.</summary>
    public bool DropsWrites;

    public int Sets;

    public string Name => "the test store";

    void Check()
    {
        if (Unavailable)
            throw new SecretStoreException("the test store is locked");
    }

    public string? Get(string id)
    {
        Check();
        return Items.TryGetValue(id, out var secret) ? secret : null;
    }

    public void Set(string id, string secret)
    {
        Check();
        if (SetsBeforeFailing == 0)
            throw new SecretStoreException("the test store is full");
        if (SetsBeforeFailing > 0)
            SetsBeforeFailing--;
        Sets++;
        if (!DropsWrites)
            Items[id] = secret;
    }

    public void Delete(string id)
    {
        Check();
        Items.Remove(id);
    }

    public void DeleteAll()
    {
        Check();
        Items.Clear();
    }
}

/// <summary>Each test gets an empty data folder and an empty store, and starts like a fresh start of the app.</summary>
public abstract class DataFolderTest : IDisposable
{
    // Made-up credentials, each easy to find in a file.
    protected const string HaToken = "eyJhbGciOiJIUzI1NiJ9.home-assistant-token";
    protected const string GitHubToken = "ghp_GitHubTokenForTests0123456789";
    protected const string Header = "Authorization: Bearer web-value-header-secret";
    protected const string TileCalendars = "https://calendar.example.test/private-tile-AAAA/basic.ics, https://calendar.example.test/private-tile-BBBB/basic.ics";
    protected const string SharedCalendar = "https://calendar.example.test/private-shared-CCCC/basic.ics";
    protected const string MqttPassword = "mqtt-broker-pass word";
    protected const string ObsPassword = "obs-websocket-pässwörd";
    protected const string WebKey = "0123456789abcdef01234567";

    protected static readonly string[] AllSecrets =
        { HaToken, GitHubToken, Header, TileCalendars, SharedCalendar, MqttPassword, ObsPassword, WebKey };

    /// <summary>How 1.23.0 and earlier wrote config.json: everything, as it is.</summary>
    protected static readonly JsonSerializerOptions LegacyJson = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    protected readonly string Folder;
    protected FakeStore Store = new();

    protected DataFolderTest()
    {
        Folder = Path.Combine(Path.GetTempPath(), "shoji-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        AppPaths.DataFolderOverride = Folder;
        Secrets.Store = Store;
        AppConfig.ResetForTests();
    }

    public virtual void Dispose()
    {
        AppPaths.DataFolderOverride = null;
        AppConfig.ResetForTests();
        try { Directory.Delete(Folder, recursive: true); } catch (IOException) { /* a leftover in the temp folder */ }
    }

    /// <summary>The app is closed and started again: nothing remembered in memory, the store and the files as they are.</summary>
    protected void Restart()
    {
        AppConfig.ResetForTests();
        Secrets.Store = Secrets.Store; // empties the cache of secrets already read
    }

    protected static string ConfigPath => AppConfig.FilePath;
    protected string ConfigText => File.ReadAllText(ConfigPath);
    protected string BackupPath => Path.Combine(Folder, "before-setup.json");
    protected string LogText => File.Exists(Path.Combine(Folder, "log.txt")) ? File.ReadAllText(Path.Combine(Folder, "log.txt")) : "";

    protected static ModuleConfig Tile(string type, params (string Key, string Value)[] options) =>
        new() { Type = type, Options = options.ToDictionary(o => o.Key, o => o.Value) };

    /// <summary>Settings with a credential in every place that can hold one, as plain text (what an older version had in memory).</summary>
    protected static AppConfig WithEverySecret()
    {
        var c = new AppConfig { LayoutVersion = AppConfig.CurrentLayoutVersion };
        c.Pages[0].Modules.Add(Tile("homeassistant", ("Url", "http://homeassistant.local:8123"), ("Token", HaToken), ("Entities", "light.desk=Desk lamp")));
        c.Pages[0].Modules.Add(Tile("github", ("Repos", "owner/repo"), ("Token", GitHubToken)));
        c.Pages[1].Modules.Add(Tile("webvalue", ("Url", "https://api.example.test/v1/value"), ("Field", "data.value"), ("Header", Header)));
        c.Pages[1].Modules.Add(Tile("agenda", ("Calendars", TileCalendars), ("Days", "5")));
        c.Calendars.Add(new CalendarLink { Url = SharedCalendar, Name = "Work" });
        c.Mqtt = new MqttConfig { Enabled = true, Host = "broker.local", User = "shoji-user", Password = MqttPassword };
        c.Obs.Password = ObsPassword;
        c.Web = new WebConfig { Enabled = true, Key = WebKey };
        return c;
    }

    /// <summary>Writes config.json the way a version before 1.23.1 did: credentials in plain text.</summary>
    protected void WriteLegacyConfig(AppConfig? config = null)
    {
        config ??= WithEverySecret();
        var json = System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(config, LegacyJson))!;
        // Those versions also wrote the MQTT settings as one line, which held the password a second time.
        json["Mqtt"]!["Signature"] = config.Mqtt.Signature;
        File.WriteAllText(ConfigPath, json.ToJsonString(LegacyJson));
    }

    protected static ModuleConfig TileOf(AppConfig c, string type) => c.AllModules.First(m => m.Type == type);

    protected static void AssertNoSecrets(string text, string where)
    {
        foreach (var secret in AllSecrets)
        {
            Assert.False(text.Contains(secret, StringComparison.Ordinal), $"{where} contains a credential in plain text: {secret}");
            // Also as JSON writes it (non-ASCII and quotes escaped).
            string escaped = JsonSerializer.Serialize(secret).Trim('"');
            Assert.False(text.Contains(escaped, StringComparison.Ordinal), $"{where} contains a credential in plain text: {secret}");
        }
    }

    /// <summary>Every credential of <see cref="WithEverySecret"/> can be read back through its reference.</summary>
    protected static void AssertEverySecretReadable(AppConfig c)
    {
        AssertReveals(HaToken, TileOf(c, "homeassistant").Opt("Token"));
        AssertReveals(GitHubToken, TileOf(c, "github").Opt("Token"));
        AssertReveals(Header, TileOf(c, "webvalue").Opt("Header"));
        AssertReveals(TileCalendars, TileOf(c, "agenda").Opt("Calendars"));
        AssertReveals(SharedCalendar, c.Calendars.Single().Url);
        AssertReveals(MqttPassword, c.Mqtt.Password);
        AssertReveals(ObsPassword, c.Obs.Password);
        AssertReveals(WebKey, c.Web.Key);
    }

    protected static void AssertReveals(string expected, string? stored)
    {
        Assert.True(Secrets.IsRef(stored), $"expected a reference, found: {stored}");
        Assert.True(Secrets.TryReveal(stored, out var secret, out var problem), problem);
        Assert.Equal(expected, secret);
    }
}
