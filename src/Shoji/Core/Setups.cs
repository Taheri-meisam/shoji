using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shoji.Sensors;

namespace Shoji.Core;

/// <summary>One page of a setup: its name and tiles, written like a layout preset ("fps:2", "clock:9!").</summary>
public sealed record SetupPage(string Name, string[] Tiles);

/// <summary>Four pages that go together for one kind of use. The theme stays whatever is chosen.</summary>
public sealed record SetupDef(string Id, string Name, string Description, SetupPage[] Pages);

/// <summary>The layout someone had before they applied a setup, kept in the data folder so it can be brought back.</summary>
public sealed class SetupBackup
{
    public DateTime Saved { get; set; }
    public List<PageConfig> Pages { get; set; } = new();
    public string? Theme { get; set; }
    public string? AccentColor { get; set; }
    public string? BackgroundColor { get; set; }
    public string? TileColor { get; set; }
    public bool DayNight { get; set; }
    /// <summary>True for backups from 1.20 / 1.21, whose setups also changed the theme: only those give the theme back.</summary>
    public bool Themed { get; set; } = true;
    /// <summary>
    /// A fingerprint of the pages as the setup left them ("v2:" and a hash, see <see cref="Setups.Fingerprint"/>):
    /// while they're untouched, trying another setup keeps this backup. Files from before 1.23.1 hold the pages
    /// themselves here; they are converted on the first start.
    /// </summary>
    public string? Applied { get; set; }
}

/// <summary>
/// Setups: ready-made dashboards of four pages each, for one kind of use (Settings → Appearance). Applying one
/// replaces the pages and leaves the theme alone, so any theme can be put on any setup; tiles keep their own settings
/// where the same kind of tile was already there (city, deck buttons, tokens), and the layout from before is saved
/// so it can be brought back.
/// </summary>
public static class Setups
{
    public static readonly IReadOnlyList<SetupDef> All = new SetupDef[]
    {
        new("everyday", "Everyday", "A bit of everything: the PC at a glance, your day, a control deck and the music", new SetupPage[]
        {
            new("Main", new[] { "clock:2", "cpu", "gpu", "memory", "power", "network", "status" }),
            new("Day", new[] { "clock:2", "weather", "calendar", "forecast:2", "agenda", "worldclock" }),
            new("Control", new[] { "deck:9", "mixer", "timer", "notifications" }),
            new("Music", new[] { "media:9!", "lyrics:9" }),
        }),
        new("gaming", "Gaming", "Frame rate and heat while you play, what happened afterwards, and a deck for the things you reach for", new SetupPage[]
        {
            new("Play", new[] { "fps:2", "cpu", "gpu", "temps", "power", "status", "ping" }),
            new("Session", new[] { "recap", "incidents:2", "network", "memory", "disks", "history:2" }),
            new("Control", new[] { "deck:9", "mixer", "media", "notifications" }),
            new("System", new[] { "taskmanager:2", "processes", "fans", "drivehealth", "system" }),
        }),
        new("developer", "Developer", "Tasks, agents and CI up front, the machine behind them, a focus page and a deck", new SetupPage[]
        {
            new("Code", new[] { "tasks:2", "incidents:2", "github", "aiusage", "cpu", "memory" }),
            new("System", new[] { "taskmanager:2", "gpu", "network", "disks", "temps" }),
            new("Focus", new[] { "timer", "agenda", "calendar", "media" }),
            new("Control", new[] { "deck:9", "mixer", "notifications", "websites" }),
        }),
        new("ai", "AI workstation", "Coding agents and local models: who is working and who is waiting for you, the graphics card under the models, what the work costs, and a focus page", new SetupPage[]
        {
            new("Agents", new[] { "tasks:2", "localmodels", "aiusage", "gpu", "cpu", "memory", "status" }),
            new("Models", new[] { "localmodels:2", "gpu", "temps", "history:2", "power", "memory" }),
            new("Usage", new[] { "aiusage:2?Cost", "incidents:2", "github", "network", "taskmanager:2" }),
            new("Focus", new[] { "timer", "agenda", "calendar", "media" }),
        }),
        new("stream", "Streamer", "Going live: deck, chat and mixer in reach, the stream's health, your alerts and the music", new SetupPage[]
        {
            new("Live", new[] { "deck:2", "twitch", "mixer", "media", "status" }),
            new("Health", new[] { "fps", "cpu", "gpu", "network", "temps", "incidents" }),
            new("Chat", new[] { "twitch:2", "notifications", "clock" }),
            new("Music", new[] { "media:9!", "lyrics:9" }),
        }),
        new("office", "Home office", "The working day: agenda, tasks and a focus timer, then the PC, a deck and the wider world", new SetupPage[]
        {
            new("Today", new[] { "clock:2", "weather", "timer", "agenda", "calendar", "tasks:2" }),
            new("PC", new[] { "cpu", "memory", "network", "battery", "processes:2", "disks" }),
            new("Control", new[] { "deck:9", "mixer", "notifications", "media" }),
            new("World", new[] { "worldclock", "weather", "forecast:2", "ticker:9" }),
        }),
        new("home", "Family home", "For a screen in the house: the day ahead, lights and electricity price, a photo frame and the music", new SetupPage[]
        {
            new("Home", new[] { "clock:2", "weather", "photos", "forecast:2", "agenda", "calendar" }),
            new("House", new[] { "homeassistant:2", "clock", "weather", "powerprice:2", "forecast:2" }),
            new("Frame", new[] { "photos:9", "clock?HideWeather", "weather", "media" }),
            new("Music", new[] { "media:9!", "lyrics:9" }),
        }),
        new("server", "Server & monitoring", "For a machine that works for a living: sites and drives, who is using what, the hardware and the network", new SetupPage[]
        {
            new("Watch", new[] { "websites:2", "ping", "network", "status", "drivehealth", "disks" }),
            new("Load", new[] { "taskmanager:2", "cpu", "memory", "temps", "history:2" }),
            new("Hardware", new[] { "cpu", "gpu", "memory", "power", "temps", "fans", "disks", "system" }),
            new("Events", new[] { "incidents:2", "tasks:2", "notifications:2", "processes", "clock" }),
        }),
        new("bedside", "Bedside & ambient", "Quiet pages for a screen you glance at: a big clock, a photo frame, the weather and the music", new SetupPage[]
        {
            new("Clock", new[] { "clock:9!", "weather", "agenda" }),
            new("Frame", new[] { "photos:9", "clock?HideWeather", "weather", "media" }),
            new("Weather", new[] { "weather", "forecast:2", "calendar", "worldclock:2" }),
            new("Music", new[] { "media:9!", "lyrics:9" }),
        }),
    };

