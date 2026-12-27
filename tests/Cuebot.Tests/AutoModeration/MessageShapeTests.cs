using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.Tests.AutoModeration;

public class MessageShapeTests
{
    private static MessageShape Of(string message, params (int, int)[] emotes) => MessageShape.Of(message, emotes);

    [Theory]
    [InlineData("HELLO there", 10, 5)]
    [InlineData("ПРИВЕТ всем", 10, 6)]
    [InlineData("こんにちは", 0, 0)]
    [InlineData("مرحبا", 0, 0)]
    [InlineData("@SHOUTING_NAME hi", 2, 0)]
    [InlineData("LOOK https://example.com/ABCDEF", 4, 4)]
    [InlineData("123 !!! 😀", 0, 0)]
    public void CapitalsAreCountedAmongLettersThatHaveThem(string message, int letters, int capitals)
    {
        var shape = Of(message);
        Assert.Equal((letters, capitals), (shape.Letters, shape.Capitals));
    }

    [Theory]
    [InlineData("hello!!!", 3)]
    [InlineData("★★★ ░▒▓", 6)]
    [InlineData("ngườiệt", 0)]
    [InlineData("मिट्टी", 0)]
    [InlineData("ภาษาไทยที่นี่", 0)]
    [InlineData("a\u0301\u0302\u0303\u0304\u0305\u0306", 4)]
    [InlineData("👍👍👍", 0)]
    [InlineData("a\u200B\u200B\u200Bb", 0)]
    public void SymbolsAreWhatIsNoLetterDigitOrEmoji(string message, int symbols) => Assert.Equal(symbols, Of(message).Symbols);

    [Theory]
    [InlineData("👨‍👩‍👧‍👦", 1)]
    [InlineData("🇧🇷🇩🇪", 2)]
    [InlineData("👍🏽 1️⃣ ❤️ ❤ ⭐", 5)]
    [InlineData("no emotes at all", 0)]
    public void EmojiCountAsEmotes(string message, int emotes) => Assert.Equal(emotes, Of(message).Emotes);

    [Fact]
    public void EmotesAreNeitherLettersNorSymbols()
    {
        var shape = Of("LUL ok LUL", (0, 3), (7, 3));
        Assert.Equal((2, 0, 2), (shape.Letters, shape.Capitals, shape.Emotes));
    }

    [Fact]
    public void PlacesOutsideTheMessageDoNoHarm() => Assert.Equal(2, Of("hi", (-4, 3), (1, 5000)).Emotes);
}
