using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Storage;

namespace Cuebot.App.Platform;

/// <summary>
/// Keeps the secret-store key in the user's login Keychain, one item per data folder. macOS ties access to the app's
/// signature, which stays the same across releases, so updates read it without asking. A build without a Developer ID
/// signature (made from source) gets a new identity with every build and would ask each time, so it keeps new keys in
/// <see cref="FileKeyProtector"/>'s file. A key file left by an older Cuebot moves into the Keychain.
/// </summary>
internal sealed class MacKeychainKeyProtector(IKeychain keychain, bool signed, Action<string> warn) : ISecretKeyProtector
{
    private bool _usingFile;

    public string Name => _usingFile || !signed ? "key file" : "macOS Keychain";

    public byte[]? Load(string folder)
    {
        // While the file is there it is the key: the move into the Keychain deletes it only once the item reads back.
        var fileKey = FileKeyProtector.Instance.Load(folder);
        if (fileKey is not null)
        {
            if (signed) TryStore(folder, fileKey);
            return fileKey;
        }
        try
        {
            return keychain.Read(folder);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Not "no key": the item may be there behind a locked Keychain or a refused prompt.
            throw new SecretKeyUnavailableException($"the macOS Keychain did not give out its key: {ex.Message}", ex);
        }
    }

    public void Save(string folder, byte[] key)
    {
        if (!signed || !TryStore(folder, key)) FileKeyProtector.Instance.Save(folder, key);
    }

    private bool TryStore(string folder, byte[] key)
    {
        try
        {
            keychain.Write(folder, key);
            if (keychain.Read(folder) is not { } stored || !CryptographicOperations.FixedTimeEquals(stored, key))
                throw new InvalidOperationException("the key did not read back");
            FileKeyProtector.Delete(folder);
            _usingFile = false;
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!_usingFile) warn($"The macOS Keychain could not store the key for stored sign-ins ({ex.Message}); using a key file in the data folder instead.");
            _usingFile = true;
            return false;
        }
    }
}

/// <summary>The few Keychain calls <see cref="MacKeychainKeyProtector"/> needs; faked in tests.</summary>
internal interface IKeychain
{
    /// <summary>The key stored for a data folder; null when there is none. Throws when it cannot be read.</summary>
    byte[]? Read(string account);

    void Write(string account, byte[] key);
}

/// <summary>Generic-password items in the login Keychain, through the Security framework.</summary>
[SupportedOSPlatform("macos")]
internal sealed class MacKeychain(string service = MacKeychain.DefaultService) : IKeychain
{
    public const string DefaultService = "Cuebot stored sign-ins";

    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int Success = 0, ItemNotFound = -25300, DuplicateItem = -25299;
    private const uint Utf8 = 0x08000100;

    private static readonly nint SecurityHandle = NativeLibrary.Load(Security);
    private static readonly nint CoreHandle = NativeLibrary.Load(CoreFoundation);

    /// <summary>Whether this process carries a Developer ID signature (a Team ID), not an ad-hoc one or none.</summary>
    public static bool IsDeveloperSigned()
    {
        nint code = 0, staticCode = 0, info = 0;
        try
        {
            if (SecCodeCopySelf(0, out code) != Success || SecCodeCopyStaticCode(code, 0, out staticCode) != Success) return false;
            const uint signingInformation = 1 << 1;
            if (SecCodeCopySigningInformation(staticCode, signingInformation, out info) != Success) return false;
            return CFDictionaryGetValue(info, Constant(SecurityHandle, "kSecCodeInfoTeamIdentifier")) != 0;
        }
        finally
        {
            Release(info, staticCode, code);
        }
    }

    public byte[]? Read(string account)
    {
        using var query = new Query(service, account);
        query.Add("kSecReturnData", Constant(CoreHandle, "kCFBooleanTrue"));
        var status = SecItemCopyMatching(query.Handle, out var data);
        if (status == ItemNotFound) return null;
        Check(status);
        try
        {
            var bytes = new byte[(int)CFDataGetLength(data)];
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            Release(data);
        }
    }

