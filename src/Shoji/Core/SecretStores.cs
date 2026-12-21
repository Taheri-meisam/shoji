using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace Shoji.Core;

/// <summary>
/// Windows Credential Manager (Control Panel → Credential Manager → Windows Credentials): one generic credential
/// per secret, named "Shoji:" and its id. Windows encrypts them with the signed-in user's key (DPAPI); they stay on
/// this PC and can be seen and deleted there.
/// </summary>
public sealed class WindowsCredentialStore : ISecretStore
{
    const uint TypeGeneric = 1, PersistLocalMachine = 2;
    const int ErrorNotFound = 1168;
    /// <summary>Windows can list a generic credential's name with this in front (it is how "cmdkey /list" shows them).</summary>
    const string LegacyGenericPrefix = "LegacyGeneric:target=";
    /// <summary>CRED_MAX_CREDENTIAL_BLOB_SIZE.</summary>
    const int MaxBytes = 5 * 512;

    readonly string _prefix;

    /// <param name="prefix">Start of the credential names; tests use their own so they never touch real entries.</param>
    public WindowsCredentialStore(string prefix = "Shoji:") => _prefix = prefix;

    public string Name => "Windows Credential Manager";

    [StructLayout(LayoutKind.Sequential)]
    struct Credential
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint BlobSize;
        public IntPtr Blob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredWriteW(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredDeleteW(string target, uint type, uint flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CredEnumerateW(string? filter, uint flags, out uint count, out IntPtr credentials);

    [DllImport("advapi32.dll")]
    static extern void CredFree(IntPtr buffer);

    static SecretStoreException Failed(int error) => new(new Win32Exception(error).Message);

    public string? Get(string id)
    {
        if (!CredReadW(_prefix + id, TypeGeneric, 0, out IntPtr pointer))
        {
            int error = Marshal.GetLastWin32Error();
            return error == ErrorNotFound ? null : throw Failed(error);
        }
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            var bytes = new byte[credential.BlobSize];
            if (bytes.Length > 0)
                Marshal.Copy(credential.Blob, bytes, 0, bytes.Length);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Set(string id, string secret)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length > MaxBytes)
            throw new SecretStoreException(L.F("it is too long ({0} bytes; Windows Credential Manager holds at most {1})", bytes.Length, MaxBytes));
        IntPtr target = Marshal.StringToCoTaskMemUni(_prefix + id);
        IntPtr comment = Marshal.StringToCoTaskMemUni("A token, password or private link saved in Shoji's settings.");
        IntPtr user = Marshal.StringToCoTaskMemUni("Shoji");
        IntPtr blob = Marshal.AllocCoTaskMem(Math.Max(1, bytes.Length));
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var credential = new Credential
            {
                Type = TypeGeneric,
                TargetName = target,
                Comment = comment,
                BlobSize = (uint)bytes.Length,
                Blob = blob,
                Persist = PersistLocalMachine,
                UserName = user,
            };
            if (!CredWriteW(ref credential, 0))
                throw Failed(Marshal.GetLastWin32Error());
        }
        finally
        {
            // Don't leave the secret in freed memory.
            for (int i = 0; i < bytes.Length; i++)
                Marshal.WriteByte(blob, i, 0);
            Array.Clear(bytes);
            Marshal.FreeCoTaskMem(blob);
            Marshal.FreeCoTaskMem(target);
            Marshal.FreeCoTaskMem(comment);
            Marshal.FreeCoTaskMem(user);
        }
    }

