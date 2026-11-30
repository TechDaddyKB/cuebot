using System.Globalization;
using Cuebot.Update.Release;

// The update signing key and the files it signs (docs/CODE_SIGNING.md, "Update signing key"). A private key is only ever
// read from standard input and only ever written by "generate", to a new file. Nothing here prints one.
const string usage = """
    update-key generate --out <new file>      Makes a key pair: the private key goes to the file, the public key is printed.
    update-key public                         Prints the public key of the private key on standard input.
    update-key embedded                       Exit code 0 when the private key on standard input is one Cuebot accepts, 3 when not.

    update-key manifest --version <v> --dir <files> [--min-from <v>]
                                              Writes cuebot-release.json and SHA256SUMS for the files in the folder.
    update-key sign-release --dir <files>     Signs both with the private key on standard input.
    update-key release --index <file> --channel <c> --version <v> --rollout <n> [--skip-older]
    update-key rollout --index <file> --version <v> --rollout <n>
    update-key withdraw --index <file> --version <v> --reason <text> [--critical] [--fallback <v>]
    update-key undo-withdraw --index <file> --version <v>
    update-key packages --index <file> [--flatpak <v>|none] [--aur <v>|none]
                                              Change a channel index and sign it with the private key on standard input.
    update-key resign --dir <updates> --previous-key <public key>
                                              Signs both indexes and every release's list again after a key rotation.
    update-key verify-index --index <file> --channel <c>
    update-key verify-release --dir <files> --version <v>
                                              Check signatures with the public keys compiled into Cuebot (or --key <public key>).
    --previous-key <public key>               Any command: also accept what that key signed before a rotation.
    """;

