using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Discord.Tests.Support;

namespace Cuebot.Discord.Tests;

public sealed class SendFileTests : IAsyncDisposable
{
    private readonly TestEnvironment _env = new();

    public ValueTask DisposeAsync() => _env.DisposeAsync();

    private async Task<bool> Run(string path, string text = "")
    {
        var steps = DiscordSubActions.Create(_env.Bot);
        using var engine = new ActionEngine(_env.Bus, new ProfileService(null, _env.Log), new Registry(steps, []),
            new GlobalVariables(null, _env.Log), _env.Log);
        var step = new SubActionDefinition
        {
            Type = DiscordSubActions.SendFile,
            Parameters = new() { ["channel"] = Ids.General, ["path"] = path, ["text"] = text },
        };
        return await engine.RunAsync(new ActionDefinition { Name = "Send", SubActions = [step] }, new Dictionary<string, object?> { ["message"] = "note.txt" });
    }

    [Fact]
    public async Task The_file_goes_with_the_message_as_a_form()
    {
        var path = Path.Combine(_env.Dir, "note.txt");
        await File.WriteAllTextAsync(path, "made-up file content");

        Assert.True(await Run(path, "here"));

        var request = Assert.Single(_env.Http.Matching(HttpMethod.Post, $"channels/{Ids.General}/messages"));
        Assert.Contains("payload_json", request.Body);
        Assert.Contains("\"content\":\"here\"", request.Body);
        Assert.Contains("note.txt", request.Body);
        Assert.Contains("made-up file content", request.Body);
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing.txt")]
    [InlineData("%message%")]
    [InlineData("big.bin")]
    public async Task A_missing_or_huge_file_sends_nothing(string name)
    {
        var path = name.Length == 0 ? "" : Path.Combine(_env.Dir, name);
        if (name == "%message%") await File.WriteAllTextAsync(Path.Combine(_env.Dir, "note.txt"), "private");
        if (name == "big.bin")
        {
            await using var file = File.Create(path);
            file.SetLength(DiscordSubActions.MaxFileBytes + 1L);
        }
        Assert.False(await Run(path));
        Assert.Empty(_env.Http.Matching(HttpMethod.Post, "channels/"));
    }
}
