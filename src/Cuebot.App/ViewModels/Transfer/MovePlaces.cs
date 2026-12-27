using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>Where in Cuebot a task of the to-do list is done.</summary>
/// <param name="Page">The title of the page.</param>
/// <param name="Card">A card on it, or null for the whole page.</param>
public sealed record MovePlace(string Page, string? Card = null)
{
    private const string Apps = "OBS & Stream Apps";

    public static MovePlace Actions { get; } = new("Actions");

    /// <summary>The viewers who wait: a part of the import page itself.</summary>
    public static MovePlace WaitingList { get; } = new("the list");

    // Looked for in the text of the task, in this order. The texts are Cuebot's own.
    private static readonly (string Words, MovePlace Place)[] Words =
    [
        ("in the waiting list", WaitingList), ("in the imported actions", Actions), ("Points page", new("Points")), ("Users page", new("Users & Groups")), ("YouTube viewers", new("YouTube", "youtube.connection")),
        ("hotkey", new("Hotkeys")), ("overlay widgets", new(OverlaysViewModel.PageTitle)), ("counters", new("Variables")), ("OBS", new(Apps, "obs.connection")),
        ("Streamlabs Desktop", new(Apps)), ("Twitch", new("Twitch")), ("Kick", new("Kick")), ("YouTube", new("YouTube")), ("Rumble", new("Rumble")),
        ("Streamlabs", new("Donations")), ("StreamElements", new("Donations")), ("Tipeee", new("Donations")), ("DonorDrive", new("Donations")),
        ("Patreon", new("Webhooks", "webhooks.patreon")), ("Discord", new("Apps & devices", "discord.connect")),
        ("Polly", new(SpeechViewModel.PageTitle)), ("Azure", new(SpeechViewModel.PageTitle)), ("Google Cloud", new(SpeechViewModel.PageTitle)),
        ("TTS Monster", new(SpeechViewModel.PageTitle)),
    ];

    /// <summary>Null when there is no page for it, or Cuebot cannot tell which.</summary>
    public static MovePlace? Of(ImportToDoItem task)
    {
        // "Read each OBS step" is about the steps, not about OBS.
        if (task.Kind == MoveTaskKind.Review && task.Text.Contains(" step", StringComparison.Ordinal)) return Actions;
        if (Array.Find(Words, w => task.Text.Contains(w.Words, StringComparison.OrdinalIgnoreCase)) is { Place: { } place }) return place;
        return task.Kind switch
        {
            MoveTaskKind.Review or MoveTaskKind.PickFile => Actions,
            MoveTaskKind.WebLinks => new("Webhooks"),
            _ => null,
        };
    }

    internal static IEnumerable<MovePlace> All => Words.Select(w => w.Place).Where(p => p != WaitingList).Append(Actions).Append(new("Webhooks"));
}
