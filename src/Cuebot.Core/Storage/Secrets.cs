using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;

namespace Cuebot.Core.Storage;

/// <summary>
/// Marks a string property of a settings class as a secret (token, key, password). Settings files hold only a
/// reference to it (<see cref="SecretJson.Prefix"/>); the value lives in the data folder's <see cref="SecretStore"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SecretAttribute : Attribute;

/// <summary>Keeps the key that encrypts a <see cref="SecretStore"/>.</summary>
public interface ISecretKeyProtector
{
    /// <summary>Shown in the log, e.g. "Windows data protection".</summary>
    string Name { get; }

    /// <summary>The stored key, or null when there is none yet. Throws when a key exists but cannot be read.</summary>
    byte[]? Load(string folder);

    void Save(string folder, byte[] key);
}

/// <summary>
/// A key exists but cannot be read right now (a locked or refused Keychain or keyring). The store is then left as it is,
/// so the sign-ins are back once the key can be read.
/// </summary>
public sealed class SecretKeyUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Keeps the key in <c>secrets.key</c> in the data folder: encrypted for the current Windows user (DPAPI) on Windows,
/// otherwise as plain bytes readable only by its owner. Either way it is never part of a backup. On Linux the app
/// prefers the desktop keyring and on macOS the Keychain, and uses this only where they are not available.
/// </summary>
public sealed class FileKeyProtector : ISecretKeyProtector
{
    public const string FileName = "secrets.key";

    public static FileKeyProtector Instance { get; } = new();

    public string Name => OperatingSystem.IsWindows() ? "Windows data protection" : "key file";

    public byte[]? Load(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path)) return null;
        var bytes = File.ReadAllBytes(path);
        return OperatingSystem.IsWindows()
            ? ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser)
            : bytes;
    }

    public void Save(string folder, byte[] key)
    {
        var path = Path.Combine(folder, FileName);
        var bytes = OperatingSystem.IsWindows() ? ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser) : key;
        var temp = path + ".tmp";
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllBytes(temp, bytes);
        }
        else
        {
            using var stream = new FileStream(temp, new FileStreamOptions
            {
                Mode = FileMode.Create, Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
            stream.Write(bytes);
        }
        File.Move(temp, path, overwrite: true);
    }

    public static void Delete(string folder) => File.Delete(Path.Combine(folder, FileName));
}

/// <summary>
/// The secrets of one data folder: <c>secrets.bin</c>, encrypted with AES-GCM under a key kept by an
/// <see cref="ISecretKeyProtector"/>. Settings files refer to entries by a random id, so a settings file restored from
/// a backup finds its secrets again on the same computer, while a copy on another computer (or a backup on Google
/// Drive) holds no secrets at all. Thread-safe.
/// </summary>
public sealed class SecretStore
{
    public const string FileName = "secrets.bin";
    private static readonly byte[] Magic = "CBS1"u8.ToArray();
    private static readonly ConcurrentDictionary<string, SecretStore> Stores = new(StringComparer.Ordinal);

    private readonly string _folder;
    private readonly ISecretKeyProtector _protector;
    private readonly object _gate = new();
    private Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _idsByFile = new(StringComparer.Ordinal);
    private byte[]? _key;
    private bool _loaded;
    private bool _locked;

    private SecretStore(string folder, ISecretKeyProtector protector)
    {
        _folder = folder;
        _protector = protector;
    }

    /// <summary>
    /// Picks the key protector for a data folder. The app points its own data folder at the desktop keyring on
    /// Linux and the Keychain on macOS; everything else (tests, other folders) uses <see cref="FileKeyProtector"/>.
    /// </summary>
    public static Func<string, ISecretKeyProtector> ProtectorFor { get; set; } = _ => FileKeyProtector.Instance;

    /// <summary>Problems worth logging (an unreadable store, a keyring that refused); set by the app.</summary>
    public static Action<string>? Warn { get; set; }

    public static SecretStore For(string folder)
    {
        var full = Path.GetFullPath(folder);
        return Stores.GetOrAdd(full, f => new SecretStore(f, ProtectorFor(f)));
    }

