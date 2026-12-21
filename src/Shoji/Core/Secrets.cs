using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Shoji.Core;

/// <summary>The operating system's credential store could not do what was asked (not running, locked, refused).</summary>
public sealed class SecretStoreException : Exception
{
    public SecretStoreException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Where tokens, passwords and private links are kept: Windows Credential Manager on Windows, the keyring
/// (Secret Service: GNOME Keyring, KWallet) on Linux. Each entry is one secret under a random id.
/// Every method throws <see cref="SecretStoreException"/> when the store can't be used; nothing falls back to a file.
/// </summary>
public interface ISecretStore
{
    /// <summary>What the user knows it as ("Windows Credential Manager"), for messages.</summary>
    string Name { get; }

    /// <summary>The secret, or null when there is no entry with this id.</summary>
    string? Get(string id);

    void Set(string id, string secret);

    /// <summary>Removes the entry; no error when it isn't there.</summary>
    void Delete(string id);

    /// <summary>Removes every entry Shoji made for this user (uninstall, "Delete saved credentials").</summary>
    void DeleteAll();
}

/// <summary>One place in the settings that holds a credential: how to read it and how to replace it.</summary>
public sealed record SecretSlot(Func<string?> Get, Action<string?> Set);

/// <summary>
/// Credentials are not written to config.json. A settings field that holds one (see <see cref="Slots(AppConfig)"/>)
/// contains a reference, "@secret:" and a random id, and the secret itself is in the operating system's store
/// (<see cref="ISecretStore"/>). <see cref="AppConfig.Save"/> turns anything typed into such a field into a
/// reference before the file is written, and removes entries the file no longer points at; code that needs the
/// secret asks <see cref="TryReveal"/> at the moment it uses it.
/// </summary>
public static class Secrets
{
    public const string Prefix = "@secret:";
    const int IdLength = 32;

    static readonly Regex RefPattern = new("@secret:[0-9a-f]{32}", RegexOptions.CultureInvariant);
    static readonly object Gate = new();
    static readonly Dictionary<string, string> Cache = new(StringComparer.Ordinal);
    static ISecretStore? _store;

    /// <summary>The store for this system. Tests put their own here.</summary>
    public static ISecretStore Store
    {
        get
        {
            lock (Gate)
                return _store ??= OperatingSystem.IsWindows() ? new WindowsCredentialStore() : new SecretServiceStore();
        }
        set
        {
            lock (Gate)
            {
                _store = value;
                Cache.Clear();
            }
        }
    }

    /// <summary>
    /// Set while credentials from an older version are still in config.json as plain text because the store could
    /// not take them (the reason, for the user); null once they have moved. Shown at start and in Settings.
    /// </summary>
    public static string? PendingProblem { get; internal set; }

    /// <summary>True for "@secret:" followed by an id, the only thing a credential field holds in config.json.</summary>
    public static bool IsRef(string? value)
    {
        if (value == null || value.Length != Prefix.Length + IdLength || !value.StartsWith(Prefix, StringComparison.Ordinal))
            return false;
        for (int i = Prefix.Length; i < value.Length; i++)
            if (value[i] is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        return true;
    }

    /// <summary>True for a credential that is not protected yet: typed just now, or left by an older version.</summary>
    public static bool IsPlain(string? value) => !string.IsNullOrWhiteSpace(value) && !IsRef(value);

    /// <summary>
    /// Puts a secret into the store and returns the reference to keep in the settings. The entry is read back
    /// before the reference is handed out, so a store that silently drops it can't lose the secret.
    /// </summary>
    public static string Protect(string secret)
    {
        var store = Store;
        string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(IdLength / 2)).ToLowerInvariant();
        try
        {
            store.Set(id, secret);
            if (store.Get(id) != secret)
                throw new SecretStoreException(L.F("what was saved did not come back from {0}", store.Name));
        }
        catch (Exception ex)
        {
            try { store.Delete(id); } catch { /* nothing was stored, or it can't be reached at all */ }
            throw ex as SecretStoreException ?? new SecretStoreException(ex.Message, ex);
        }
        lock (Gate)
            Cache[id] = secret;
        return Prefix + id;
    }

