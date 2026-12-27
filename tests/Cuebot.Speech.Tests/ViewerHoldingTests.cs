using Cuebot.Core.Users;

namespace Cuebot.Speech.Tests;

/// <summary>What the voice settings tell the monthly YouTube check.</summary>
public sealed class ViewerHoldingTests
{
    [Fact]
    public void A_chosen_setting_is_worth_keeping_and_a_new_name_reaches_only_its_platform()
    {
        var users = SpeechUserDirectory.InMemory();
        users.GetOrAdd("youtube", "UC1", "Plain");
        users.Update("youtube", "UC2", "Old", u => u.Nickname = "Oldie");
        users.Update("twitch", "UC2", "Old", u => u.Ignored = true);
        IViewerDataStore store = users;

        Assert.Equal([("UC1", false), ("UC2", true)], store.Holdings("youtube").Select(h => (h.UserId, h.WorthKeeping)));

        store.Rename("youtube", new Dictionary<string, ViewerName> { ["UC2"] = new("New", "@new") });
        Assert.Equal("New", users.Find("youtube", "UC2", null)!.UserName);
        Assert.Equal("Old", users.Find("twitch", "UC2", null)!.UserName);
        Assert.Equal("Oldie", users.Find("youtube", "UC2", null)!.Nickname);   // the streamer's own words stay
    }
}
