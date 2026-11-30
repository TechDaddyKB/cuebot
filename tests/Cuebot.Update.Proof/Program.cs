using System.Security.Cryptography;

namespace Cuebot.Update.Proof;

/// <summary>
/// <c>update-proof --kind zip|dmg|tarball|appimage --old P --new P --broken P --key FILE --work DIR [--different P --tampered P --unsigned P]
/// [--click SCRIPT] [--signed] [--adhoc]</c>. The packages are real Cuebots built for the proof (CuebotUpdateProof).
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        string? Opt(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        string Need(string name) => Opt(name) ?? throw new ArgumentException($"{name} is missing");
        var packaging = Need("--kind") switch
        {
            "zip" => Packaging.WindowsZip,
            "dmg" => Packaging.MacDmg,
            "tarball" => Packaging.LinuxTarball,
            "appimage" => Packaging.LinuxAppImage,
            var k => throw new ArgumentException($"Unknown kind {k}"),
        };
        var key = Convert.FromBase64String(File.ReadAllText(Need("--key")).Trim());
        using var proof = new Proof(packaging, Need("--work"), key);
        try
        {
            if (args.Contains("--adhoc")) new Scenarios(proof, args.Contains("--signed"), Opt("--click")).AdHoc(Need("--old"), Need("--new"));
            else
                new Scenarios(proof, args.Contains("--signed"), Opt("--click")).All(Need("--old"), Need("--new"), Need("--broken"),
                    [.. new[] { "different", "tampered", "unsigned" }.Select(n => (Name: n, Package: Opt("--" + n))).Where(v => v.Package is not null).Select(v => (v.Name, v.Package!))]);
            Console.WriteLine("\nPROVEN");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n{(ex is ProofFailure ? ex.Message : ex.ToString())}");
            proof.Dump();
            return 1;
        }
    }
}

public sealed class Scenarios(Proof p, bool signed, string? click)
{
    private static void Title(string text) => Console.WriteLine($"\n== {text}");

