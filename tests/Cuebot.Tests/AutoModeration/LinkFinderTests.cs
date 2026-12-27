using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.Tests.AutoModeration;

public class LinkFinderTests
{
    [Theory]
    [InlineData("I lost my file.txt and notes.md")]
    [InlineData("it costs 1.5 or 10.000,50")]
    [InlineData("and/or, e.g. this, i.e. that, a.k.a. me")]
    [InlineData("nice stream.It was fun.So good")]
    [InlineData("hahaha.lol nice.chat is great")]
    [InlineData("lol.fr")]
    [InlineData("wait...what...no")]
    [InlineData("write me: someone@example.com")]
    [InlineData("@dr.com hi")]
    [InlineData("at 20:15 / 8:15pm")]
    [InlineData("v1.2.3-beta")]
    [InlineData("Привет.Как дела")]
    [InlineData("今日は。楽しい")]
    [InlineData(":// hello")]
    [InlineData(". .. ... .com")]
    [InlineData("D.Va main, S.T.A.L.K.E.R. fan")]
    [InlineData("node.js")]
    [InlineData("that dot com bubble")]
    public void GoodMessagesHaveNoLink(string message) => Assert.Empty(LinkFinder.Find(message));

    [Theory]
    [InlineData("https://example.com/a?b=c", "example.com/a?b=c")]
    [InlineData("HTTP://Example.COM", "example.com")]
    [InlineData("see example.com!", "example.com")]
    [InlineData("(www.example.de)", "example.de")]
    [InlineData("example.co/x", "example.co/x")]
    [InlineData("youtu.be/abc", "youtu.be/abc")]
    [InlineData("discord.gg/abc", "discord.gg/abc")]
    [InlineData("example (dot) com", "example.com")]
    [InlineData("example[.]com", "example.com")]
    [InlineData("ｅｘａｍｐｌｅ．ｃｏｍ", "example.com")]
    [InlineData("example。com", "example.com")]
    [InlineData("exam\u200Bple.com", "example.com")]
    [InlineData("пример.рф", "пример.рф")]
    [InlineData("xn--e1afmkfd.xn--p1ai", "xn--e1afmkfd.xn--p1ai")]
    [InlineData("loja.com.br", "loja.com.br")]
    [InlineData("https://twitch.tv@example.com/x", "example.com/x")]
    [InlineData("https://10.0.0.1/x", "10.0.0.1/x")]
    [InlineData("wow...example.com", "wow...example.com")]
    [InlineData("a,b,example.com", "example.com")]
    [InlineData("steamcommunity.com:443/x", "steamcommunity.com/x")]
    public void LinksAreFound(string message, string link) => Assert.Equal(link, Assert.Single(LinkFinder.Find(message)).ToString());

    [Fact]
    public void EveryLinkOfAMessageIsFound() => Assert.Equal(3, LinkFinder.Find("a.com b.net https://c.org").Count);

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=1", true)]
    [InlineData("m.youtube.com/watch", true)]
    [InlineData("https://youtube.com:443/x", true)]
    [InlineData("https://youtube.com.example.com/", false)]
    [InlineData("notyoutube.com", false)]
    [InlineData("https://youtube.com@example.com", false)]
    [InlineData("https://yоutube.com", false)]                       // Cyrillic о
    [InlineData("twitch.tv/me", true)]
    [InlineData("twitch.tv/me/clip/x", true)]
    [InlineData("twitch.tv/me?x=1", true)]
    [InlineData("twitch.tv/meow", false)]
    [InlineData("twitch.tv/other", false)]
    [InlineData("twitch.tv/me/../other", false)]
    [InlineData("twitch.tv/me/%2e%2e/other", false)]
    [InlineData("clips.example.org/x", true)]
    public void AllowedSitesTakeTheirPartsAlong(string message, bool allowed)
    {
        var sites = new AllowedSites([" https://www.YouTube.com/ ", "twitch.tv/me", "*.example.org", "", null!, "/"]);
        Assert.Equal(allowed, LinkFinder.Find(message).All(sites.Contains));
        Assert.NotEmpty(LinkFinder.Find(message));
    }
}