    /// <summary>
    /// The secret behind a settings value. True with <paramref name="secret"/> null when nothing is set; true with
    /// the value itself when it is still plain text from an older version (it moves into the store as soon as that
    /// works). False, with a <paramref name="problem"/> to show, when the store can't be read or has lost the entry.
    /// </summary>
    public static bool TryReveal(string? stored, out string? secret, out string? problem)
    {
        secret = null;
        problem = null;
        if (string.IsNullOrWhiteSpace(stored))
            return true;
        if (!IsRef(stored))
        {
            secret = stored;
            return true;
        }
        string id = stored[Prefix.Length..];
        lock (Gate)
            if (Cache.TryGetValue(id, out secret))
                return true;
        var store = Store;
        try
        {
            secret = store.Get(id);
        }
        catch (Exception ex)
        {
            problem = L.F("Couldn't read it from {0}: {1}", store.Name, ex.Message);
            return false;
        }
        if (secret == null)
        {
            problem = L.F("It is no longer in {0}: enter it again in Settings", store.Name);
            return false;
        }
        lock (Gate)
            Cache[id] = secret;
        return true;
    }

    /// <summary>
    /// For a masked box in Settings: the secret to show, or nothing (and the reason added to the box's hint) when
    /// it can't be read. An untouched box saves nothing, so the reference stays as it is.
    /// </summary>
    public static string? ForEditing(string? stored, ref string hint)
    {
        if (TryReveal(stored, out var secret, out var problem))
            return secret;
        hint = $"{problem}. {hint}";
        return null;
    }

    /// <summary>Under a password box in Settings: where it is kept.</summary>
    public static string StoredHint => L.F("Kept in {0}, not in the settings file", Store.Name);

    /// <summary>The warning for the tray / a toast and Settings while <see cref="PendingProblem"/> is set; null otherwise.</summary>
    public static string? PendingNotice => PendingProblem is not { } problem ? null
        : L.F("Tokens and passwords saved by an earlier version are still in config.json as plain text: they could not be moved into {0} ({1}). Shoji tries again each time it starts.",
            Store.Name, problem);

    /// <summary>The secret, or null when there is none or it can't be read (use <see cref="TryReveal"/> to say why).</summary>
    public static string? Reveal(string? stored) => TryReveal(stored, out var secret, out _) ? secret : null;

    /// <summary>Removes the entry a reference points at. False (and logged) when the store couldn't do it.</summary>
    public static bool Forget(string reference)
    {
        if (!IsRef(reference))
            return true;
        string id = reference[Prefix.Length..];
        lock (Gate)
            Cache.Remove(id);
        try
        {
            Store.Delete(id);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"A saved credential could not be removed from {Store.Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Removes everything Shoji has in the store. Throws <see cref="SecretStoreException"/> when that fails.</summary>
    public static void DeleteAll()
    {
        lock (Gate)
            Cache.Clear();
        try
        {
            Store.DeleteAll();
        }
        catch (Exception ex) when (ex is not SecretStoreException)
        {
            throw new SecretStoreException(ex.Message, ex);
        }
    }

    /// <summary>Every reference in a piece of text (a settings file, whether it parses or not).</summary>
    public static HashSet<string> RefsIn(string? text)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(text))
            foreach (Match m in RefPattern.Matches(text))
                found.Add(m.Value);
        return found;
    }

    /// <summary>The files in the data folder that can point at a credential.</summary>
    static IEnumerable<string> ReferringFiles => new[]
    {
        AppConfig.FilePath,
        Path.Combine(AppConfig.Folder, "before-setup.json"),
        Path.Combine(AppConfig.Folder, "config.invalid.json"),
    };