    public void Delete(string id)
    {
        if (!CredDeleteW(_prefix + id, TypeGeneric, 0))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != ErrorNotFound)
                throw Failed(error);
        }
    }

    public void DeleteAll()
    {
        if (!CredEnumerateW(_prefix + "*", 0, out uint count, out IntPtr list))
        {
            int error = Marshal.GetLastWin32Error();
            if (error == ErrorNotFound)
                return;
            throw Failed(error);
        }
        var names = new List<string>();
        try
        {
            for (int i = 0; i < count; i++)
            {
                var credential = Marshal.PtrToStructure<Credential>(Marshal.ReadIntPtr(list, i * IntPtr.Size));
                if (credential.Type != TypeGeneric || Marshal.PtrToStringUni(credential.TargetName) is not { } name)
                    continue;
                if (name.StartsWith(LegacyGenericPrefix, StringComparison.OrdinalIgnoreCase))
                    name = name[LegacyGenericPrefix.Length..];
                // The filter already asked for these only; checked again so nothing of another program is ever deleted.
                if (name.StartsWith(_prefix, StringComparison.OrdinalIgnoreCase))
                    names.Add(name);
            }
        }
        finally
        {
            CredFree(list);
        }
        int lastError = 0;
        foreach (var name in names)
            if (!CredDeleteW(name, TypeGeneric, 0) && Marshal.GetLastWin32Error() is var error && error != ErrorNotFound)
                lastError = error;
        if (lastError != 0)
            throw Failed(lastError);
    }
}

/// <summary>
/// The desktop's keyring on Linux, through the Secret Service (GNOME Keyring, KWallet, KeePassXC) with libsecret:
/// one item per secret in the default keyring, which the desktop encrypts with the login password. They show in
/// "Passwords and Keys" (Seahorse) or KWalletManager and can be deleted there.
/// </summary>
public sealed class SecretServiceStore : ISecretStore
{
    const string LibSecret = "libsecret-1.so.0", GLib = "libglib-2.0.so.0";
    const string SchemaName = "io.github.taheri_meisam.Shoji";

    readonly string _application;
    static readonly object Gate = new();
    static IntPtr _schema, _strHash, _strEqual;

    /// <param name="application">The "application" attribute of the items; tests use their own so they never touch real entries.</param>
    public SecretServiceStore(string application = "shoji") => _application = application;

    public string Name => L.T("the system keyring");

    [DllImport(LibSecret)]
    static extern int secret_password_storev_sync(IntPtr schema, IntPtr attributes, IntPtr collection, IntPtr label, IntPtr password, IntPtr cancellable, out IntPtr error);

    [DllImport(LibSecret)]
    static extern IntPtr secret_password_lookupv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

    [DllImport(LibSecret)]
    static extern int secret_password_clearv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

    [DllImport(LibSecret)]
    static extern void secret_password_free(IntPtr password);

    [DllImport(GLib)]
    static extern IntPtr g_hash_table_new(IntPtr hash, IntPtr equal);

    [DllImport(GLib)]
    static extern int g_hash_table_insert(IntPtr table, IntPtr key, IntPtr value);

    [DllImport(GLib)]
    static extern void g_hash_table_unref(IntPtr table);

    [DllImport(GLib)]
    static extern void g_error_free(IntPtr error);

