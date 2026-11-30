using System.Diagnostics;

namespace Cuebot.Update.Tests;

/// <summary>Builds for the update proof accept a throwaway key: they cannot be made where releases are made.</summary>
public sealed class UpdateProofGuardTests
{
    private static readonly string Root = FindRoot();

    [Theory]
    [InlineData("", "update-proof.yml@refs/heads/main", "branch", "refs/heads/main", "key", true)]
    [InlineData("", "update-proof.yml@refs/pull/7/merge", "branch", "refs/pull/7/merge", "key", true)]
    [InlineData("", "release.yml@refs/heads/main", "branch", "refs/heads/main", "key", false)]
    [InlineData("", "release.yml@refs/tags/v1.1.0", "tag", "refs/tags/v1.1.0", "key", false)]
    [InlineData("", "build.yml@refs/heads/main", "branch", "refs/heads/main", "key", false)]
    [InlineData("not-a-release", "release.yml@refs/heads/main", "branch", "refs/heads/main", "key", false)]
    [InlineData("", "update-proof.yml@refs/tags/v1.1.0", "tag", "refs/tags/v1.1.0", "key", false)]
    [InlineData("", "update-proof.yml@refs/heads/main", "branch", "refs/tags/v1.1.0", "key", false)]
    [InlineData("", "update-proof.yml@refs/heads/main", "branch", "refs/heads/main", "", false)]
    [InlineData("", null, "", "", "key", false)]
    [InlineData("not-a-release", null, "", "", "key", true)]
    public void A_proof_build_is_refused_wherever_something_could_release_it(string local, string? workflow, string refType, string reference, string key, bool allowed)
    {
        var (code, output) = Guard(local, workflow, refType, reference, key, "true");

        Assert.True(allowed == (code == 0), output);
        if (!allowed) Assert.Contains("update proof", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_other_value_of_the_setting_is_refused_too() =>
        Assert.NotEqual(0, Guard("not-a-release", null, "", "", "key", "True ").Code);

    [Fact]
    public void Only_the_proofs_own_workflow_can_ask_for_one()
    {
        var named = Directory.EnumerateFiles(Path.Combine(Root, ".github"), "*.yml", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f) is var text && (text.Contains("CuebotUpdateProof", StringComparison.OrdinalIgnoreCase)
                || text.Contains("CUEBOT_UPDATE_PROOF", StringComparison.Ordinal) || text.Contains("tools/update-proof", StringComparison.Ordinal)))
            .Select(f => Path.GetFileName(f));
        Assert.Equal(["update-proof.yml"], named);

        Assert.Contains("CUEBOT-UPDATE-PROOF", File.ReadAllText(Workflow("release.yml")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_proof_publishes_nothing_and_never_sees_the_update_key()
    {
        var text = File.ReadAllText(Workflow("update-proof.yml"));
        Assert.DoesNotContain("UPDATE_SIGNING_KEY", text, StringComparison.Ordinal);
        Assert.DoesNotContain("environment: update-signing", text, StringComparison.Ordinal);
        Assert.DoesNotContain("upload-artifact", text, StringComparison.Ordinal);
        Assert.DoesNotContain("contents: write", text, StringComparison.Ordinal);
        Assert.DoesNotContain("workflow_call", text, StringComparison.Ordinal);
        Assert.DoesNotContain("pull_request_target", text, StringComparison.Ordinal);
        // Every job with the signing environment is for a run by hand from main.
        var signing = text.Split("environment: signing").Length - 1;
        Assert.Equal(2, signing);
        Assert.Equal(signing, text.Split("if: ${{ github.event_name == 'workflow_dispatch' && inputs.signed && github.ref == 'refs/heads/main' }}").Length - 1);
    }

    private static string Workflow(string name) => Path.Combine(Root, ".github", "workflows", name);

    private static (int Code, string Output) Guard(string local, string? workflow, string refType, string reference, string key, string setting)
    {
        var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Root };
        foreach (var a in (string[])["msbuild", "src/Cuebot.Update.Release/Cuebot.Update.Release.csproj", "-nologo", "-nodeReuse:false", "-t:CuebotGuardUpdateProof"]) info.ArgumentList.Add(a);
        info.Environment["CuebotUpdateProof"] = setting;
        info.Environment["CUEBOT_UPDATE_PROOF_KEY"] = key;
        info.Environment["CUEBOT_UPDATE_PROOF_LOCAL"] = local;
        info.Environment["GITHUB_ACTIONS"] = workflow is null ? "" : "true";
        info.Environment["GITHUB_WORKFLOW_REF"] = workflow is null ? "" : "TechDaddyKB/cuebot/.github/workflows/" + workflow;
        info.Environment["GITHUB_REF_TYPE"] = refType;
        info.Environment["GITHUB_REF"] = reference;
        // Those of the test run itself would point the new process at the wrong MSBuild.
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(name);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Not in the repository");
    }
}