    /// <summary>
    /// Removes the entries of <paramref name="dropped"/> references that no file in the data folder points at any
    /// more (a cleared field, a removed tile or calendar, a replaced key). One that the layout saved before a
    /// setup still uses is kept, so "Bring it back" brings the token back too.
    /// </summary>
    public static void Sweep(IEnumerable<string> dropped)
    {
        var candidates = dropped.Where(IsRef).ToHashSet(StringComparer.Ordinal);
        if (candidates.Count == 0)
            return;
        foreach (var file in ReferringFiles)
        {
            try
            {
                if (File.Exists(file))
                    candidates.ExceptWith(RefsIn(File.ReadAllText(file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Can't tell what that file still uses: keep everything rather than delete a credential in use.
                Log.Write($"Unused credentials were not removed, {Path.GetFileName(file)} could not be read: {ex.Message}");
                return;
            }
        }
        foreach (var reference in candidates)
            Forget(reference);
    }

    // ---------------------------------------------------------------- where credentials live in the settings

    /// <summary>
    /// Every credential field in the settings: the MQTT and OBS passwords, the phone dashboard key, calendar links,
    /// and the tile options the catalog marks as secret (Home Assistant and GitHub tokens, the Web value request
    /// header, an Agenda tile's own calendar links).
    /// </summary>
    public static List<SecretSlot> Slots(AppConfig config)
    {
        var slots = new List<SecretSlot>();
        if (config.Mqtt is { } mqtt)
            slots.Add(new SecretSlot(() => mqtt.Password, v => mqtt.Password = v));
        if (config.Obs is { } obs)
            slots.Add(new SecretSlot(() => obs.Password, v => obs.Password = v));
        if (config.Web is { } web)
            slots.Add(new SecretSlot(() => web.Key, v => web.Key = v));
        foreach (var calendar in config.Calendars ?? new List<CalendarLink>())
            if (calendar != null)
                slots.Add(new SecretSlot(() => calendar.Url, v => calendar.Url = v ?? ""));
        slots.AddRange(Slots(config.Pages));
        return slots;
    }

    /// <summary>The secret tile options on these pages (also used for the layout saved before a setup).</summary>
    public static List<SecretSlot> Slots(IEnumerable<PageConfig>? pages)
    {
        var slots = new List<SecretSlot>();
        foreach (var module in (pages ?? Enumerable.Empty<PageConfig>()).Where(p => p?.Modules != null).SelectMany(p => p.Modules))
        {
            if (module?.Options == null || string.IsNullOrWhiteSpace(module.Type))
                continue;
            var options = module.Options;
            foreach (var key in options.Keys.Where(k => IsSecretOption(module.Type, k)).ToList())
                slots.Add(new SecretSlot(
                    () => options.TryGetValue(key, out var v) ? v : null,
                    v =>
                    {
                        if (v == null)
                            options.Remove(key);
                        else
                            options[key] = v;
                    }));
        }
        return slots;
    }

    /// <summary>True for a tile option the catalog marks as secret ("Token" on a GitHub tile).</summary>
    public static bool IsSecretOption(string tileType, string optionKey) =>
        ModuleCatalog.Find(tileType)?.OptionList.Any(o => o.Kind == OptionKind.Secret && o.Key.Equals(optionKey, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>
    /// Replaces every plain-text credential in <paramref name="slots"/> by a reference, all or nothing: when the
    /// store refuses one, the ones already moved are taken out again and the fields are as they were. The same
    /// secret in two places shares one entry. Returns what was done, to undo it if the file can't be written.
    /// </summary>
    public static List<(SecretSlot Slot, string Plain, string Reference)> ProtectAll(IEnumerable<SecretSlot> slots)
    {
        var done = new List<(SecretSlot Slot, string Plain, string Reference)>();
        var made = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            foreach (var slot in slots)
            {
                string? plain = slot.Get();
                if (!IsPlain(plain))
                    continue;
                if (!made.TryGetValue(plain!, out var reference))
                    made[plain!] = reference = Protect(plain!);
                slot.Set(reference);
                done.Add((slot, plain!, reference));
            }
            return done;
        }
        catch
        {
            Undo(done);
            foreach (var reference in made.Values.Except(done.Select(d => d.Reference)))
                Forget(reference);
            throw;
        }
    }

    /// <summary>Puts the plain values back and removes the entries made for them (the file was not written).</summary>
    public static void Undo(List<(SecretSlot Slot, string Plain, string Reference)> done)
    {
        foreach (var (slot, plain, _) in done)
            slot.Set(plain);
        foreach (var reference in done.Select(d => d.Reference).Distinct())
            Forget(reference);
        done.Clear();
    }
}
