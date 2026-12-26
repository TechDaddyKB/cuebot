using System.Diagnostics;
using Cuebot.App.Updates;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd.Tests;

/// <summary>The scripts and tool of the release workflows, on made-up files with throwaway keys.</summary>
public sealed class ReleaseScriptTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cbr-").FullName;
    private static readonly string Repo = FindRepo();

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string FindRepo()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Cuebot.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    /// <summary>Software centers show the metainfo file's newest release as Cuebot's version.</summary>
    [Fact]
    public void The_metainfo_file_names_this_version_first()
    {
        var version = System.Xml.Linq.XDocument.Load(Path.Combine(Repo, "Directory.Build.props")).Descendants("Version").Single(v => v.Attribute("Condition") is null).Value;
        var releases = System.Xml.Linq.XDocument.Load(Path.Combine(Repo, "packaging", "linux", "io.github.cuebot.Cuebot.metainfo.xml")).Descendants("release");
        Assert.Equal(version, releases.First().Attribute("version")!.Value);
    }

    private static string Tool => Path.Combine(AppContext.BaseDirectory, "update-key.dll");

    private (int Code, string Output) Run(string file, string[] args, string? input = null, (string, string)[]? env = null)
    {
        var info = new ProcessStartInfo(file) { WorkingDirectory = _dir, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        foreach (var (name, value) in env ?? []) info.Environment[name] = value;
        using var process = Process.Start(info)!;
        process.StandardInput.Write(input ?? "");
        process.StandardInput.Close();
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    private (int Code, string Output) Key(byte[] key, params string[] args) => Run("dotnet", [Tool, .. args], Convert.ToBase64String(key));

    private string Write(string path, string content = "x")
    {
        path = Path.Combine(_dir, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    // ---- what is released ----

    private static readonly (string Artifact, string File)[] Artifacts =
    [
        ("Cuebot-win-x64", "Cuebot-win-x64.zip"), ("Cuebot-x86_64.AppImage", "Cuebot-x86_64.AppImage"), ("Cuebot-x86_64.flatpak", "Cuebot-x86_64.flatpak"),
        ("linux-tarballs", "Cuebot-1.2.0-linux-x64.tar.gz"), ("linux-tarballs", "Cuebot-1.2.0-linux-arm64.tar.gz"),
        ("Cuebot-macos", "Cuebot-macos-arm64.dmg"), ("Cuebot-macos", "Cuebot-macos-x64.dmg"),
        ("Cuebot-StreamDeck-plugin", "io.github.cuebot.streamdeck.streamDeckPlugin"), ("Cuebot-StreamController-plugin", "Cuebot-StreamController-plugin.zip"),
        ("android", "Cuebot-Companion-1.2.0.apk"), ("android", "Cuebot-Companion-1.2.0.aab"), ("arch-packages", "cuebot.pkg"),
    ];

    private (int Code, string Output) Collect()
    {
        if (Directory.Exists(Path.Combine(_dir, "release"))) Directory.Delete(Path.Combine(_dir, "release"), recursive: true);
        return Run(Path.Combine(Repo, "tools", "collect-release.sh"), ["dist", "release", "1.2.0", "with-android"]);
    }

    [LinuxFact]
    public void Every_released_file_comes_from_its_own_artifact()
    {
        foreach (var (artifact, file) in Artifacts) Write($"dist/{artifact}/{file}", artifact);
        Assert.Equal((0, ""), Collect());
        Assert.Equal(10, Directory.GetFiles(Path.Combine(_dir, "release")).Length);
        Assert.Equal("Cuebot-win-x64", File.ReadAllText(Path.Combine(_dir, "release", "Cuebot-win-x64.zip")));

        // Another artifact that brings the signed zip along (or anything else): with one merged folder it would have won.
        var evil = Write("dist/linux-tarballs/Cuebot-win-x64.zip", "evil");
        Assert.NotEqual(0, Collect().Code);
        File.Delete(evil);
        evil = Write("dist/arch-packages/Cuebot-win-x64.zip", "evil");
        Assert.Equal(0, Collect().Code);   // not one that is released
        Assert.Equal("Cuebot-win-x64", File.ReadAllText(Path.Combine(_dir, "release", "Cuebot-win-x64.zip")));

        File.Delete(Path.Combine(_dir, "dist", "Cuebot-macos", "Cuebot-macos-x64.dmg"));
        Assert.Contains("does not hold", Collect().Output);
        File.CreateSymbolicLink(Path.Combine(_dir, "dist", "Cuebot-macos", "Cuebot-macos-x64.dmg"), evil);
        Assert.NotEqual(0, Collect().Code);
    }

    [LinuxFact]
    public void The_list_of_files_names_every_file_of_the_package()
    {
        foreach (var f in new[] { "lib/Cuebot", "lib/de/X.resources.dll", "share/icons/a.png" }) Write(f);
        Assert.Equal(0, Run(Path.Combine(Repo, "tools", "write-file-list.sh"), ["lib", "share"]).Code);
        Assert.Equal(["../share/icons/a.png", "Cuebot", "cuebot-files.txt", "de/X.resources.dll"], File.ReadAllLines(Path.Combine(_dir, "lib", ProgramFiles.ListName)));
        var list = ProgramFiles.Read(Path.Combine(_dir, "lib"))!;
        Directory.Move(Path.Combine(_dir, "lib"), Path.Combine(_dir, "p", "lib").Also(p => Directory.CreateDirectory(Path.GetDirectoryName(p)!)));
        Directory.Move(Path.Combine(_dir, "share"), Path.Combine(_dir, "p", "share"));
        Assert.Empty(ProgramFiles.Unknown(Path.Combine(_dir, "p"), "lib", list, out var problem));
        Assert.Null(problem);
    }

    // ---- keys ----

    [LinuxFact]
    public void A_rotated_key_goes_on_with_what_the_old_one_signed_and_signs_it_again()
    {
        byte[] old = UpdateSignature.NewPrivateKey(), next = UpdateSignature.NewPrivateKey(), other = UpdateSignature.NewPrivateKey();
        var oldPublic = Convert.ToBase64String(UpdateSignature.PublicKeyOf(old));
        var newPublic = Convert.ToBase64String(UpdateSignature.PublicKeyOf(next));
        Directory.CreateDirectory(Path.Combine(_dir, "updates"));
        Write("updates/v1.1.0/a.zip");
        Assert.Equal(0, Key(old, "manifest", "--version", "1.1.0", "--dir", "updates/v1.1.0").Code);
        Assert.Equal(0, Key(old, "sign-release", "--dir", "updates/v1.1.0", "--unlisted-key").Code);
        Assert.Equal(0, Key(old, "release", "--index", "updates/stable.json", "--channel", "stable", "--version", "1.1.0", "--rollout", "100", "--unlisted-key").Code);

        string[] release = ["release", "--index", "updates/stable.json", "--channel", "stable", "--version", "1.2.0", "--rollout", "10", "--unlisted-key"];
        Assert.Contains("not signed by Cuebot", Key(next, release).Output);   // what a rotation ran into
        Assert.NotEqual(0, Key(next, [.. release, "--previous-key", Convert.ToBase64String(UpdateSignature.PublicKeyOf(other))]).Code);
        Assert.Equal(0, Key(next, [.. release, "--previous-key", oldPublic]).Code);
        Assert.Equal(0, Key(next, "rollout", "--index", "updates/stable.json", "--version", "1.2.0", "--rollout", "50", "--unlisted-key").Code);   // signed by the new one now

        Assert.NotEqual(0, Run("dotnet", [Tool, "verify-release", "--dir", "updates/v1.1.0", "--version", "1.1.0", "--key", newPublic]).Code);
        Assert.NotEqual(0, Key(next, "resign", "--dir", "updates", "--unlisted-key").Code);
        Assert.Equal(0, Key(next, "resign", "--dir", "updates", "--previous-key", oldPublic, "--unlisted-key").Code);
        Assert.Equal(0, Run("dotnet", [Tool, "verify-release", "--dir", "updates/v1.1.0", "--version", "1.1.0", "--key", newPublic]).Code);
        Assert.Contains("stable 4", Run("dotnet", [Tool, "verify-index", "--index", "updates/stable.json", "--channel", "stable", "--key", newPublic]).Output);

        // What nobody's key signed is never signed again.
        var manifest = Path.Combine(_dir, "updates", "v1.1.0", ReleaseManifest.FileName);
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"size\": 1", "\"size\": 2"));
        Assert.NotEqual(0, Key(next, "resign", "--dir", "updates", "--previous-key", oldPublic, "--unlisted-key").Code);
    }

    // ---- what is published ----

    private void Git(params string[] args) => Assert.Equal(0, Run("git", ["-c", "user.name=t", "-c", "user.email=t@example.invalid", .. args]).Code);

    private (int Code, string Output) Publish(string key)
    {
        Git("add", "-f", "--", ".");
        Git("commit", "-q", "--allow-empty", "-m", "x");
        var site = Path.Combine(_dir, "..", Path.GetFileName(_dir) + "-site");
        Directory.CreateDirectory(site);
        try
        {
            return Run(Path.Combine(Repo, "tools", "update-key", "check-branch.sh"), ["HEAD", site, Tool], env: [("PREVIOUS_KEY", key)]);
        }
        finally { Directory.Delete(site, recursive: true); }
    }

    [LinuxFact]
    public void Only_signed_plain_expected_files_are_published()
    {
        var key = UpdateSignature.NewPrivateKey();
        var pub = Convert.ToBase64String(UpdateSignature.PublicKeyOf(key));
        Git("init", "-q");
        Write("updates/v1.1.0/a.zip");
        Key(key, "manifest", "--version", "1.1.0", "--dir", "updates/v1.1.0");
        Key(key, "sign-release", "--dir", "updates/v1.1.0", "--unlisted-key");
        foreach (var extra in new[] { "a.zip", "SHA256SUMS", "SHA256SUMS.sig" }) File.Delete(Path.Combine(_dir, "updates", "v1.1.0", extra));
        foreach (var channel in new[] { "stable", "prerelease" })
            Assert.Equal(0, Key(key, "release", "--index", $"updates/{channel}.json", "--channel", channel, "--version", "1.1.0", "--rollout", "100", "--unlisted-key").Code);
        Write("updates/flatpak.json", $$"""{"version":"1.1.0","asset":"cuebot-flatpak-repo-1-1.tar","sha256":"{{new string('a', 64)}}"}""");
        var good = Publish(pub);
        Assert.True(good.Code == 0, good.Output);

        Assert.NotEqual(0, Publish(Convert.ToBase64String(UpdateSignature.PublicKeyOf(UpdateSignature.NewPrivateKey()))).Code);

        foreach (var odd in new[] { "updates/index.html", "updates/v1.1.0/evil.js", "updates/v1/cuebot-release.json", "other.html" })
        {
            Write(odd);
            Assert.Contains("does not belong", Publish(pub).Output);
            File.Delete(Path.Combine(_dir, odd));
        }
        var stable = Path.Combine(_dir, "updates", "stable.json");
        var content = File.ReadAllText(stable);
        File.WriteAllText(stable, content.Replace("\"rollout\": 100", "\"rollout\": 99"));
        Assert.Contains("not signed by Cuebot", Publish(pub).Output);
        foreach (var part in new[] { "", ".sig" }) File.Copy(Path.Combine(_dir, "updates", "prerelease.json" + part), stable + part, overwrite: true);
        Assert.Contains("not signed by Cuebot", Publish(pub).Output);   // the other channel's
        File.Delete(stable);
        File.CreateSymbolicLink(stable, "/etc/hostname");
        Assert.Contains("not a plain file", Publish(pub).Output);
        File.Delete(stable);
        Assert.Contains("is missing", Publish(pub).Output);
    }

    [LinuxFact]
    public void A_build_notes_the_published_indexes_and_embeds_nothing_before_there_are_any()
    {
        var floors = Path.Combine(Repo, "tools", "update-key", "floors.sh");
        Git("init", "-q", "--bare", "origin.git");
        Git("init", "-q", "work");
        Run("git", ["-C", "work", "remote", "add", "origin", Path.Combine(_dir, "origin.git")]);
        (int Code, string Output) Floors() => Run("bash", ["-c", $"cd work && '{floors}'"]);
        Assert.Equal((0, ""), Floors());
        Write("work/updates/stable.json", """{"serial":12,"issued":"2026-12-01T10:00:00Z"}""");
        Assert.Equal(0, Run("git", ["-C", "work", "add", "--", "updates"]).Code);
        Assert.Equal(0, Run("git", ["-C", "work", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-q", "-m", "x"]).Code);
        Assert.Equal(0, Run("git", ["-C", "work", "push", "-q", "origin", "HEAD:refs/heads/update-index"]).Code);
        var (code, text) = Floors();
        Assert.Equal((0, "stable=12@2026-12-01T10:00:00Z"), (code, text));
        Assert.Equal(12, IndexFloors.Parse(text).SerialOf("stable"));
    }
}

internal static class Fluent
{
    public static T Also<T>(this T value, Action<T> action)
    {
        action(value);
        return value;
    }
}
