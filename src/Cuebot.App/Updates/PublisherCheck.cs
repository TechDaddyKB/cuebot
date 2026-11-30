using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Cuebot.App.Diagnostics;

namespace Cuebot.App.Updates;

/// <summary>
/// A second check beside the signed manifest: the new program carries the operating system's code signature of the same
/// publisher as the running one.
/// </summary>
public interface IPublisherCheck
{
    /// <summary>Why this install cannot update itself at all (the helper would refuse it), or null.</summary>
    Task<string?> ReasonNotAsync(InstallTarget target, CancellationToken ct) => Task.FromResult<string?>(null);

    /// <exception cref="UpdateTrustException">The new program is not signed by the same publisher.</exception>
    Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct);
}

public static class PublisherCheck
{
    public static IPublisherCheck ForThisSystem(IProcessRunner processes) =>
        OperatingSystem.IsWindows() ? new AuthenticodeCheck()
        : OperatingSystem.IsMacOS() ? new CodesignCheck(processes)
        : new NoPublisherCheck();   // Linux packages are not code signed

    private sealed class NoPublisherCheck : IPublisherCheck
    {
        public Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct) => Task.CompletedTask;
    }
}

/// <summary>The decision, apart from how signatures are read, so that it can be tested everywhere.</summary>
public static class PublisherRule
{
    /// <param name="running">The running program's publisher; null when it is not (validly) signed.</param>
    /// <param name="next">The new program's publisher; null when it is not (validly) signed.</param>
    /// <param name="allowUnsignedRunning">A Cuebot built without signing may update itself (Windows; on a Mac the permissions would be lost).</param>
    public static void Require(string? running, string? next, string what, bool allowUnsignedRunning)
    {
        if (running is null && allowUnsignedRunning) return;
        if (running is null) throw new UpdateTrustException("This Cuebot is not signed, so it cannot check the new one.");
        if (next is null) throw new UpdateTrustException($"The new {what} is not signed; nothing was installed.");
        if (!string.Equals(running, next, StringComparison.Ordinal)) throw new UpdateTrustException($"The new {what} is signed by someone else; nothing was installed.");
    }
}

/// <summary>macOS: the app's signature is whole, and its Team ID is the running app's.</summary>
public sealed class CodesignCheck(IProcessRunner processes) : IPublisherCheck
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    public async Task<string?> ReasonNotAsync(InstallTarget target, CancellationToken ct) =>
        await TeamIdAsync(target.Target, ct).ConfigureAwait(false) is null ? "This Cuebot.app is not signed by a developer team, so it cannot update itself." : null;

    public async Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct)
    {
        var verify = await processes.RunAsync("/usr/bin/codesign", ["--verify", "--deep", "--strict", stagedPath], Timeout, ct).ConfigureAwait(false);
        var next = verify.ExitCode == 0 ? await TeamIdAsync(stagedPath, ct).ConfigureAwait(false) : null;
        PublisherRule.Require(await TeamIdAsync(target.Target, ct).ConfigureAwait(false), next, "app", allowUnsignedRunning: false);
        var gatekeeper = await processes.RunAsync("/usr/sbin/spctl", ["-a", "-t", "exec", stagedPath], Timeout, ct).ConfigureAwait(false);
        if (gatekeeper.ExitCode != 0) throw new UpdateTrustException("macOS does not accept the new app's signature; nothing was installed.");
    }

    private async Task<string?> TeamIdAsync(string app, CancellationToken ct)
    {
        var result = await processes.RunAsync("/usr/bin/codesign", ["-dv", "--verbose=2", app], Timeout, ct).ConfigureAwait(false);
        return result.ExitCode == 0 ? ParseTeamId(result.Error + "\n" + result.Output) : null;
    }

    /// <summary>The TeamIdentifier line of <c>codesign -dv</c>; null for an ad-hoc signature ("not set").</summary>
    internal static string? ParseTeamId(string output)
    {
        const string key = "TeamIdentifier=";
        var line = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal));
        var id = line?[key.Length..].Trim();
        return string.IsNullOrEmpty(id) || id == "not set" ? null : id;
    }
}

/// <summary>What Windows says about a file's Authenticode signature.</summary>
/// <param name="Code">WinVerifyTrust's result; 0 is valid.</param>
/// <param name="Subject">The signer, of a valid signature.</param>
public readonly record struct AuthenticodeResult(int Code, string? Subject)
{
    /// <summary>TRUST_E_NOSIGNATURE: there is no signature at all, which is not the same as a broken or untrusted one.</summary>
    public const int NoSignature = unchecked((int)0x800B0100);

    public bool IsValid => Code == 0 && !string.IsNullOrEmpty(Subject);
}