    static string BackupPath => Path.Combine(AppConfig.Folder, "before-setup.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>Options a setup decides itself; everything else about a tile that was already there is kept.</summary>
    static readonly string[] Decided = { "Large", "HideWeather" };

    /// <summary>When the layout from before a setup was saved, or null when there is none to bring back.</summary>
    public static DateTime? BackupSaved => LoadBackup()?.Saved;

    static SetupBackup? LoadBackup()
    {
        try
        {
            return File.Exists(BackupPath) ? JsonSerializer.Deserialize<SetupBackup>(File.ReadAllText(BackupPath)) : null;
        }
        catch
        {
            return null;
        }
    }

    const string FingerprintPrefix = "v2:";

    /// <summary>
    /// What a set of pages looks like, without anything secret in it: a hash of the pages with their credential
    /// options left out. Changing a token doesn't change it; moving, adding or editing a tile does.
    /// </summary>
    internal static string Fingerprint(List<PageConfig> pages)
    {
        var copy = JsonSerializer.Deserialize<List<PageConfig>>(JsonSerializer.Serialize(pages)) ?? new List<PageConfig>();
        foreach (var slot in Secrets.Slots(copy))
            slot.Set(null);
        return FingerprintPrefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(copy))));
    }

    /// <summary>The fingerprint for what <see cref="SetupBackup.Applied"/> holds: as it is, or made from an older file's copy of the pages.</summary>
    static string? AppliedFingerprint(string? applied)
    {
        if (applied == null || applied.StartsWith(FingerprintPrefix, StringComparison.Ordinal))
            return applied;
        try
        {
            return JsonSerializer.Deserialize<List<PageConfig>>(applied) is { } pages ? Fingerprint(pages) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string? ReadBackupText()
    {
        try
        {
            return File.Exists(BackupPath) ? File.ReadAllText(BackupPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>True while before-setup.json still holds credentials in plain text that the system's store refused.</summary>
    public static bool BackupPending { get; private set; }

    /// <summary>
    /// The layout saved before a setup is a copy of the pages, tile tokens included. Files written before 1.23.1
    /// hold them as plain text: they go into the system's store and the file keeps references, like config.json.
    /// When the store refuses, the file stays as it is (nothing is lost) and it is tried again later.
    /// </summary>
    public static void ProtectBackup()
    {
        BackupPending = false;
        try
        {
            if (ReadBackupText() is not { } text || JsonSerializer.Deserialize<SetupBackup>(text) is not { } backup)
                return;
            bool oldApplied = backup.Applied != null && !backup.Applied.StartsWith(FingerprintPrefix, StringComparison.Ordinal);
            var plain = Secrets.Slots(backup.Pages).Where(s => Secrets.IsPlain(s.Get())).ToList();
            if (plain.Count == 0 && !oldApplied)
                return;
            var done = new List<(SecretSlot Slot, string Plain, string Reference)>();
            try
            {
                done = Secrets.ProtectAll(plain);
            }
            catch (SecretStoreException ex)
            {
                BackupPending = true;
                Secrets.PendingProblem ??= ex.Message;
                Log.Write($"The layout saved before a setup still holds credentials as plain text: they could not be moved into {Secrets.Store.Name} ({ex.Message}).");
            }
            // The older "Applied" was a second copy of the pages, tokens and all; a fingerprint needs no store.
            backup.Applied = AppliedFingerprint(backup.Applied);
            try
            {
                AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, Json));
            }
            catch
            {
                Secrets.Undo(done);
                BackupPending = true;
                throw;
            }
            if (done.Count > 0)
                Log.Write($"Moved {done.Count} saved credential(s) out of before-setup.json into {Secrets.Store.Name}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"The layout saved before a setup could not be checked for credentials: {ex.Message}");
        }
    }

    /// <summary>"Delete saved credentials": the saved layout forgets its tiles' tokens too (the store is emptied by the caller).</summary>
    public static void ForgetBackupSecrets()
    {
        try
        {
            if (ReadBackupText() is not { } text || JsonSerializer.Deserialize<SetupBackup>(text) is not { } backup)
                return;
            foreach (var slot in Secrets.Slots(backup.Pages))
                slot.Set(null);
            backup.Applied = AppliedFingerprint(backup.Applied);
            AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, Json));
            BackupPending = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write($"Credentials could not be taken out of the layout saved before a setup: {ex.Message}");
        }
    }

    /// <summary>
    /// Replaces the pages with the setup's (the theme stays). Throws when the layout from before can't be saved (then
    /// nothing is changed).
    /// </summary>
    public static void Apply(AppConfig config, SetupDef setup)
    {
        // Trying one setup after another keeps the copy of your own layout, not of the setup in between.
        string? previous = ReadBackupText();
        var backup = LoadBackup();
        if (backup?.Applied == null || AppliedFingerprint(backup.Applied) != Fingerprint(config.Pages))
            backup = new SetupBackup
            {
                Saved = DateTime.Now,
                Pages = JsonSerializer.Deserialize<List<PageConfig>>(JsonSerializer.Serialize(config.Pages))!,
                Themed = false,
            };
        backup.Applied = AppliedFingerprint(backup.Applied);
        string written = JsonSerializer.Serialize(backup, Json);
        AtomicFile.WriteAllText(BackupPath, written);
        // A saved layout that was replaced just now: what only it pointed at in the system's store goes too.
        var dropped = Secrets.RefsIn(previous);
        dropped.ExceptWith(Secrets.RefsIn(written));
        Secrets.Sweep(dropped);
        // Credentials are references here, like in config.json. Only where an older version's plain text could not
        // be moved yet (the store refused) can the copy hold some; that is moved as soon as the store works.
        if (Secrets.Slots(backup.Pages).Any(s => Secrets.IsPlain(s.Get())))
            BackupPending = true;

        // Tiles of a kind that was already somewhere keep what was set on them, except their style: with a setup the
        // gauges follow whichever theme is picked next.
        var had = config.Pages.SelectMany(p => p.Modules).ToList();
        var pages = new List<PageConfig>();
        foreach (var page in setup.Pages)
        {
            var modules = new List<ModuleConfig>();
            foreach (var fresh in ModuleCatalog.Tiles(page.Tiles))
            {
                var m = had.FirstOrDefault(x => x.Type.Equals(fresh.Type, StringComparison.OrdinalIgnoreCase));
                if (m == null)
                {
                    modules.Add(fresh);
                    continue;
                }
                had.Remove(m);
                m.Enabled = true;
                m.Span = fresh.Span;
                m.SetOpt("Style", null);
                foreach (var key in Decided)
                    m.SetOpt(key, fresh.OptBool(key) ? "true" : null);
                modules.Add(m);
            }
            pages.Add(new PageConfig { Name = L.T(page.Name), Modules = modules });
        }
        config.Pages = pages;
        config.Normalize();

        backup.Applied = Fingerprint(config.Pages);
        AtomicFile.WriteAllText(BackupPath, JsonSerializer.Serialize(backup, Json));
    }

    /// <summary>
    /// Brings back the pages from before the first setup. The theme is left as it is now (a setup doesn't change it;
    /// backups written by 1.20 / 1.21, whose setups did, still give their theme and colours back).
    /// </summary>
    public static bool Restore(AppConfig config)
    {
        var backup = LoadBackup();
        if (backup == null || backup.Pages.Count == 0)
            return false;
        config.Pages = backup.Pages;
        if (backup.Themed)
        {
            if (backup.Theme != null)
                config.Theme = backup.Theme;
            config.AccentColor = backup.AccentColor;
            config.BackgroundColor = backup.BackgroundColor;
            config.TileColor = backup.TileColor;
            config.DayNight.Enabled = backup.DayNight;
        }
        config.Normalize();
        try
        {
            File.Delete(BackupPath);
        }
        catch (Exception ex)
        {
            Log.Write($"The saved layout couldn't be removed: {ex.Message}");
        }
        return true;
    }
}
