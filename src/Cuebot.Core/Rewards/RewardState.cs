namespace Cuebot.Core.Rewards;

/// <summary>What Cuebot itself keeps about a reward of a platform: its group and redemption counters (reset when the stream goes online unless persisted).</summary>
public class RewardState
{
    /// <summary>Reward group name for the group sub-actions; empty means "not configured".</summary>
    public string Group { get; set; } = "";

    public bool PersistCounter { get; set; }
    public bool PersistUserCounter { get; set; }
    public int Counter { get; set; }
    public Dictionary<string, int> UserCounters { get; set; } = new(StringComparer.Ordinal);
}