    public void Write(string account, byte[] key)
    {
        var data = CFDataCreate(0, key, key.Length);
        try
        {
            using var item = new Query(service, account);
            item.Add("kSecValueData", data);
            var status = SecItemAdd(item.Handle, 0);
            if (status == DuplicateItem)
            {
                using var existing = new Query(service, account);
                using var change = new Query();
                change.Add("kSecValueData", data);
                status = SecItemUpdate(existing.Handle, change.Handle);
            }
            Check(status);
        }
        finally
        {
            Release(data);
        }
    }

    /// <summary>Removes the item (tests clean up after themselves).</summary>
    public void Delete(string account)
    {
        using var query = new Query(service, account);
        var status = SecItemDelete(query.Handle);
        if (status != ItemNotFound) Check(status);
    }

    private static void Check(int status)
    {
        if (status == Success) return;
        var text = SecCopyErrorMessageString(status, 0);
        try
        {
            throw new InvalidOperationException($"{ReadString(text)} (error {status})");
        }
        finally
        {
            Release(text);
        }
    }

    private static string ReadString(nint value)
    {
        if (value == 0) return "unknown Keychain error";
        var buffer = new byte[512];
        if (!CFStringGetCString(value, buffer, buffer.Length, Utf8)) return "unknown Keychain error";
        return Encoding.UTF8.GetString(buffer, 0, Array.IndexOf(buffer, (byte)0));
    }

    private static nint Constant(nint library, string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));

    private static void Release(params ReadOnlySpan<nint> values)
    {
        foreach (var value in values)
            if (value != 0) CFRelease(value);
    }

    /// <summary>A CFDictionary of Security attributes. Values it creates itself are released with it.</summary>
    private sealed class Query : IDisposable
    {
        public nint Handle { get; } = CFDictionaryCreateMutable(0, 0, NativeLibrary.GetExport(CoreHandle, "kCFTypeDictionaryKeyCallBacks"),
            NativeLibrary.GetExport(CoreHandle, "kCFTypeDictionaryValueCallBacks"));

        public Query()
        {
        }

        public Query(string service, string account)
        {
            Add("kSecClass", Constant(SecurityHandle, "kSecClassGenericPassword"));
            AddText("kSecAttrService", service);
            AddText("kSecAttrAccount", account);
        }

        public void Add(string key, nint value) => CFDictionarySetValue(Handle, Constant(SecurityHandle, key), value);

        private void AddText(string key, string text)
        {
            var value = CFStringCreateWithCString(0, Encoding.UTF8.GetBytes(text + "\0"), Utf8);
            Add(key, value);   // the dictionary keeps its own reference
            Release(value);
        }

        public void Dispose() => Release(Handle);
    }

    [DllImport(Security)] private static extern int SecItemCopyMatching(nint query, out nint result);
    [DllImport(Security)] private static extern int SecItemAdd(nint attributes, nint result);
    [DllImport(Security)] private static extern int SecItemUpdate(nint query, nint attributes);
    [DllImport(Security)] private static extern int SecItemDelete(nint query);
    [DllImport(Security)] private static extern nint SecCopyErrorMessageString(int status, nint reserved);
    [DllImport(Security)] private static extern int SecCodeCopySelf(uint flags, out nint self);
    [DllImport(Security)] private static extern int SecCodeCopyStaticCode(nint code, uint flags, out nint staticCode);
    [DllImport(Security)] private static extern int SecCodeCopySigningInformation(nint code, uint flags, out nint information);
    [DllImport(CoreFoundation)] private static extern nint CFDictionaryCreateMutable(nint allocator, nint capacity, nint keyCallBacks, nint valueCallBacks);
    [DllImport(CoreFoundation)] private static extern void CFDictionarySetValue(nint dictionary, nint key, nint value);
    [DllImport(CoreFoundation)] private static extern nint CFDictionaryGetValue(nint dictionary, nint key);
    [DllImport(CoreFoundation)] private static extern nint CFStringCreateWithCString(nint allocator, byte[] text, uint encoding);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)] private static extern bool CFStringGetCString(nint text, [Out] byte[] buffer, nint size, uint encoding);
    [DllImport(CoreFoundation)] private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetLength(nint data);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetBytePtr(nint data);
    [DllImport(CoreFoundation)] private static extern void CFRelease(nint value);
}