    public void All(string oldPackage, string newPackage, string brokenPackage, (string Name, string Package)[] variants)
    {
        Title("Install the old version by hand and open it");
        if (p.Packaging == Packaging.MacDmg && signed) Quarantine(oldPackage);
        p.InstallByHand(oldPackage);
        if (p.Packaging == Packaging.MacDmg && signed) QuarantineApp();
        var signature = Signature(p.Target);
        if (signed && p.Packaging == Packaging.WindowsZip) Proof.Check(signature.StartsWith("Valid ", StringComparison.Ordinal) && !signature.Contains("Update Proof", StringComparison.Ordinal), "it is signed by the real publisher: " + signature);
        if (signed && p.Packaging == Packaging.MacDmg) Proof.Check(signature.Length > "TeamIdentifier=".Length && !signature.Contains("not set", StringComparison.Ordinal), "it is signed by a team: " + signature);
        p.Start();
        p.WaitOpen(Proof.Old);
        if (p.Packaging == Packaging.LinuxAppImage) Mounted();
        var secret = p.Say("secret");
        Proof.Check(secret.Length > 0, "it has a stored secret");
        if (p.Packaging == Packaging.MacDmg && signed) Proof.Equal("macOS Keychain", p.Say("protector"), "its key is in the Keychain");
        p.Notes = "mine";
        if (p.IsFolder) File.WriteAllText(p.PluginPath, "my plugin");
        File.WriteAllText(Path.Combine(p.Apps, "other.txt"), "not Cuebot's");

        p.Publish(Proof.New, newPackage);
        p.CheckForUpdates(Proof.New);

        Title("A second Cuebot from the same folder, with other data, stops the update");
        var otherData = Directory.CreateDirectory(Path.Combine(p.Work, "Andere Daten")).FullName;
        p.Start(data: otherData);
        Proof.Wait(TimeSpan.FromMinutes(3), () => p.Status(otherData) is { } s && s["version"].GetString() == Proof.Old, "the second Cuebot is open");
        var pid = p.Pid;
        p.Command("update-now");
        Proof.Wait(TimeSpan.FromMinutes(3), () => p.Say("installError").Contains("Another Cuebot runs from the same program folder", StringComparison.Ordinal), "the update says why it stops");
        Proof.Equal(pid, p.Pid, "the first one still runs");
        Nothing(Proof.Old);
        p.Close(data: otherData);

        if (p.Packaging == Packaging.WindowsZip)
        {
            Title("A file in the program folder that another program holds open: nothing is lost, and it says so");
            pid = p.Pid;
            using (new FileStream(Path.Combine(p.ProgramFolder, "LICENSE"), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                p.Command("update-now");
                p.WaitExit(pid);
                p.WaitState(UpdatePhase.Failed, TimeSpan.FromMinutes(2));
            }
            p.WaitOpen(Proof.Old);
            Proof.Check(p.Say("notice").Contains("was not installed", StringComparison.Ordinal), "the old version is back and says it was not installed");
            Nothing(Proof.Old, stagedMayStay: true);
            p.NoLoginEntry();
            p.CheckForUpdates(Proof.New);
        }

        // An AppImage's programs run from a mount of the old file, which stays: they do not stop an update.
        using var untouched = p.Packaging == Packaging.LinuxAppImage ? p.StartBridge() : null;
        if (untouched is null)
        {
            Title("A Cuebot that an AI app uses still runs from the program folder: nothing is lost, and it says so");
            using var bridge = p.StartBridge();
            Thread.Sleep(TimeSpan.FromSeconds(3));
            Proof.Check(!bridge.HasExited, "it runs");
            pid = p.Pid;
            p.Command("update-now");
            p.WaitExit(pid);
            p.WaitState(UpdatePhase.Failed, TimeSpan.FromMinutes(2));
            p.WaitOpen(Proof.Old);
            Console.WriteLine("      " + p.Say("notice"));
            Proof.Check(p.Say("notice").Contains($"(process {bridge.Id}) still runs", StringComparison.Ordinal), "it says which");
            Proof.Check(!bridge.HasExited, "that one was left alone");
            Nothing(Proof.Old, stagedMayStay: true);
            p.NoLoginEntry();
            bridge.StandardInput.Close();
            if (!bridge.WaitForExit(20_000)) bridge.Kill();
        }
        p.CheckForUpdates(Proof.New);

        Title("Update");
        Update(Proof.Old, Proof.New, click: true);
        if (untouched is not null)
        {
            Mounted();
            Proof.Check(!untouched.HasExited, "the Cuebot that an AI app uses went on from the old file");
            untouched.StandardInput.Close();
            if (!untouched.WaitForExit(20_000)) untouched.Kill();
        }
        Proof.Equal("mine", p.Notes, "the data is as it was");
        UserFiles();
        Proof.Equal(secret, p.Say("secret"), "the stored secret is readable");
        Proof.Equal(signature, Signature(p.Target), "the new version has the same publisher");
        Proof.Check(p.Say("notice").Contains($"updated from v{Proof.Old}", StringComparison.Ordinal), "it says what happened");
        if (p.Packaging == Packaging.MacDmg && signed) Gatekeeper();

        Title("Go back, with the data from before the update");
        p.Notes = "changed in the new version";
        pid = p.Pid;
        Proof.Wait(TimeSpan.FromSeconds(10), () => p.Say("goBack") == Proof.Old, "it offers to go back");
        p.Command("go-back-restore");
        p.WaitExit(pid);
        p.WaitState(UpdatePhase.RolledBack, TimeSpan.FromMinutes(2));
        p.WaitOpen(Proof.Old);
        Proof.Equal("mine", p.Notes, "the data from before the update is back");
        UserFiles();
        Proof.Check(p.Say("notice").Contains($"went back from v{Proof.New}", StringComparison.Ordinal) && p.Say("notice").Contains("restored your data", StringComparison.Ordinal), "it says so");
        Proof.Equal(1, p.Backups("undone-update").Length, "what the new version had written is kept in a backup");
        Proof.Equal(secret, p.Say("secret"), "the stored secret is readable");
        p.NoLoginEntry();

        Title("Update again");
        p.CheckForUpdates(Proof.New);
        Update(Proof.Old, Proof.New, click: false);
        Proof.Wait(TimeSpan.FromSeconds(60), () => !UpdatePaths.Exists(p.FailedFor(Proof.New)), "the version that was undone is cleared away");
        UserFiles();

        Title("A version that cannot start (a native library is missing): rolled back, with the data");
        p.Notes = "before the broken version";
        p.Publish(Proof.Broken, brokenPackage);
        p.CheckForUpdates(Proof.Broken);
        pid = p.Pid;
        p.Command("update-now");
        p.WaitExit(pid);
        Proof.Wait(TimeSpan.FromMinutes(2), () => p.Store.TryRead(out var s) && s.State is UpdatePhase.Starting or UpdatePhase.Swapping or UpdatePhase.RolledBack, "the broken version is in place");
        p.WaitState(UpdatePhase.RolledBack, TimeSpan.FromMinutes(4));
        p.WaitOpen(Proof.New);
        var log = p.HelperLog;
        Proof.Check(log.Contains($"Going back to {Proof.New}", StringComparison.Ordinal), "the helper went back by itself");
        Proof.Equal("before the broken version", p.Notes, "the data is as before the update");
        Proof.Check(p.Say("notice").Contains($"v{Proof.Broken} did not start properly", StringComparison.Ordinal) && p.Say("notice").Contains("restored your data", StringComparison.Ordinal), "it says so, and that the data was restored");
        Proof.Equal(1, p.Backups("undone-update").Length - 1, "the data of the broken version is kept in a backup");
        Proof.Check(UpdatePaths.Exists(p.FailedFor(Proof.Broken)), "the broken version is kept aside");
        Proof.Check(UpdatePaths.Exists(p.Previous), "the version before is kept");
        Proof.Equal<string?>(null, p.State.Request, "nothing is left to restore");
        UserFiles();
        Proof.Equal(secret, p.Say("secret"), "the stored secret is readable");
        p.NoLoginEntry();

        var number = 3;
        foreach (var (name, package) in variants)
        {
            var version = $"1.1.{number++}";
            Title($"A new version that is {name} is refused");
            p.Publish(version, package);
            p.CheckForUpdates(version);
            pid = p.Pid;
            var state = File.ReadAllText(p.Store.Path);
            p.Command("update-now");
            Proof.Wait(TimeSpan.FromMinutes(4), () => p.Say("installError").Length > 0 || !p.Answers(Proof.New), "it answers");
            Console.WriteLine("      " + p.Say("installError"));
            Proof.Check(p.Say("installError").Contains(name == "different" ? "signed by someone else" : "is not signed", StringComparison.Ordinal), "for the right reason");
            Proof.Equal(pid, p.Pid, "the running version goes on");
            Proof.Check(!UpdatePaths.Exists(p.Staged), "nothing of it is left");
            Proof.Equal(state, File.ReadAllText(p.Store.Path), "the state is untouched");
        }
        p.Close();
    }

    /// <summary>A Mac build without a developer team cannot update itself: the checked download and the steps instead.</summary>
    public void AdHoc(string oldPackage, string newPackage)
    {
        p.Publish(Proof.New, newPackage);
        Title("An app without a developer team is not replaced: the checked download is offered");
        p.InstallByHand(oldPackage);
        Refused(p.Exe, p.Data, "not signed by a developer team", newPackage);
        Proof.Equal("Cuebot.app", string.Join(' ', p.Siblings), "nothing else is next to it");

        Title("Run from the disk image");
        var mount = p.MountImage(oldPackage, $"/Volumes/Cuebot Proof {Environment.ProcessId}");
        try { Refused(Path.Combine(mount, "Cuebot.app", "Contents", "MacOS", "Cuebot"), Data("image"), "disk image", newPackage); }
        finally { Proof.Run("/usr/bin/hdiutil", "detach", "-force", mount); }

        Title("Run from a translocated place");
        var translocated = p.MountImage(oldPackage, Path.Combine(p.Work, "AppTranslocation", "1", "d"));   // read-only, as macOS makes it
        try { Refused(Path.Combine(translocated, "Cuebot.app", "Contents", "MacOS", "Cuebot"), Data("translocated"), "temporary place", newPackage); }
        finally { Proof.Run("/usr/bin/hdiutil", "detach", "-force", translocated); }

        Title("Run from a folder that cannot be written");
        var locked = Directory.CreateDirectory(Path.Combine(p.Work, "Nur lesen")).FullName;
        Proof.Run("/usr/bin/ditto", p.Target, Path.Combine(locked, "Cuebot.app"));
        Proof.Run("/bin/chmod", "a-w", locked);
        try { Refused(Path.Combine(locked, "Cuebot.app", "Contents", "MacOS", "Cuebot"), Data("locked"), "may not change", newPackage); }
        finally { Proof.Run("/bin/chmod", "u+w", locked); }

        Title("The helper itself refuses an app without a developer team, whatever the app says");
        var staged = UpdatePaths.StagedFor(p.Target, UpdateKind.MacApp);
        Proof.Run("/usr/bin/ditto", p.Target, staged);
        var state = new UpdateState
        {
            State = UpdatePhase.Staged, Kind = UpdateKind.MacApp, From = Proof.Old, To = Proof.New, Target = p.Target, Staged = staged, Previous = p.Previous,
            Failed = p.FailedFor(Proof.New), Launch = new UpdateLaunch { File = p.Exe, Args = ["--help"] },
        };
        p.Store.Write(state);
        var helper = Path.Combine(p.Work, "cuebot-update");
        File.Copy(Path.Combine(p.ProgramFolder, "cuebot-update"), helper, overwrite: true);
        var (code, _) = Proof.TryRun(helper, "apply", p.Store.Path);
        Proof.Equal(3, code, "the helper says it was not applied");
        Proof.Check(p.State.Error?.Contains("not signed by a developer team", StringComparison.Ordinal) == true, "and why: " + p.State.Error);
        Proof.Check(Directory.Exists(p.Target) && !UpdatePaths.Exists(p.Previous), "the app is untouched");
        p.NoLoginEntry();
    }

    /// <summary>It is a real AppImage: what runs is in its mount, not unpacked somewhere.</summary>
    private void Mounted()
    {
        var exe = File.ResolveLinkTarget($"/proc/{p.Pid}/exe", returnFinalTarget: false)?.FullName ?? "";
        Proof.Check(exe.Contains("/.mount_", StringComparison.Ordinal), "it runs from the AppImage's mount: " + exe);
        var type = File.ReadLines("/proc/mounts").Select(l => l.Split(' ')).Where(m => exe.StartsWith(m[1] + "/", StringComparison.Ordinal) && m[1].Contains("/.mount_", StringComparison.Ordinal)).Select(m => m[2]).FirstOrDefault() ?? "";
        Proof.Check(type.StartsWith("fuse", StringComparison.Ordinal), "which is a FUSE mount (" + type + ")");
    }

    private string Data(string name) => Directory.CreateDirectory(Path.Combine(p.Work, "Daten " + name)).FullName;

    private void Refused(string exe, string data, string reason, string newPackage)
    {
        p.Data = data;
        p.Start(exe, data);
        p.WaitOpen(Proof.Old);
        p.CheckForUpdates(Proof.New);
        var pid = p.Pid;
        p.Command("update-now");
        Proof.Wait(TimeSpan.FromMinutes(3), () => p.Say("step") == "Manual", "it offers the download");
        Proof.Check(p.Say("manualReason").Contains(reason, StringComparison.Ordinal), "and says why: " + p.Say("manualReason"));
        var download = Path.Combine(data, "updates", "staging", "v" + Proof.New, p.AssetName(Proof.New));
        Proof.Equal(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(newPackage))), Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(download))), "the download is the signed one");
        Proof.Equal(pid, p.Pid, "it goes on running");
        Proof.Check(!File.Exists(p.Store.Path), "no update was begun");
        p.Close(exe, data);
    }

    private void Update(string from, string to, bool click)
    {
        var pid = p.Pid;
        if (!(click && Click(pid))) p.Command("update-now");
        p.WaitExit(pid);
        Proof.Equal("", p.Say("installError"), "without an error");
        p.WaitOpen(to);
        Proof.Check(p.Pid != pid, "it is a new process");
        Proof.Equal(UpdatePhase.Starting, p.State.State, "it is watched until it has proved itself");
        p.WaitState(UpdatePhase.Healthy, TimeSpan.FromMinutes(4));
        Proof.Check(p.Answers(to), "the new version goes on running");
        Proof.Check(UpdatePaths.Exists(p.Previous), $"v{from} is kept");
        Proof.Check(!UpdatePaths.Exists(p.Staged), "nothing is left unpacked");
        Proof.Wait(TimeSpan.FromSeconds(30), () => !Directory.Exists(Path.Combine(p.Data, "updates", "staging")), "the download is cleared away");
        Proof.Check(p.HelperLog.TrimEnd().EndsWith("Finished with code 0", StringComparison.Ordinal), "the helper finished");
        Proof.Check(p.Backups("before-update").Length > 0, "there is a backup from before the update");
        Proof.Equal(from, p.State.From, "it can go back to");
        p.NoLoginEntry();
    }

    /// <summary>The real button in the real window, where the system lets a program press it.</summary>
    private bool Click(int pid)
    {
        if (click is null) return false;
        p.Command("show-updates");
        var (code, output) = Proof.TryRun("powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", click, pid.ToString(System.Globalization.CultureInfo.InvariantCulture), "BannerUpdateNow");
        Console.WriteLine("      " + output.Trim());
        if (code == 0) Console.WriteLine("  ok  pressed the Update now button in the window");
        else Console.WriteLine("::warning::The Update now button could not be pressed through UI automation; its command was run instead.");
        return code == 0;
    }

    private void UserFiles()
    {
        if (p.IsFolder) Proof.Equal("my plugin", File.ReadAllText(p.PluginPath), "the streamer's own library is still there");
        Proof.Equal("not Cuebot's", File.ReadAllText(Path.Combine(p.Apps, "other.txt")), "files next to the program are untouched");
    }

    private void Nothing(string version, bool stagedMayStay = false)
    {
        Proof.Check(p.Answers(version), $"v{version} runs");
        Proof.Check(!UpdatePaths.Exists(p.Previous), "nothing was swapped");
        if (!stagedMayStay) Proof.Check(!UpdatePaths.Exists(p.Staged), "nothing was unpacked");
        UserFiles();
    }

    // ---- signatures ----

    private string Signature(string target)
    {
        if (p.Packaging == Packaging.WindowsZip)
            return Proof.Run("powershell", "-NoProfile", "-Command", $"$s = Get-AuthenticodeSignature -LiteralPath '{p.Exe.Replace("'", "''")}'; \"$($s.Status) $($s.SignerCertificate.Subject)\"").Trim();
        if (p.Packaging != Packaging.MacDmg) return "";
        var (_, output) = Proof.TryRun("/usr/bin/codesign", "-dv", "--verbose=2", target);
        return output.Split('\n').FirstOrDefault(l => l.StartsWith("TeamIdentifier=", StringComparison.Ordinal)) ?? "";
    }

    private static void Quarantine(string image) => Proof.Run("/usr/bin/xattr", "-w", "com.apple.quarantine", $"0081;{DateTimeOffset.UtcNow.ToUnixTimeSeconds():x};Safari;{Guid.NewGuid()}", image);

    /// <summary>What the Finder does with an app from a downloaded image, and what the first "Open" then adds (0x40).</summary>
    private void QuarantineApp()
    {
        Proof.Run("/usr/bin/xattr", "-rw", "com.apple.quarantine", $"00c1;{DateTimeOffset.UtcNow.ToUnixTimeSeconds():x};Safari;{Guid.NewGuid()}", p.Target);
        Gatekeeper();
    }

    private void Gatekeeper()
    {
        var (code, output) = Proof.TryRun("/usr/sbin/spctl", "-a", "-vv", "-t", "exec", p.Target);
        Proof.Check(code == 0 && output.Contains("Notarized Developer ID", StringComparison.Ordinal), "Gatekeeper accepts it: " + output.Trim().ReplaceLineEndings(" "));
        Proof.Run("/usr/bin/codesign", "--verify", "--deep", "--strict", p.Target);
        Proof.Run("/usr/bin/xcrun", "stapler", "validate", p.Target);
        Proof.Check(true, "its signature is whole and the notarization ticket is stapled");
    }
}