/// <summary>
/// Windows: every program and library of Cuebot's own (CI signs exactly these) carries a valid Authenticode signature with the
/// running Cuebot.exe's subject. Only a running Cuebot without any signature, one built from source, skips the check.
/// </summary>
/// <param name="read">How a file's signature is read (tests); null asks Windows.</param>
public sealed class AuthenticodeCheck(Func<string, AuthenticodeResult>? read = null) : IPublisherCheck
{
    private readonly Func<string, AuthenticodeResult> _read = read ?? (OperatingSystem.IsWindows() ? Read : _ => new AuthenticodeResult(-1, null));

    public Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct) => Task.Run(() =>
    {
        var running = _read(target.LaunchFile);
        if (running.Code == AuthenticodeResult.NoSignature) return;
        if (!running.IsValid) throw new UpdateTrustException($"Windows could not check this Cuebot's own signature (0x{running.Code:X8}); nothing was installed.");
        var checkedFiles = 0;
        foreach (var file in OwnFiles(stagedPath))
        {
            ct.ThrowIfCancellationRequested();
            var next = _read(file);
            PublisherRule.Require(running.Subject, next.IsValid ? next.Subject : null, Path.GetFileName(file), allowUnsignedRunning: false);
            checkedFiles++;
        }
        foreach (var name in (string[])["Cuebot.exe", "cuebot-update.exe", "Cuebot.dll"])
            if (!File.Exists(Path.Combine(stagedPath, name))) throw new UpdateTrustException($"The new version has no {name}; nothing was installed.");
    }, ct);

    /// <summary>What the release build signs (.github/workflows/build.yml).</summary>
    internal static IEnumerable<string> OwnFiles(string folder)
    {
        bool IsOwn(string name) => name.Equals("cuebot-update.exe", StringComparison.OrdinalIgnoreCase)
            || (name.StartsWith("Cuebot", StringComparison.OrdinalIgnoreCase)
                && (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)));
        var ffmpeg = Path.Combine(folder, "ffmpeg");
        return Directory.EnumerateFiles(folder).Where(f => IsOwn(Path.GetFileName(f)))
            .Concat(Directory.Exists(ffmpeg) ? Directory.EnumerateFiles(ffmpeg).Where(f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) : []);
    }

    [SupportedOSPlatform("windows")]
    private static AuthenticodeResult Read(string file)
    {
        var code = Verify(file);
        if (code != 0) return new AuthenticodeResult(code, null);
        try
        {
#pragma warning disable SYSLIB0057 // X509CertificateLoader does not read a signed file's signer
            using var certificate = X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
            return new AuthenticodeResult(0, certificate.Subject);
        }
        catch (CryptographicException ex)
        {
            return new AuthenticodeResult(ex.HResult, null);
        }
    }

    // WinVerifyTrust with WINTRUST_ACTION_GENERIC_VERIFY_V2: no UI, the whole chain, no revocation download.
    [SupportedOSPlatform("windows")]
    private static int Verify(string file)
    {
        // A root certificate Windows has not needed before is only fetched without the cache-only flag.
        const int untrustedRoot = unchecked((int)0x800B0109), chaining = unchecked((int)0x800B010A);
        const uint cacheOnlyUrls = 0x1000, noRevocationCheck = 0x10;
        var code = Verify(file, cacheOnlyUrls);
        return code is untrustedRoot or chaining ? Verify(file, noRevocationCheck) : code;
    }

    [SupportedOSPlatform("windows")]
    private static int Verify(string file, uint providerFlags)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        var path = Marshal.StringToHGlobalUni(file);
        var info = Marshal.AllocHGlobal(Marshal.SizeOf<FileInfoNative>());
        try
        {
            Marshal.StructureToPtr(new FileInfoNative { Size = (uint)Marshal.SizeOf<FileInfoNative>(), FilePath = path }, info, fDeleteOld: false);
            var data = new TrustData
            {
                Size = (uint)Marshal.SizeOf<TrustData>(),
                UiChoice = 2,            // none
                UnionChoice = 1,         // a file
                FileInfo = info,
                StateAction = 1,         // verify
                ProviderFlags = providerFlags,
            };
            var result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            data.StateAction = 2;        // close
            _ = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            Marshal.FreeHGlobal(path);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfoNative
    {
        public uint Size;
        public IntPtr FilePath;
        public IntPtr File;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
}
