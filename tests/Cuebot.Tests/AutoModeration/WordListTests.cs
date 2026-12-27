using System.Diagnostics;
using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.Tests.AutoModeration;

public class WordListTests
{
    /// <summary>Harmless stand-ins and mild words: whole words, a part of a word, a phrase, other languages.</summary>
    private static readonly string[] Entries =
        ["ass", "shit", "cunt", "*zorp*", "buy followers", "free * now", "ano", "schwul", "cum", "дурак", "ανοητος", "笨蛋", "كلب", "🖕", "noob*"];

    private static string? Find(string message, bool tricks = true, params string[] allowed)
    {
        var words = MessageWords.Of(message, tricks);
        return new WordList(Entries).Find(words, new WordList(allowed).Cover(words));
    }

    [Theory]
    [InlineData("I grew up in Scunthorpe")]
    [InlineData("first class assassin, passing the grass")]
    [InlineData("feliz año nuevo!")]
    [InlineData("es ist so schwül heute")]
    [InlineData("mình bị cúm rồi")]
    [InlineData("the A55 is closed again")]
    [InlineData("привет, как дела? сегодня хороший стрим")]
    [InlineData("καλησπέρα σε όλους")]
    [InlineData("สวัสดีครับ วันนี้เล่นอะไร")]
    [InlineData("आज का स्ट्रीम बहुत अच्छा है")]
    [InlineData("مرحبا بالجميع")]
    [InlineData("今日もよろしくお願いします")]
    [InlineData("👨‍👩‍👧‍👦 🇧🇷 ❤️ gg")]
    [InlineData("L O L")]
    [InlineData("a s I said")]
    [InlineData("@shitake_fan hello")]
    [InlineData("sooooo goooood")]
    [InlineData("buy more followers? no")]
    [InlineData("1337 45 5h17 2024")]
    [InlineData("Snoobar")]
    [InlineData("")]
    [InlineData("   ")]
    public void GoodMessagesPass(string message) => Assert.Null(Find(message));

    [Theory]
    [InlineData("you ass", "ass")]
    [InlineData("SHIT!", "shit")]
    [InlineData("s h i t", "shit")]
    [InlineData("s.h.i.t", "shit")]
    [InlineData("sh1t", "shit")]
    [InlineData("$h!t", "shit")]
    [InlineData("a$$", "ass")]
    [InlineData("@ss", "ass")]
    [InlineData("shiiiiiit", "shit")]
    [InlineData("assssss", "ass")]
    [InlineData("shіt", "shit")]                  // Cyrillic і
    [InlineData("ｓｈｉｔ", "shit")]
    [InlineData("𝖘𝖍𝖎𝖙", "shit")]
    [InlineData("🅂🄷🄸🅃", "shit")]
    [InlineData("🆂🅷🅸🆃", "shit")]
    [InlineData("s\u200Bh\u200Di\u2060t", "shit")]
    [InlineData("s\u00ADhit", "shit")]
    [InlineData("s\u0337\u0321h\u0336i\u0335\u0322t\u0334\u0301\u0302", "shit")]
    [InlineData("\u202Eshit", "shit")]
    [InlineData("superzorping", "*zorp*")]
    [InlineData("superz0rping", "*zorp*")]
    [InlineData("Buy   Followers here", "buy followers")]
    [InlineData("buy-followers", "buy followers")]
    [InlineData("bu\u0443 f0llowers", "buy followers")]
    [InlineData("free skins now", "free * now")]
    [InlineData("noobs", "noob*")]
    [InlineData("ты дурак", "дурак")]
    [InlineData("你是笨蛋吗", "笨蛋")]
    [InlineData("يا كلب", "كلب")]
    [InlineData("gg 🖕🏽", "🖕")]
    public void BadMessagesAreFound(string message, string entry) => Assert.Equal(entry, Find(message));

    [Theory]
    [InlineData("s h i t")]
    [InlineData("sh1t")]
    [InlineData("shiiiiit")]
    public void TricksCanBeTurnedOff(string message) => Assert.Null(Find(message, tricks: false));

    [Fact]
    public void AllowedWordsWin()
    {
        Assert.Null(Find("superzorping", true, "superzorping"));
        Assert.Equal("*zorp*", Find("superzorping and zorp", true, "superzorping"));
        Assert.Null(Find("buy followers club", true, "buy followers club"));
    }

    [Fact]
    public void RussianAndLatinEntriesDoNotMix()
    {
        // "сор" is Russian for litter; its letters look like "cop".
        Assert.Null(new WordList(["cop"]).Find(MessageWords.Of("сор", true)));
        Assert.Equal("сор", new WordList(["сор"]).Find(MessageWords.Of("сop", true)));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("***")]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("* *")]
    [InlineData("\u200B")]
    public void AnEntryThatFitsEverythingIsLeftOut(string entry)
    {
        var list = new WordList([entry, null!]);
        Assert.True(list.IsEmpty);
        Assert.Null(list.Find(MessageWords.Of("hello there *", true)));
    }

    [Fact]
    public void HalfCharactersAndControlSignsDoNoHarm()
    {
        foreach (var text in new[] { "\uD83D", "\uDE00 \uD83D shi\uD83Dt", "\0\u0001\u0007", new string('\u0301', 3000), "\uFFFF\uFFFE" })
            Assert.Null(Find(text));
    }

    [Fact]
    public void NoCodePointBreaksTheCleaning()
    {
        for (var i = 0; i <= 0x10FFFF; i += 256)
            ChatText.Clean(string.Concat(Enumerable.Range(i, 256).Where(c => c is < 0xD800 or > 0xDFFF).Select(char.ConvertFromUtf32)));
    }

    [Fact]
    public void Wildcard_entries_are_not_split_again_for_every_word()
    {
        var list = new WordList(Enumerable.Range(0, WordList.MaxEntries)
            .Select(i => "*ab*" + string.Join("*", i.ToString(System.Globalization.CultureInfo.InvariantCulture).ToCharArray())));
        var message = MessageWords.Of(string.Concat(Enumerable.Repeat("ab ", 660)), true);
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Null(list.Find(message));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 2_000_000);
    }

    [Fact]
    public void LongHostileMessagesTakeNoTime()
    {
        var list = new WordList(Enumerable.Range(0, WordList.MaxEntries).Select(i => i % 2 == 0 ? $"word{i}" : $"*a*a*a*b{i}*"));
        var texts = new[]
        {
            new string('a', 100_000), string.Concat(Enumerable.Repeat("a ", 50_000)), string.Concat(Enumerable.Repeat("aaab", 20_000)),
            string.Concat(Enumerable.Repeat("a1$", 20_000)), string.Concat(Enumerable.Repeat("\uFDFA", 20_000)),
        };
        foreach (var text in texts) list.Find(MessageWords.Of(text, true));   // compile first
        var watch = Stopwatch.StartNew();
        foreach (var text in texts) list.Find(MessageWords.Of(text, true));
        Assert.True(watch.ElapsedMilliseconds < 2000, $"{watch.ElapsedMilliseconds} ms");
    }
}
