using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>
/// What a saved voice name of the other bot says: its language and whether it is a woman's or a man's voice. Both are
/// empty when the name does not say. The tables are public facts about the voices of each service.
/// </summary>
internal static partial class SourceVoices
{
    public const string Female = "Female", Male = "Male";

    // The browser voice service names its voices "<language> Female" or "<language> Male".
    private static readonly Dictionary<string, string> Browser = Pairs(
        "Afrikaans=af-ZA;Albanian=sq;Arabic=ar;Armenian=hy;Australian=en-AU;Bangla Bangladesh=bn-BD;Bangla India=bn-IN;Bosnian=bs;"
        + "Brazilian Portuguese=pt-BR;Catalan=ca;Chinese (Hong Kong)=zh-HK;Chinese=zh-CN;Chinese Taiwan=zh-TW;Croatian=hr;Czech=cs;Danish=da;"
        + "Deutsch=de-DE;Dutch=nl-NL;Esperanto=eo;Estonian=et;Fallback UK=en-GB;Filipino=fil;Finnish=fi;French Canadian=fr-CA;French=fr-FR;"
        + "Greek=el;Hindi=hi;Hungarian=hu;Icelandic=is;Indonesian=id;Italian=it;Japanese=ja;Korean=ko;Latin=la;Latvian=lv;Macedonian=mk;"
        + "Moldavian=ro-MD;Montenegrin=sr-ME;Nepali=ne;Norwegian=nb;Polish=pl;Portuguese=pt-PT;Romanian=ro;Russian=ru;Serbian=sr;"
        + "Serbo-Croatian=hr;Sinhala=si;Slovak=sk;Spanish=es-ES;Spanish Latin American=es-419;Swahili=sw;Swedish=sv;Tamil=ta;Thai=th;"
        + "Turkish=tr;UK English=en-GB;Ukrainian=uk;US English=en-US;Vietnamese=vi;Welsh=cy");

    private static readonly Dictionary<string, (string Language, string Gender)> Polly = Voices(
        "Aditi=en-IN F;Amy=en-GB F;Aria=en-NZ F;Arthur=en-GB M;Astrid=sv-SE F;Ayanda=en-ZA F;Bianca=it-IT F;Brian=en-GB M;Camila=pt-BR F;"
        + "Carla=it-IT F;Carmen=ro-RO F;Celine=fr-FR F;Chantal=fr-CA F;Conchita=es-ES F;Cristiano=pt-PT M;Dora=is-IS F;Emma=en-GB F;"
        + "Enrique=es-ES M;Ewa=pl-PL F;Filiz=tr-TR F;Gabrielle=fr-CA F;Geraint=en-GB M;Giorgio=it-IT M;Gwyneth=cy-GB F;Hans=de-DE M;"
        + "Ines=pt-PT F;Ivy=en-US F;Jacek=pl-PL M;Jan=pl-PL F;Joanna=en-US F;Joey=en-US M;Justin=en-US M;Karl=is-IS M;Kendra=en-US F;"
        + "Kevin=en-US M;Kimberly=en-US F;Lea=fr-FR F;Liv=nb-NO F;Lotte=nl-NL F;Lucia=es-ES F;Lupe=es-US F;Mads=da-DK M;Maja=pl-PL F;"
        + "Marlene=de-DE F;Mathieu=fr-FR M;Matthew=en-US M;Maxim=ru-RU M;Mia=es-MX F;Miguel=es-US M;Mizuki=ja-JP F;Naja=da-DK F;"
        + "Nicole=en-AU F;Olivia=en-AU F;Penelope=es-US F;Raveena=en-IN F;Ricardo=pt-BR M;Ruben=nl-NL M;Russell=en-AU M;Salli=en-US F;"
        + "Seoyeon=ko-KR F;Takumi=ja-JP M;Tatyana=ru-RU F;Vicki=de-DE F;Vitoria=pt-BR F;Zeina=ar F;Zhiyu=zh-CN F");