try
{
    return Run(args);
}
catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException or IOException or UnauthorizedAccessException or UpdateTrustException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static int Run(string[] args)
{
    var verb = args.FirstOrDefault() ?? "";
    var now = DateTimeOffset.UtcNow;
    switch (verb)
    {
        case "generate":
        {
            var path = Path.GetFullPath(Option("--out"));
            var key = UpdateSignature.NewPrivateKey();
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = new StreamWriter(path, options)) file.Write(Convert.ToBase64String(key));
            PrintPublic(UpdateSignature.PublicKeyOf(key));
            Console.Error.WriteLine($"The private key is in {path}. Keep an offline copy, store it as the secret UPDATE_SIGNING_KEY, then delete the file.");
            return 0;
        }
        case "public":
            PrintPublic(UpdateSignature.PublicKeyOf(PrivateKey()));
            return 0;
        case "embedded":
            return IsEmbedded(PrivateKey()) ? 0 : 3;
        case "manifest":
        {
            var dir = Option("--dir");
            var files = Directory.GetFiles(dir).Where(f => !IsOwn(Path.GetFileName(f))).ToArray();
            if (files.Length == 0) throw new InvalidOperationException($"There are no files in {dir}.");
            var min = OptionOrNull("--min-from") is { Length: > 0 } m ? SemVersion.Parse(m) : null;
            var manifest = Path.Combine(dir, ReleaseManifest.FileName);
            File.WriteAllBytes(manifest, ReleaseBuilder.Manifest(Exact(Option("--version")), now, min, files));
            File.WriteAllBytes(Path.Combine(dir, ReleaseManifest.SumsFileName), ReleaseBuilder.Sums(files.Append(manifest)));
            Console.WriteLine($"Listed {files.Length} files.");
            return 0;
        }
        case "sign-release":
        {
            var dir = Option("--dir");
            var key = SigningKey();
            var content = File.ReadAllBytes(Path.Combine(dir, ReleaseManifest.FileName));
            var manifest = ReleaseManifest.Parse(content);
            var signature = UpdateSignature.Sign(key, UpdateSignature.ReleaseContext(manifest.Channel, manifest.Version.ToString()), content);
            ReleaseManifest.Verify([UpdateSignature.PublicKeyOf(key)], content, signature, manifest.Version);
            File.WriteAllText(Path.Combine(dir, ReleaseManifest.SignatureFileName), signature + "\n");
            var sums = File.ReadAllBytes(Path.Combine(dir, ReleaseManifest.SumsFileName));
            File.WriteAllText(Path.Combine(dir, ReleaseManifest.SumsSignatureFileName), UpdateSignature.Sign(key, UpdateSignature.SumsContext, sums) + "\n");
            Console.WriteLine($"Signed v{manifest.Version} with key {UpdateSignature.Fingerprint(UpdateSignature.PublicKeyOf(key))}.");
            return 0;
        }
        case "release":
        {
            var path = Option("--index");
            var channel = Option("--channel");
            if (!UpdateChannelNames.IsKnown(channel)) throw new ArgumentException($"There is no channel '{channel}'.");
            var old = Load(path);
            if (old is not null && old.Channel != channel) throw new InvalidOperationException($"{path} is the {old.Channel} channel's index.");
            var version = Exact(Option("--version"));
            if (old is not null && version < old.Latest && args.Contains("--skip-older"))
            {
                Console.WriteLine($"The {channel} channel is already at v{old.Latest}; nothing changed.");
                return 0;
            }
            return Save(path, ReleaseBuilder.Release(old, channel, version, Number("--rollout"), now));
        }
        case "rollout":
            return Save(Option("--index"), ReleaseBuilder.SetRollout(Required(), Exact(Option("--version")), Number("--rollout"), now));
        case "withdraw":
        {
            var fallback = OptionOrNull("--fallback") is { Length: > 0 } f ? Exact(f) : null;
            return Save(Option("--index"), ReleaseBuilder.Withdraw(Required(), Exact(Option("--version")), Option("--reason"), args.Contains("--critical"), fallback, now));
        }
        case "undo-withdraw":
            return Save(Option("--index"), ReleaseBuilder.UndoWithdraw(Required(), Exact(Option("--version")), now));
        case "packages":
        {
            var old = Required();
            var packages = new PackageVersions(Package("--flatpak", old.Packages.Flatpak), Package("--aur", old.Packages.Aur));
            if (packages == old.Packages)
            {
                Console.WriteLine("Nothing changed.");
                return 0;
            }
            return Save(Option("--index"), ReleaseBuilder.SetPackages(old, packages, now));
        }
        case "resign":
        {
            var dir = Option("--dir");
            var signing = SigningKey();
            // Everything is checked before anything is signed: only what was signed before is signed again.
            var indexes = new[] { UpdateChannelNames.Stable, UpdateChannelNames.Prerelease }.Select(c => Path.Combine(dir, ChannelIndex.FileNameOf(c)))
                .Where(File.Exists).Select(p => (Path: p, Index: Load(p)!)).ToArray();
            var lists = Directory.GetDirectories(dir, "v*").Select(f => Path.Combine(f, ReleaseManifest.FileName)).Where(File.Exists).Select(p =>
            {
                var content = File.ReadAllBytes(p);
                return (Path: p, Content: content, Manifest: ReleaseManifest.Verify(Readable(), content, File.ReadAllText(p + ".sig"), Exact(Path.GetFileName(Path.GetDirectoryName(p)!)[1..])));
            }).ToArray();
            foreach (var (path, index) in indexes) Save(path, ReleaseBuilder.Renew(index, now));
            foreach (var (path, content, manifest) in lists)
            {
                File.WriteAllText(path + ".sig", UpdateSignature.Sign(signing, UpdateSignature.ReleaseContext(manifest.Channel, manifest.Version.ToString()), content) + "\n");
                Console.WriteLine($"v{manifest.Version} signed again.");
            }
            return 0;
        }
        case "verify-index":
        {
            var path = Option("--index");
            var index = ChannelIndex.Verify(Keys(), File.ReadAllBytes(path), File.ReadAllText(path + ".sig"), Option("--channel"), 0);
            Console.WriteLine($"{index.Channel} {index.Serial}: v{index.Latest} at {index.Rollout} %");
            return 0;
        }
        case "verify-release":
        {
            var dir = Option("--dir");
            var manifest = ReleaseManifest.Verify(Keys(), File.ReadAllBytes(Path.Combine(dir, ReleaseManifest.FileName)),
                File.ReadAllText(Path.Combine(dir, ReleaseManifest.SignatureFileName)), Exact(Option("--version")));
            Console.WriteLine($"v{manifest.Version}: {manifest.Assets.Count} files");
            return 0;
        }
        default:
            Console.WriteLine(usage);
            return verb is "" or "help" or "--help" ? 0 : 2;
    }

    SemVersion? Package(string name, SemVersion? current) => OptionOrNull(name) switch
    {
        null or "" => current,
        "none" => null,
        var v => Exact(v),
    };

    string? OptionOrNull(string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    string Option(string name) => OptionOrNull(name) is { Length: > 0 } v ? v : throw new ArgumentException($"{verb} needs {name}.");

    int Number(string name) => int.TryParse(Option(name), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n <= 100
        ? n : throw new ArgumentException($"{name} is a whole number from 0 to 100.");

    ChannelIndex Required() => Load(Option("--index")) ?? throw new InvalidOperationException($"{Option("--index")} does not exist.");

    IReadOnlyList<byte[]> Keys()
    {
        var keys = OptionOrNull("--key") is { } k ? UpdateKeys.Parse(k) : UpdateKeys.BuiltIn;
        keys = [.. keys, .. PreviousKey()];
        return keys.Count > 0 ? keys : throw new InvalidOperationException("There is no valid public key to check with.");
    }

    // The key before a rotation, which this Cuebot no longer embeds: good for reading, never for signing.
    IReadOnlyList<byte[]> PreviousKey() => OptionOrNull("--previous-key") is not { Length: > 0 } k ? []
        : UpdateKeys.Parse(k) is { Count: 1 } parsed ? parsed : throw new ArgumentException("--previous-key is not a public key.");

    IReadOnlyList<byte[]> Readable() => [.. UpdateKeys.BuiltIn, UpdateSignature.PublicKeyOf(SigningKey()), .. PreviousKey()];

    // An index is only ever changed by whoever can verify it: a tampered one on the branch is not signed again.
    ChannelIndex? Load(string path)
    {
        if (!File.Exists(path)) return null;
        var content = File.ReadAllBytes(path);
        var index = ChannelIndex.Parse(content);
        return ChannelIndex.Verify(Readable(), content, File.ReadAllText(path + ".sig"), index.Channel, 0);
    }

    int Save(string path, ChannelIndex index)
    {
        var key = SigningKey();
        var content = ReleaseBuilder.Index(index);
        var signature = UpdateSignature.Sign(key, UpdateSignature.IndexContext(index.Channel), content);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, content);
        File.WriteAllText(path + ".sig", signature + "\n");
        Console.WriteLine($"{index.Channel} {index.Serial}: v{index.Latest} at {index.Rollout} %, withdrawn: {string.Join(", ", index.Withdrawn.Select(w => w.Version))}");
        return 0;
    }

    byte[] SigningKey()
    {
        var key = PrivateKey();
        if (!IsEmbedded(key) && !args.Contains("--unlisted-key"))
            throw new InvalidOperationException("This key is not one Cuebot accepts (src/Cuebot.Update.Release/UpdateKeys.cs).");
        return key;
    }
}