    /// <summary>
    /// The SecretSchema (name, flags, up to 32 { name, type } attributes, reserved fields), built once and kept:
    /// two text attributes, "application" and "id".
    /// </summary>
    static void Prepare()
    {
        lock (Gate)
        {
            if (_schema != IntPtr.Zero)
                return;
            IntPtr glib = NativeLibrary.Load(GLib);
            _strHash = NativeLibrary.GetExport(glib, "g_str_hash");
            _strEqual = NativeLibrary.GetExport(glib, "g_str_equal");

            int pointer = IntPtr.Size;
            int attribute = Align(pointer + sizeof(int), pointer); // { const char* name; int type; }
            int first = Align(pointer + sizeof(int), pointer);     // after { const char* name; int flags; }
            int size = first + 32 * attribute + Align(sizeof(int), pointer) + 8 * pointer;
            IntPtr schema = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++)
                Marshal.WriteByte(schema, i, 0);
            Marshal.WriteIntPtr(schema, 0, Marshal.StringToCoTaskMemUTF8(SchemaName));
            // flags = SECRET_SCHEMA_NONE (0); attribute type SECRET_SCHEMA_ATTRIBUTE_STRING is 0 too.
            Marshal.WriteIntPtr(schema, first, Marshal.StringToCoTaskMemUTF8("application"));
            Marshal.WriteIntPtr(schema, first + attribute, Marshal.StringToCoTaskMemUTF8("id"));
            _schema = schema;
        }
    }

    static int Align(int value, int to) => (value + to - 1) / to * to;

    /// <summary>Runs a libsecret call with the attributes as a GHashTable, and turns its GError into an exception.</summary>
    T Call<T>(string? id, Func<IntPtr, T> call)
    {
        var strings = new List<IntPtr>();
        IntPtr Text(string s)
        {
            IntPtr p = Marshal.StringToCoTaskMemUTF8(s);
            strings.Add(p);
            return p;
        }

        IntPtr table = IntPtr.Zero;
        try
        {
            Prepare();
            table = g_hash_table_new(_strHash, _strEqual);
            g_hash_table_insert(table, Text("application"), Text(_application));
            if (id != null)
                g_hash_table_insert(table, Text("id"), Text(id));
            return call(table);
        }
        catch (DllNotFoundException ex)
        {
            throw new SecretStoreException(L.T("libsecret is not installed (package libsecret-1-0), so there is no keyring to keep it in"), ex);
        }
        catch (EntryPointNotFoundException ex)
        {
            throw new SecretStoreException(L.T("this system's libsecret is too old"), ex);
        }
        finally
        {
            if (table != IntPtr.Zero)
                g_hash_table_unref(table);
            foreach (var p in strings)
                Marshal.FreeCoTaskMem(p);
        }
    }

    static void Check(IntPtr error)
    {
        if (error == IntPtr.Zero)
            return;
        // GError: { guint32 domain; gint code; gchar* message; }
        string message = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(error, 8)) ?? "unknown error";
        g_error_free(error);
        throw new SecretStoreException(L.F("no keyring answered (GNOME Keyring, KWallet or another Secret Service has to be running and unlocked): {0}", message));
    }

    public string? Get(string id) => Call(id, table =>
    {
        IntPtr password = secret_password_lookupv_sync(_schema, table, IntPtr.Zero, out IntPtr error);
        Check(error);
        if (password == IntPtr.Zero)
            return null;
        try
        {
            return Marshal.PtrToStringUTF8(password);
        }
        finally
        {
            secret_password_free(password);
        }
    });

    public void Set(string id, string secret) => Call(id, table =>
    {
        IntPtr label = Marshal.StringToCoTaskMemUTF8("Shoji: a saved token, password or private link");
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        IntPtr password = Marshal.AllocCoTaskMem(bytes.Length + 1);
        try
        {
            Marshal.Copy(bytes, 0, password, bytes.Length);
            Marshal.WriteByte(password, bytes.Length, 0);
            // collection = null: the default keyring (the login keyring on most desktops).
            int ok = secret_password_storev_sync(_schema, table, IntPtr.Zero, label, password, IntPtr.Zero, out IntPtr error);
            Check(error);
            if (ok == 0)
                throw new SecretStoreException(L.T("the keyring did not take it"));
            return true;
        }
        finally
        {
            // Don't leave the secret in freed memory.
            for (int i = 0; i < bytes.Length; i++)
                Marshal.WriteByte(password, i, 0);
            Array.Clear(bytes);
            Marshal.FreeCoTaskMem(password);
            Marshal.FreeCoTaskMem(label);
        }
    });

    public void Delete(string id) => Clear(id);

    /// <summary>Without an id the attributes match every item of this application.</summary>
    public void DeleteAll() => Clear(null);

    void Clear(string? id) => Call(id, table =>
    {
        secret_password_clearv_sync(_schema, table, IntPtr.Zero, out IntPtr error);
        Check(error);
        return true;
    });
}