    private static readonly Dictionary<string, (string Language, string Gender)> Windows = Voices(
        "David=en-US M;Zira=en-US F;Mark=en-US M;Hazel=en-GB F;George=en-GB M;Susan=en-GB F;Hedda=de-DE F;Katja=de-DE F;Stefan=de-DE M;"
        + "Hortense=fr-FR F;Julie=fr-FR F;Paul=fr-FR M;Helena=es-ES F;Laura=es-ES F;Pablo=es-ES M;Sabina=es-MX F;Raul=es-MX M;"
        + "Elsa=it-IT F;Cosimo=it-IT M;Maria=pt-BR F;Daniel=pt-BR M;Huihui=zh-CN F;Kangkang=zh-CN M;Yaoyao=zh-CN F;Haruka=ja-JP F;"
        + "Ayumi=ja-JP F;Ichiro=ja-JP M;Heami=ko-KR F;Irina=ru-RU F;Pavel=ru-RU M;Paulina=pl-PL F");

    // Microsoft's neural voices, by the name between the language and "Neural".
    private static readonly HashSet<string> NeuralFemale = Words(
        "Achara Adri Alina Amal Amala Amina Andrea Aria Ariane Asilia Athina Ava Belkys Camila Catalina Charline Christel Clara Colette "
        + "Dalia Dena Denise Elena Elvira Emel Emily Emma Ezinne Fatima Fenna Francisca Gabrijela Gadis HiuGaai HiuMaan HoaiMy HsiaoChen "
        + "HsiaoYu Iman Imani Ingrid Isabella Jenny Joana Kalina Karina Karla Katja Laila Layla Leah Leni Libby Lorena Luna Margarita Maria "
        + "Marta Maryam Mekdes Michelle Molly Nanami Natasha Neerja Noemi Noora Noura Pallavi Paloma Paola Pernille Petra Polina Premwadee "
        + "Ramona Rana Raquel Reem Rehema Rosa Salma Salome Sana Shruti Sofia Sofie Sonia SunHi Svetlana Swara Sylvie Tania Teresa Thalita "
        + "Uzma Valentina Viktoria Vlasta Xiaoxiao Xiaoyi Ximena Yan Yolanda Zariyah Zofia");

    private static readonly HashSet<string> NeuralMale = Words(
        "Abeo Ahmet Alex Alonso Alvaro Ameha Andres Andrew Antoine Antonin Antonio Ardi Arnaud Asad Borislav Brian Carlos Chilemba "
        + "Christopher Connor Conrad Daudi Diego Dmitry Duarte Elimu Emil Emilio Enric Eric Fabrice Federico Finn Gerard Giuseppe Gonzalo "
        + "Guy Hamdan Hamed Harri Hedi Henri Hyunsu InJoon Ismael James Jan Javier Jean Jeppe Jonas Jorge Juan Keita Liam Lorenzo Luis "
        + "Lukas Luke Maarten Madhur Manuel Marcelo Marek Mario Mateo Mattias Mitchell Moaz Mohan NamMinh Nestoras Niwat Prabhat Rami "
        + "Roberto Rodrigo Roger Rok Ryan Saleh Sam Sebastian Srecko Steffan Tamas Thierry Thomas Tomas Valluvar Victor WanLung Wayne "
        + "Willem William YunJhe Yunjian Yunxi Yunxia");

    private static readonly HashSet<string> ChirpFemale = Words("Achernar Aoede Autonoe Callirrhoe Despina Erinome Gacrux Kore Laomedeia Leda Pulcherrima Sulafat Vindemiatrix Zephyr");
    private static readonly HashSet<string> ChirpMale = Words("Achird Algenib Algieba Alnilam Charon Enceladus Fenrir Iapetus Orus Puck Rasalgethi Sadachbia Sadaltager Schedar Umbriel Zubenelgenubi");

