using System.Globalization;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Who the viewer ids in the history tables are, from users.dat and the names in the tables themselves.</summary>
internal sealed class StreamerBotPeople
{
    /// <summary>Streamer.bot's role number of the streamer.</summary>
    private const int Broadcaster = 4;

    private readonly Dictionary<(string Platform, string Id), (string Name, DateTimeOffset? Active, bool Streamer)> _people = [];

    public StreamerBotPeople(StreamerBotSource source)
    {
        foreach (var user in SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Users), "users")))
        {
            if (SbJson.Str(user, "id") is not { Length: > 0 } id || SbJson.Str(user, "type") is not { Length: > 0 } platform) continue;
            var name = SbJson.Str(user, "display") is { Length: > 0 } display ? display : SbJson.Str(user, "name") ?? "";
            // A viewer who never wrote has the year 1.
            DateTimeOffset? active = DateTimeOffset.TryParse(SbJson.Str(user, "lastActive"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) && at.Year > 1 ? at : null;
            _people[(platform.ToLowerInvariant(), id)] = (name, active, SbJson.Int(user, "role") == Broadcaster);
        }
    }

    /// <summary>A name a table holds; the viewer list knows it better when it has one.</summary>
    public void Learn(string platform, string id, string name)
    {
        if (id.Length == 0 || name.Length == 0) return;
        if (!_people.TryGetValue((platform, id), out var known)) _people[(platform, id)] = (name, null, false);
        else if (known.Name.Length == 0) _people[(platform, id)] = known with { Name = name };
    }

    /// <summary>"" when nobody knows.</summary>
    public string Name(string platform, string id) => _people.GetValueOrDefault((platform, id)).Name ?? "";

    public DateTimeOffset? LastActive(string platform, string id) => _people.GetValueOrDefault((platform, id)).Active;
    public bool IsStreamer(string platform, string id) => _people.GetValueOrDefault((platform, id)).Streamer;
}
