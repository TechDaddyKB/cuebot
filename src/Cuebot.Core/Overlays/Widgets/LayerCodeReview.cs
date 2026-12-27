using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Cuebot.Core.Overlays.Widgets;

/// <summary>
/// The saved review of a widget whose code came with an import. Its code does not run until the streamer approves it, and
/// not again when it is changed outside Cuebot's editor after that. Widgets without one are never locked.
/// </summary>
public sealed class CodeReview
{
    /// <summary>What was approved, by <see cref="LayerCodeReview.HashOf"/> of the code as it was then; null when nothing was. JSON: "approved".</summary>
    public string? Approved { get; set; }
}

/// <summary>A layer's code to show as text, and whether it waits for approval.</summary>
/// <param name="Hash">Stands for exactly this code; approving it approves nothing else.</param>
public sealed record ReviewedCode(WidgetCode Code, string Hash, bool NeedsApproval);

/// <summary>
/// The one check that decides whether a layer's code may be sent to a page that runs it. Everything that serves widget
/// code asks <see cref="CodeToRun"/> (the code, or null while it waits) or <see cref="MayRun"/>. Showing a layer, moving it
/// or copying it approves nothing.
/// </summary>
public sealed class LayerCodeReview(ElementStore elements, WidgetCodeStore code)
{
    private readonly Lock _gate = new();

    /// <summary>Raised after code was approved, with the library item's id.</summary>
    public event Action<Guid>? Approved;

    /// <summary>The layer has no code of its own, or its code may run.</summary>
    public bool MayRun(OverlayLayer layer) => CodeToRun(layer) is not null;

    /// <summary>The layer's code when it may run, otherwise null. The code is read once, so what was checked is what runs.</summary>
    public WidgetCode? CodeToRun(OverlayLayer layer) => Read(layer) is { NeedsApproval: false } read ? read.Code : null;

    /// <summary>The layer's code to show as text. Never send this to a page that runs it.</summary>
    public ReviewedCode Read(OverlayLayer layer)
    {
        if (layer.ElementId is not { } id) return new(WidgetCode.Empty, "", false);
        var element = elements.Get(id);
        var panes = code.Read(id);
        if (element?.Review is null && !layer.CodeNeedsApproval) return new(panes, "", false);
        var hash = HashOf(element, panes);
        return new(panes, hash, !string.Equals(element?.Review?.Approved, hash, StringComparison.Ordinal));
    }

    /// <summary>
    /// The streamer approves the code they were shown. False when it is not that code any more, or its library item is gone:
    /// then nothing is approved.
    /// </summary>
    public bool Approve(OverlayLayer layer, string hash)
    {
        lock (_gate)
        {
            if (layer.ElementId is not { } id || hash.Length == 0 || Read(layer).Hash != hash) return false;
            if (!elements.Update(id, e => e.Review = new CodeReview { Approved = hash })) return false;
            elements.TrySave();
            Approved?.Invoke(id);
            return true;
        }
    }

    /// <summary>
    /// The streamer's own save in Cuebot's editor. Code that was approved stays approved as it is now; code that waits keeps
    /// waiting. Every other writer uses <see cref="WidgetCodeStore.Write"/>, after which reviewed code waits again.
    /// </summary>
    public void SaveOwn(OverlayLayer layer, WidgetCode panes)
    {
        if (layer.ElementId is not { } id) return;
        lock (_gate)
        {
            var before = elements.Get(id);
            if (before?.Review is null || Read(layer).NeedsApproval)
            {
                code.Write(id, panes);
                return;
            }
            // The approval goes first: until the last pane is written the code does not match it, so nothing half-saved runs.
            elements.Update(id, e => e.Review = new CodeReview { Approved = HashOf(e, panes) });
            try
            {
                code.Write(id, panes);
            }
            catch
            {
                elements.Update(id, e => e.Review = before.Review);
                throw;
            }
            elements.TrySave();
        }
    }

    /// <summary>A hash of everything that decides what the code does: every pane, and the library item's own settings.</summary>
    internal static string HashOf(OverlayElement? element, WidgetCode panes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> length = stackalloc byte[sizeof(int)];
        foreach (var part in new[] { panes.Html, panes.Css, panes.Js, panes.Fields, panes.Data, panes.CssOverride, element?.Settings?.ToJsonString() ?? "{}" })
        {
            // Reading a file drops the mark some editors put at its start.
            var bytes = Encoding.UTF8.GetBytes(part.TrimStart('\uFEFF'));
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