    /// <summary>
    /// Forgets the cached stores of <paramref name="root"/> and the folders inside it, as after a restart (tests).
    /// Only those: tests running at the same time keep theirs, so their ids are not lost halfway through.
    /// </summary>
    public static void ResetCache(string root)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        foreach (var folder in Stores.Keys)
        {
            var trimmed = Path.TrimEndingDirectorySeparator(folder);
            if (string.Equals(trimmed, full, StringComparison.Ordinal)
                || trimmed.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                Stores.TryRemove(folder, out _);
        }
    }

    public string ProtectorName => _protector.Name;

    /// <summary>The value for <paramref name="id"/>, remembering which file and position referred to it.</summary>
    public string? Get(string file, string pointer, string id)
    {
        lock (_gate)
        {
            EnsureLoaded();
            Ids(file)[pointer] = id;
            return _entries.TryGetValue(id, out var entry) ? entry.Value : null;
        }
    }

    /// <summary>
    /// The key exists but cannot be read right now: the stored secrets are out of reach until Cuebot starts again, so an
    /// empty secret says nothing about whether one is stored.
    /// </summary>
    public bool IsLocked
    {
        get
        {
            lock (_gate)
            {
                EnsureLoaded();
                return _locked;
            }
        }
    }

    /// <summary>
    /// Stores the secrets of one settings file and returns the id for each (null: no reference can be written). A secret
    /// keeps the id its object had, or, where the object was replaced, the id of its <see cref="SecretSlot.Fixed"/> place;
    /// secrets the file no longer has are removed. While the key cannot be read nothing is stored or removed, and only
    /// ids the file had already are returned: the stored secrets come back with the key.
    /// </summary>
    public IReadOnlyList<string?> Update(string file, IReadOnlyList<SecretSlot> slots)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var ids = Ids(file);
            var result = new string?[slots.Count];
            var used = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < slots.Count; i++)
            {
                if (slots[i].Id is not { } id || !IsUsable(slots[i], id)) continue;
                // Two entries with one reference (a file edited by hand) part as soon as their values do.
                if (used.TryAdd(id, slots[i].Value) || _locked || used[id] == slots[i].Value) result[i] = id;
            }
            for (var i = 0; i < slots.Count; i++)
                if (result[i] is null && slots[i].Fixed && ids.TryGetValue(slots[i].Pointer, out var id) && IsUsable(slots[i], id) && used.TryAdd(id, slots[i].Value))
                    result[i] = id;
            if (_locked) return result;

            var changed = false;
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                if (slot.Value.Length == 0) continue;
                if (result[i] is not { } id)
                {
                    id = result[i] = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
                    _entries[id] = new Entry(file, slot.Value);
                    changed = true;
                }
                else if (_entries[id].Value != slot.Value)
                {
                    _entries[id] = new Entry(file, slot.Value);
                    changed = true;
                }
            }
            ids.Clear();
            for (var i = 0; i < slots.Count; i++)
                if (result[i] is { } id) ids[slots[i].Pointer] = id;
            var keep = result.OfType<string>().ToHashSet(StringComparer.Ordinal);
            foreach (var stale in _entries.Where(e => e.Value.File == file && !keep.Contains(e.Key)).Select(e => e.Key).ToList())
            {
                _entries.Remove(stale);
                changed = true;
            }
            if (changed) Write();
            return result;

            bool IsUsable(SecretSlot slot, string id) =>
                _locked || (slot.Value.Length > 0 && _entries.TryGetValue(id, out var entry) && entry.File == file);
        }
    }

    /// <summary>
    /// Copies the secrets of one settings file (by file name) into another folder's store under the same ids, so a
    /// copy of that file in the other folder finds them. Returns how many were copied.
    /// </summary>
    public int CopyFileTo(string file, SecretStore target)
    {
        if (ReferenceEquals(this, target)) return 0;
        List<KeyValuePair<string, Entry>> copied;
        lock (_gate)
        {
            EnsureLoaded();
            copied = _entries.Where(e => e.Value.File == file).ToList();
        }
        if (copied.Count == 0) return 0;
        lock (target._gate)
        {
            target.EnsureLoaded();
            foreach (var (id, entry) in copied) target._entries[id] = entry;
            target.Write();
        }
        return copied.Count;
    }

    /// <summary>
    /// Copies the whole store and its key to another folder that has none, unless it cannot be read. The key goes first:
    /// a store there always has it.
    /// </summary>
    internal void CopyAllTo(string folder)
    {
        lock (_gate)
        {
            EnsureLoaded();
            var path = Path.Combine(_folder, FileName);
            if (_key is null || !File.Exists(path)) return;
            ProtectorFor(Path.GetFullPath(folder)).Save(folder, _key);
            var copy = Path.Combine(folder, FileName);
            File.Copy(path, copy + ".tmp", overwrite: true);
            File.Move(copy + ".tmp", copy, overwrite: true);
        }
    }

    /// <summary>Removes the secrets of every other settings file (and the store file when none are left).</summary>
    internal void KeepOnly(Func<string, bool> file)
    {
        lock (_gate)
        {
            EnsureLoaded();
            if (_locked || _entries.Count == 0) return;
            var gone = _entries.Where(e => !file(e.Value.File)).Select(e => e.Key).ToList();
            foreach (var id in gone) _entries.Remove(id);
            if (_entries.Count == 0) File.Delete(Path.Combine(_folder, FileName));
            else if (gone.Count > 0) Write();
        }
    }

    private Dictionary<string, string> Ids(string file)
    {
        if (!_idsByFile.TryGetValue(file, out var ids)) _idsByFile[file] = ids = new Dictionary<string, string>(StringComparer.Ordinal);
        return ids;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;
        var path = Path.Combine(_folder, FileName);
        if (!File.Exists(path)) return;
        try
        {
            _key = _protector.Load(_folder) ?? throw new CryptographicException("its key is missing");
            _entries = Decrypt(File.ReadAllBytes(path), _key);
        }
        catch (SecretKeyUnavailableException ex)
        {
            _key = null;
            _locked = true;
            Warn?.Invoke($"Stored sign-ins and keys cannot be read right now ({ex.Message}). They are kept: start Cuebot again once the key can be read. Sign-ins made until then last until Cuebot closes.");
        }
        catch (Exception ex)
        {
            // Keep the unreadable store for inspection; sign-ins it held must be repeated.
            _key = null;
            var keep = $"{path}.unreadable-{DateTime.Now:yyyyMMddHHmmss}";
            try { File.Move(path, keep); } catch (IOException) { }
            Warn?.Invoke($"Stored sign-ins and keys could not be read ({ex.Message}); sign in again. The old store was kept as {Path.GetFileName(keep)}.");
        }
    }

    private void Write()
    {
        if (_locked) return;
        if (_key is null)
        {
            if (_entries.Count == 0) return;
            _key = RandomNumberGenerator.GetBytes(32);
            _protector.Save(_folder, _key);
        }
        var path = Path.Combine(_folder, FileName);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, Encrypt(_entries, _key));
        File.Move(temp, path, overwrite: true);
    }

    private static byte[] Encrypt(Dictionary<string, Entry> entries, byte[] key)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(entries);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(key, tag.Length)) aes.Encrypt(nonce, plain, cipher, tag, Magic);
        CryptographicOperations.ZeroMemory(plain);
        return [.. Magic, .. nonce, .. tag, .. cipher];
    }

    private static Dictionary<string, Entry> Decrypt(byte[] data, byte[] key)
    {
        int nonceSize = AesGcm.NonceByteSizes.MaxSize, tagSize = AesGcm.TagByteSizes.MaxSize;
        if (data.Length < Magic.Length + nonceSize + tagSize || !data.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            throw new CryptographicException("not a Cuebot secret store");
        var nonce = data.AsSpan(Magic.Length, nonceSize);
        var tag = data.AsSpan(Magic.Length + nonceSize, tagSize);
        var cipher = data.AsSpan(Magic.Length + nonceSize + tagSize);
        var plain = new byte[cipher.Length];
        using (var aes = new AesGcm(key, tagSize)) aes.Decrypt(nonce, cipher, tag, plain, Magic);
        var entries = JsonSerializer.Deserialize<Dictionary<string, Entry>>(plain) ?? [];
        CryptographicOperations.ZeroMemory(plain);
        return new Dictionary<string, Entry>(entries, StringComparer.Ordinal);
    }

    private sealed record Entry(string File, string Value);
}

/// <summary>One secret of a settings file, as it is saved.</summary>
/// <param name="Pointer">Its position in the file.</param>
/// <param name="Value">Its value; empty when there is none, or it cannot be read.</param>
/// <param name="Id">The id the object that holds it is known by.</param>
/// <param name="Fixed">The position always means the same secret (no list entry, whose position says nothing about which it is).</param>
public sealed record SecretSlot(string Pointer, string Value, string? Id, bool Fixed);
