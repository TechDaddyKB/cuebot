using System.Text.Json.Nodes;
using Cuebot.Core.Users;

namespace Cuebot.Core.Overlays.Session;

/// <summary>The names in the overlays' saved lists. Counts and amounts never change when someone is forgotten.</summary>
public sealed partial class SessionDataStore
{
    /// <summary>Totals types only YouTube sends, so a name in them is always a YouTube viewer.</summary>
    private static readonly string[] YouTubeTypes = ["superchat", "jewels"];

    string IViewerDataStore.Name => "overlay lists";

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return Data.Events.Where(e => e.Name.Length > 0 && string.Equals(e.Service, platform, StringComparison.OrdinalIgnoreCase))
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(g => new ViewerHolding("", g.Key, false, Written: g.Max(e => e.Time))).ToArray();
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var known = new Dictionary<(string, string), bool>();
        lock (_gate)
        {
            // Names in the event list, in the leaderboards by event; then the same names left in the lists.
            foreach (var e in Data.Events)
            {
                if (e.Name.Length > 0 && Matches(e.Service, e.Name))
                {
                    names.Add(e.Name);
                    var totals = Totals(e.Type);
                    Apply(e, -1, exclude: e.Id);
                    e.Name = "";
                    Apply(e, +1);
                    totals();
                }
                Blank(e.Event, e.Service);
            }
            foreach (var entry in Data.Recents) Blank(entry, null);
            foreach (var (type, t) in Data.Types)
            {
                foreach (var entry in t.Recent) Blank(entry, null);
                if (t.Latest is { } latest) Blank(latest, null);
                if (!YouTubeTypes.Contains(type)) continue;
                // From before the event list: these types have no other platform.
                foreach (var top in t.TopDonation.Values)
                    if (Text(top, "name") is { Length: > 0 } name && Matches(ViewerData.YouTube, name)) Clear(top, "name");
                foreach (var name in t.Donators.Values.SelectMany(d => d.Keys).Concat(t.SessionUsers.Keys).Distinct().ToArray())
                {
                    if (!Matches(ViewerData.YouTube, name)) continue;
                    foreach (var donators in t.Donators.Values) donators.Remove(name);
                    t.SessionUsers.Remove(name);
                    names.Add(name);
                }
            }
            if (names.Count > 0) Save();
        }
        if (names.Count > 0) Notify();
        return names.Count;

        bool Matches(string service, string name) =>
            known.TryGetValue((service, name), out var yes) ? yes : known[(service, name)] = service.Length > 0 && match(new ViewerRef(service, "", name));

        void Blank(JsonObject entry, string? service)
        {
            service ??= Text(entry, "service");
            if (Text(entry, "name") is { Length: > 0 } name && Matches(service, name))
            {
                names.Add(name);
                foreach (var key in new[] { "name", "displayName", "message" }) Clear(entry, key);
            }
            if (Text(entry, "sender") is { Length: > 0 } sender && Matches(service, sender))
            {
                names.Add(sender);
                Clear(entry, "sender");
            }
        }
    }

    /// <summary>The counts of a type as they are now; calling the result puts them back.</summary>
    private Action Totals(string type)
    {
        var t = Type(type);
        var tallies = new[] { t.Session, t.Week, t.Month, t.Total }.Select(x => (Tally: x, x.Count, x.Amount)).ToArray();
        var kinds = new Dictionary<string, long>(t.SubscriberKinds);
        return () =>
        {
            foreach (var (tally, count, amount) in tallies) (tally.Count, tally.Amount) = (count, amount);
            t.SubscriberKinds = kinds;
        };
    }

    private static string Text(JsonObject entry, string key) => entry[key] is JsonValue v && v.TryGetValue<string>(out var text) ? text : "";

    private static void Clear(JsonObject entry, string key)
    {
        if (entry.ContainsKey(key)) entry[key] = "";
    }
}