static SemVersion Exact(string text)
{
    var version = SemVersion.Parse(text);
    return version.ToString() == text ? version : throw new ArgumentException($"'{text}' is not a full version such as 1.2.0 (without v).");
}

static bool IsOwn(string name) => name is ReleaseManifest.FileName or ReleaseManifest.SignatureFileName or ReleaseManifest.SumsFileName or ReleaseManifest.SumsSignatureFileName;

static bool IsEmbedded(byte[] privateKey)
{
    var mine = UpdateSignature.PublicKeyOf(privateKey);
    return UpdateKeys.BuiltIn.Any(k => k.AsSpan().SequenceEqual(mine));
}

static void PrintPublic(byte[] key)
{
    Console.WriteLine(Convert.ToBase64String(key));
    Console.Error.WriteLine($"Fingerprint: {UpdateSignature.Fingerprint(key)}");
}

internal static partial class Program
{
    private static byte[]? _privateKey;

    /// <summary>The private key on standard input, read once. The error never repeats what was read.</summary>
    private static byte[] PrivateKey()
    {
        if (_privateKey is { } read) return read;
        byte[] key;
        try { key = Convert.FromBase64String(Console.In.ReadToEnd().Trim()); }
        catch (FormatException) { throw new FormatException("Standard input holds no private key."); }
        if (key.Length != UpdateSignature.PrivateKeyBytes) throw new FormatException("Standard input holds no private key.");
        return _privateKey = key;
    }
}
