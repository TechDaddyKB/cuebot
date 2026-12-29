using Cuebot.Core.Auth;

namespace Cuebot.Tests.Auth;

/// <summary>Google's revoke ends every sign-in of an account at once, so any other Google sign-in must be found first.</summary>
public sealed class GoogleSignInsTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("cuebot-google-").FullName;

    public void Dispose() => Directory.Delete(_data, recursive: true);

    private string Write(string path, string json)
    {
        var file = Path.Combine(_data, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, json);
        return file;
    }

    [Fact]
    public void Finds_nothing_when_nobody_else_is_signed_in()
    {
        var mine = Write("profiles/a/youtube.json", """{"broadcaster":{"refreshToken":"cuebot-secret:1"}}""");
        Write("profiles/b/youtube.json", """{"broadcaster":{"refreshToken":""},"bot":{}}""");
        Write("app.json", """{"backups":{"googleDrive":{"refreshToken":""}}}""");

        Assert.False(GoogleSignIns.AnyStored(_data, except: mine));
        Assert.False(GoogleSignIns.AnyStored(Path.Combine(_data, "missing"), except: mine));
    }

    [Theory]
    [InlineData("profiles/b/youtube.json", """{"broadcaster":{"refreshToken":"cuebot-secret:2"}}""")]
    [InlineData("profiles/b/youtube.json", """{"bot":{"refreshToken":"cuebot-secret:2"}}""")]
    [InlineData("profiles/b/youtube.json", """{"broadcaster":{"accessToken":"cuebot-secret:2"}}""")]
    [InlineData("youtube.json", """{"broadcaster":{"refreshToken":"cuebot-secret:2"}}""")]
    [InlineData("app.json", """{"backups":{"googleDrive":{"refreshToken":"cuebot-secret:2"}}}""")]
    [InlineData("profiles/b/youtube.json", "{ not json")]   // not known, so it counts
    public void Finds_other_profiles_the_bot_and_google_drive(string file, string json)
    {
        var mine = Write("profiles/a/youtube.json", """{"broadcaster":{"refreshToken":"cuebot-secret:1"}}""");
        Write(file, json);

        Assert.True(GoogleSignIns.AnyStored(_data, except: mine));
    }
}