    private static readonly HashSet<string> TikTokFemale = Words("en_us_001 en_au_001 de_001 br_003 br_004 id_001 jp_001 jp_003 jp_005 kr_003 BV074_streaming");
    private static readonly HashSet<string> TikTokMale = Words("en_us_006 en_us_007 en_us_009 en_us_010 en_uk_001 en_uk_003 en_au_002 fr_001 fr_002 de_002 es_002 es_mx_002 br_005 jp_006 kr_002 kr_004 BV075_streaming");

    [GeneratedRegex(@"^([a-z]{2,3}(?:-[A-Z]{2})?)(?:-[a-z]+)?-([A-Za-z]+?)(?:Multilingual|Expressive)?Neural$", RegexOptions.CultureInvariant)]
    private static partial Regex Neural();

    [GeneratedRegex(@"^([a-z]{2,3}-[A-Z]{2})-(?:Standard|Wavenet|Neural2|Journey|News|Studio|Polyglot|Casual|Chirp3?-HD|Chirp)-(\w+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Google();

    public static bool IsEdgeShaped(string voice) => Neural().IsMatch(voice);
    public static bool IsGoogleShaped(string voice) => Google().IsMatch(voice);

    /// <param name="service">The service name as the other bot's list has it, such as "ResponsiveVoice".</param>
    public static (string Language, string Gender) Read(string service, string voice)
    {
        switch (service)
        {
            case "ResponsiveVoice":
                var gender = voice.EndsWith(" " + Female, StringComparison.Ordinal) ? Female : voice.EndsWith(" " + Male, StringComparison.Ordinal) ? Male : "";
                return (Browser.GetValueOrDefault(gender.Length > 0 ? voice[..^(gender.Length + 1)] : voice, ""), gender);
            case "EdgeTTS" or "MicrosoftAzureSpeech" when Neural().Match(voice) is { Success: true } neural:
                var name = neural.Groups[2].Value;
                return (neural.Groups[1].Value, NeuralFemale.Contains(name) ? Female : NeuralMale.Contains(name) ? Male : "");
            case "GoogleCloudTTS" when Google().Match(voice) is { Success: true } google:
                var star = google.Groups[2].Value;
                return (google.Groups[1].Value == "cmn-CN" ? "zh-CN" : google.Groups[1].Value, ChirpFemale.Contains(star) ? Female : ChirpMale.Contains(star) ? Male : "");
            case "AmazonPolly":
                return Polly.GetValueOrDefault(voice.Split(':')[0], ("", ""));
            case "WindowsTextToSpeech" when voice.StartsWith("Microsoft ", StringComparison.Ordinal):
                return Windows.GetValueOrDefault(voice.Split(' ')[1], ("", ""));
            case "TikTokTTS":
                return (TikTokLanguage(voice), TikTokFemale.Contains(voice) || voice.Contains("_female_", StringComparison.Ordinal) ? Female
                    : TikTokMale.Contains(voice) || voice.Contains("_male_", StringComparison.Ordinal) ? Male : "");
            default:
                return ("", "");
        }
    }

    private static string TikTokLanguage(string voice)
    {
        ReadOnlySpan<(string Start, string Language)> starts =
        [
            ("en_us_", "en-US"), ("en_uk_", "en-GB"), ("en_au_", "en-AU"), ("en_", "en"), ("fr_", "fr-FR"), ("de_", "de-DE"), ("es_mx_", "es-MX"),
            ("es_male_", "es-MX"), ("es_female_", "es-MX"), ("es_", "es-ES"), ("br_", "pt-BR"), ("pt_", "pt"), ("id_", "id"), ("jp_", "ja"), ("kr_", "ko"), ("BV07", "vi"),
        ];
        foreach (var (start, language) in starts)
            if (voice.StartsWith(start, StringComparison.Ordinal)) return language;
        return "";
    }

    private static Dictionary<string, string> Pairs(string table) =>
        table.Split(';').Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

    private static Dictionary<string, (string, string)> Voices(string table) =>
        Pairs(table).ToDictionary(p => p.Key, p => (p.Value[..^2], p.Value[^1] == 'F' ? Female : Male), StringComparer.Ordinal);

    private static HashSet<string> Words(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
}
