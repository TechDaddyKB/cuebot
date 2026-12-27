using System.Collections.Frozen;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// Tells code the streamer wrote or changed from the standard code every widget of the other bot is saved with. Cuebot only
/// knows the SHA-256 of the standard code, for the versions that could be worked out. Code of any other version counts as
/// the streamer's own, which is the safe side: it is kept and stays off.
/// </summary>
internal static class StandardWidgetCode
{
    private static readonly string[] Panes = ["HTML", "CSS", "Javascript"];

    /// <summary>The panes of a widget with code that is not the standard code of its type.</summary>
    public static IReadOnlyList<string> Own(SourceWidget widget)
    {
        var item = widget.Fields.Map("Item");
        var type = widget.Type?.Number ?? -1;
        return [.. Panes.Where(p => !string.IsNullOrWhiteSpace(item.Text(p))
            && !(widget.CodeHashes.TryGetValue(p, out var hash) && Known.Contains((type, p, hash))))];
    }

    // One line per type: its number, then the digests of each pane.
    private const string List = """
        0 HTML 7201fba614317bb0410f059f20ae0a3aa18d7d3422ecbf6bf6ee3bfd322e1afc CSS 016b1c1bd37a5a73bb1eeace238d763014842af645d167d541c9c804cdc01853 Javascript 92f53bd321f5128a1db7cf03c093106fede3781f2aae0eeaf95155dd41c76cba
        1 HTML bac5637a2e8de27cb97c15db117f959524de31d788058f487c8c1e2a499c0f77 CSS 98ce6b4052e0a6c7ecd34458e288e5ac5ddaa95d75bf0e9b92086e375b9734e9 Javascript 73b756b56e09868ad12646ea9f837b74b552cf69d7a9f24c223a978ad7c04eb0
        2 HTML 01527c75d05742c88ba7c76bff8fe5845d83a82c4c98db5744d17ceb068dfd1c CSS fc68531c935506fa5036fb24c6373c980c93bf334fcb0c16089251093e268c56 Javascript 6721e5a494ca918daa450e81da54dc139e0894afaf101bdfaf26414038613f1b
        3 HTML 494315773b32b47a31002d06f8928a72571f47eb7444ad43745ca3dd50815ef3 CSS d63ad359beb22bc3d62f6f685881bcdced33bb349f5209f7420af69d066b3520 Javascript b5918709f263376232ed0367cb962d7a90a4abdbda5ae936db0e2c66928f4d95
        4 HTML - CSS - Javascript df8202ea00489463993c36812175f64a23fbe4152a8b36b673535706e265d3bb 16e9ce942234035a918ef5f8b5added24de5167d15a8d0852487c01f8407f546
        8 HTML 7201fba614317bb0410f059f20ae0a3aa18d7d3422ecbf6bf6ee3bfd322e1afc CSS 016b1c1bd37a5a73bb1eeace238d763014842af645d167d541c9c804cdc01853 Javascript 03515b2682948b0c9bb65c60cebf6033dfb22d56a8171b935d2f686147d43b72
        9 HTML cf652b822be0797dffb7fcaa409d3cc7f44a028ec0360f4a0553417c69b844b4 CSS dab05fa7822d974a0cb85da09ab938cfd9fa1aa6f1967399444c95488e96044d Javascript c68fe67ef44ad65be50fd79c819c34c67e2549e78990d46817cbb21ef81d03da 47ac12a5b40edb7eccadf9b8efbffb93896c765025fdd7e19326e734f8606bb5 368771010977462443def0817e7f18f765e8be6883a6229568aca1b4de279962 e88a7822d0770bbe19c23e4bdcdda7a27861910024656ab2299d522185ba4713
        10 HTML 27ca39e0023c87afeb43d2583c7ce286cbdd8f3dfce05a273078e49c1497e4b2 CSS 85adbac78b1528383a47b35b684970703a1307c7ea3a4f508359118a050ebcd6 Javascript 48cfc45617901379e345e9c781b0d941ab8cbc1ed3599ad60bf01d7dc887818a b07a0942a89d30e1a0b0cf8525fa22333da65b76f8f434440bed4daf8cbb7355
        11 HTML 77c9efb251311aba6e6c906fcd58091d8b9cd82919baeafc7b5e4f85890720ed CSS 7057adb22b5ee7a4d7d30da1701aff8fc6837f88379e71edaf720160fe2c802b Javascript a9a849c3fe596ef7901897d0f8d7cde185948a9aca9236f0b978326187aae629 b889db0e1db895444f5de4c4cc7ac41dc177049a797ae7645b5176c441376d87
        12 HTML fb400d08fc33ec421646a8123636f75d3a4a5534a648991706546f9a8fbbb8a5 CSS 23fbf256129328a6e227cb4a7121ad77982564f697a2cb50ce387e3a2b704395 Javascript d09d4bb0a35d94c3a6daaca63ba081894fc1ce59b73655287d3767cdb7da9e4b 7bf47d7ff4e63ace82eb13b0d2b79951c2e36f68a6e78722b0b21b31c0bdb3c4 a1f6bf0a9e9cd7b2c4bc7c27b19d65dcb548aea786ab747ad759703928df0a3d 00a7ab79110634f67db840e84d34980a39e91abbc5b67df76587ced24fd760f3 f9bf0357bf78c991c26ff1438df27a53a84bf43494fff070bfa840663f70e3d8 c10dcaec3e8933f777aa416e7c6214a83d3b4ce73da8d040994c87473fa7c5e2 7088844e6b78ba55e6addc81118d0d27a0001dafc1023ae22b9ef22f284f49dc
        13 HTML 6262d5ac4c49937f5fdee819f60a9719ed688b0a0c2485248f7c0a38f996e041 CSS 2182425f8d42a6d7e0f4bdee352cc73c2284a4b9d6d88a3efc83ad2c5f4607d1 Javascript 948346dc0b6866dfd5fcde9938fc06f598a77872839062699475ac9b2d3b0219 be118ec312d03e0697a6225ae706ebfa9ccc604f63ea78871a1ba359c2be0e55
        14 HTML eb87a941ea50930251c654ad416f22e1aa2509f9cdf4899557ecf1c94130cd02 CSS a8dcf94916d180069ea62a24bc6bc2b0142669f250da1ae64c94772bcf99128f Javascript d09084252242f3d1449f7537e7b79939070aa6cbe43be15ba80f34a6ba1222fa
        15 HTML e6231712ba6f017982316306f0e2b736ba22652f2ff7acd59c40bce5924bdd84 CSS 26e5ae821951d01508cd8b2b21f5bdf841b3b8515f6629785f77ba0355d0f74f Javascript 5ef65fddbd5a48cbabe928274ca9768ceec0eb976c9478f1b55618a52be82ecb
        16 HTML e6231712ba6f017982316306f0e2b736ba22652f2ff7acd59c40bce5924bdd84 CSS 26e5ae821951d01508cd8b2b21f5bdf841b3b8515f6629785f77ba0355d0f74f Javascript 85f436b0a1d1e51d75c72f400eb189255ef47f98caaf8437af7bca6b3ab3c8e6
        17 HTML c5d6b7cd32ad26198bd5448ae5aa206a20472b28aafc7c0f59c35d679866642a CSS 016b1c1bd37a5a73bb1eeace238d763014842af645d167d541c9c804cdc01853 Javascript 07e973d1fa016206e30fe2f39bee992d8cd39eb70ad624f6364a5c936399ca81 521859e7de6bd24c484abdb7a3731304c146ce4bc513cea4aa3d033aaee1b111
        19 HTML c9191dcb5da35fe23520991fc0e1f92e7e88c22c40394f44c764cbfa360640ee CSS 3e4d832fc56ff375320fce98fa627a3eed1f9661801a5274e9abfd676300cc43 Javascript 9da6c1197744d24139aa5791af948babd77d64678d4a20d4ed67b787c8a439ae
        20 HTML 42903821eec37ae99472402ed99f70aa845605597148e9597e4079b2322ce769 CSS c3ebb0e533ce02336227cb5f43046745aec263a0656d6fa2ad1b1d060327256e Javascript d6ced61eb31f6c80f20a5b854e8ccdd21455c0f63db685f86686cbb6087e89eb b274a89927831b2c53ab1cf7b7662a9c024aea789590cc3721e0eb681c574e0b
        999 HTML 0d2862c32498899d6a1701056406bd3d15bc8cc383141ae2b96cdbbcbcc12829 CSS d54883965f31cf6a80f55b2d20d7f6d3ba10caee190385bebbbfbbc88e3e3131 Javascript 7ec9a73eac82d98b8eae745723ca29c6f36fb94d2f6b00d788d11f107ad47a3f 74001162c67463a1093e5409115e25d05c50914dbd17b17a013158fbce17b24d
        """;

    private static readonly FrozenSet<(long Type, string Pane, string Hash)> Known = Read().ToFrozenSet();

    private static IEnumerable<(long Type, string Pane, string Hash)> Read()
    {
        foreach (var line in List.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var type = long.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture);
            var pane = "";
            foreach (var word in words.Skip(1))
                if (Panes.Contains(word)) pane = word;
                else if (word != "-") yield return (type, pane, word);
        }
    }
}
