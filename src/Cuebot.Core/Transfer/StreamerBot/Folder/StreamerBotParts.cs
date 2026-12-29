namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// Brings one kind of data out of a Streamer.bot folder that its export text does not have (viewers, counters, settings). Registered
/// as a service; every module can add its own. A part never signs in, connects, sends or runs anything, and never puts a viewer's
/// name, id or a password in a text, log or error.
/// </summary>
public interface IStreamerBotPart
{
    /// <summary>Its short, fixed name ("viewers").</summary>
    string Id { get; }

    /// <summary>Its place in the list and in the order of writing: variables 10, viewers 20, commands 30, quotes 40, rewards 50, support 60, connections 70, files 80.</summary>
    int Order { get; }

    /// <summary>Looks at the source and at Cuebot, and changes nothing. Null when the folder has none of it.</summary>
    StreamerBotPartPlan? Plan(StreamerBotSource source);
}

/// <summary>What a part would bring over. It is one line with a tick box in the preview.</summary>
public sealed class StreamerBotPartPlan
{
    /// <summary>"Viewers".</summary>
    public required string Title { get; init; }

    /// <summary>What comes over, in one plain sentence: "13,937 viewers: names, first and last message, roles."</summary>
    public required string Text { get; init; }

    /// <summary>How many of them Cuebot already has with something else in it. <see cref="StreamerBotWrite.Replace"/> decides about those.</summary>
    public int Clashes { get; init; }

    /// <summary>What is left out or needs the user, one sentence each. Nothing is left out without a line here.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>The user's choice.</summary>
    public bool Include { get; set; } = true;

    /// <summary>
    /// Writes it and saves it to disk. Importing twice must not count anything twice. When it fails it puts back its own changes and
    /// throws; otherwise it returns how to put them back when a later part fails.
    /// </summary>
    public required Func<StreamerBotWrite, Task<StreamerBotPartDone>> Write { get; init; }

    /// <summary>The <see cref="IStreamerBotPart.Id"/>; the import fills it in.</summary>
    public string PartId { get; internal set; } = "";
}

/// <summary>What a part gets when it writes.</summary>
public sealed class StreamerBotWrite
{
    /// <summary>Where Cuebot has a different value already: true takes Streamer.bot's, false leaves Cuebot's.</summary>
    public required bool Replace { get; init; }

    /// <summary>Streamer.bot id of an action, command, timer or queue → the id it has in Cuebot now. An item that stayed out is not in it.</summary>
    public required IReadOnlyDictionary<Guid, Guid> Ids { get; init; }

    /// <summary>The actions of this import as they were written, for parts that have to point them somewhere else.</summary>
    public required IReadOnlyCollection<Guid> Actions { get; init; }

    public CancellationToken Cancel { get; init; }
}

/// <param name="Lines">What happened, one plain sentence each.</param>
/// <param name="Undo">Puts everything back as it was, saved to disk.</param>
/// <param name="ToDo">What the user still has to do, one plain sentence each ("Connect OBS on ...").</param>
public sealed record StreamerBotPartDone(IReadOnlyList<string> Lines, Func<Task> Undo, IReadOnlyList<string>? ToDo = null);
