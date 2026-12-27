using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Users;

namespace Cuebot.Core.Overlays.Wheels;

public sealed partial class WheelService
{
    string IViewerDataStore.Name => "wheel spins";

    private IEnumerable<WheelCheck> Unsettled => _file.Value.Values.SelectMany(s => s.Checks ?? []);

    private IEnumerable<(Guid Wheel, Request Entry)> Viewers() => _file.Value.SelectMany(pair =>
        pair.Value.Queue.Append(pair.Value.Spin?.Request).OfType<Request>()
            .Concat((pair.Value.Checks ?? []).Select(c => new Request(c.Result.Id, c.Result.Actor)))
            .Where(r => r.Actor != Anonymous).Select(r => (pair.Key, r)));

    public IEnumerable<ViewerHolding> Holdings(string platform)
    {
        lock (_gate) return Viewers().Where(v => v.Entry.Actor.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase))
            .Select(v => Unsettled.FirstOrDefault(c => c.Result.Id == v.Entry.Id) is { } check
                ? new ViewerHolding(v.Entry.Actor.UserId, v.Entry.Actor.UserName, false, Written: check.At)
                : new ViewerHolding(v.Entry.Actor.UserId, v.Entry.Actor.UserName, true)).ToArray();
    }

    public JsonNode? Export(IReadOnlyList<ViewerRef> accounts)
    {
        lock (_gate)
        {
            var rows = Viewers().Where(v => accounts.Any(a => ViewerData.Same(v.Entry.Actor, a.Platform, a.UserId, a.UserName)))
                .Select(v => new { wheel = v.Wheel, spin = v.Entry.Id, v.Entry.Actor }).ToArray();
            return rows.Length == 0 ? null : JsonSerializer.SerializeToNode(rows, JsonSerializerOptions.Web);
        }
    }

    public int Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var actors = Viewers().Select(v => v.Entry.Actor).Distinct().Where(match).ToHashSet();
            if (actors.Count == 0) return 0;
            Request Strip(Request r) => actors.Contains(r.Actor) ? r with { Actor = Anonymous } : r;
            _file.ReplaceNow(_file.Value.ToDictionary(p => p.Key, p => p.Value with
            {
                Queue = p.Value.Queue.Select(Strip).ToArray(),
                Checks = p.Value.Checks?.Where(c => !actors.Contains(c.Result.Actor)).ToArray(),
                Spin = p.Value.Spin is { } spin ? spin with { Request = Strip(spin.Request) } : null,
            }));
            return actors.Count;
        }
    }
}
