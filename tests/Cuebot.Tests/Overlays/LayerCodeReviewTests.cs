using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Sharing;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Tests.Overlays;

/// <summary>Imported widget code runs only while the streamer's approval stands for exactly that code.</summary>
public sealed class LayerCodeReviewTests : IDisposable
{
    private static readonly WidgetCode Panes = new("<b>hi</b>", "b{}", "go()", """{"a":{"type":"number"}}""", """{"a":1}""") { CssOverride = "i{}" };
    private readonly TempDir _root = new();
    private readonly List<IDisposable> _open = [];
    private Stores _s;

    public LayerCodeReviewTests() => _s = Open();

    private sealed record Stores(OverlayStore Overlays, ElementStore Elements, WidgetCodeStore Code, WidgetLibrary Library);

    /// <summary>The stores as a Cuebot that starts now reads them.</summary>
    private Stores Open()
    {
        var paths = new AppPaths(_root.Path);
        var log = new AppLog();
        var (overlays, elements, code) = (new OverlayStore(paths, log), new ElementStore(paths, log), new WidgetCodeStore(paths));
        _open.AddRange([overlays, elements, code]);
        return new Stores(overlays, elements, code, new WidgetLibrary(overlays, elements, code));
    }

    private void Restart()
    {
        foreach (var store in _open) store.Dispose();
        _open.Clear();
        _s = Open();
    }

    public void Dispose()
    {
        foreach (var store in _open) store.Dispose();
        _root.Dispose();
    }

    private OverlayLayer Layer => _s.Overlays.All().SelectMany(o => o.Layers).First();
    private LayerCodeReview Review => _s.Library.Review;

    private OverlayLayer Add(bool needsApproval = true) => _s.Library.AddCustomWidget(_s.Overlays.Create("Main").Id, "Own", Panes, null, needsApproval)!;

    private OverlayLayer AddApproved()
    {
        var layer = Add();
        Assert.True(Review.Approve(layer, Review.Read(layer).Hash));
        return layer;
    }

    private string Pane(string file) => Path.Combine(_s.Code.Folder, Layer.ElementId!.Value.ToString("N"), file);

    [Fact]
    public void Code_made_in_Cuebot_is_never_locked_and_its_files_say_nothing_about_a_review()
    {
        var layer = Add(needsApproval: false);
        _s.Code.Write(layer.ElementId!.Value, Panes with { Js = "changed()" });
        Assert.True(_s.Library.MayRun(layer));
        Assert.Equal("changed()", _s.Library.CodeToRun(layer)!.Js);
        Assert.True(_s.Library.MayRun(new OverlayLayer { Type = OverlayLayerTypes.Text }));
        Review.SaveOwn(layer, Panes);
        Restart();
        foreach (var file in new[] { "overlays.json", "elements.json" })
        {
            var text = File.ReadAllText(Path.Combine(_root.Path, file));
            Assert.DoesNotContain("review", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("codeNeedsApproval", text, StringComparison.OrdinalIgnoreCase);
        }
        Assert.True(_s.Library.MayRun(Layer));
    }

    [Fact]
    public void Imported_code_waits_until_it_is_approved_and_showing_it_approves_nothing()
    {
        var layer = Add();
        var approved = new List<Guid>();
        Review.Approved += approved.Add;
        _s.Overlays.Update(_s.Overlays.All()[0].Id, o => o.Layers[0].Visible = true);
        Assert.False(_s.Library.MayRun(Layer));
        Assert.Null(_s.Library.CodeToRun(Layer));
        Assert.Equal(Panes, Review.Read(Layer).Code);

        Assert.False(Review.Approve(layer, ""));
        Assert.False(Review.Approve(layer, "not it"));
        Assert.False(_s.Library.MayRun(Layer));
        Assert.Empty(approved);

        Assert.True(Review.Approve(layer, Review.Read(layer).Hash));
        Assert.Equal(Panes, _s.Library.CodeToRun(Layer));
        Assert.Equal([layer.ElementId!.Value], approved);
        Restart();
        Assert.True(_s.Library.MayRun(Layer));
    }

    [Theory]
    [InlineData("widget.html")]
    [InlineData("widget.css")]
    [InlineData("widget.js")]
    [InlineData("fields.json")]
    [InlineData("data.json")]
    [InlineData("override.css")]
    public void A_file_changed_outside_Cuebot_needs_approval_again_and_the_old_file_does_not(string file)
    {
        AddApproved();
        Restart();
        var before = File.ReadAllText(Pane(file));
        File.WriteAllText(Pane(file), before + " ");
        Assert.False(_s.Library.MayRun(Layer));
        Restart();
        Assert.False(_s.Library.MayRun(Layer));
        File.WriteAllText(Pane(file), before);
        Assert.True(_s.Library.MayRun(Layer));
        File.Delete(Pane(file));
        Assert.False(_s.Library.MayRun(Layer));
    }

    [Fact]
    public void Text_moved_from_one_pane_to_the_next_or_another_kind_of_widget_is_other_code()
    {
        var layer = AddApproved();
        var id = layer.ElementId!.Value;
        _s.Code.Write(id, Panes with { Html = "<b>hi</b>b", Css = "{}" });
        Assert.False(_s.Library.MayRun(layer));
        _s.Code.Write(id, Panes);
        Assert.True(_s.Library.MayRun(layer));
        _s.Elements.Update(id, e => e.Settings["builtIn"] = BuiltInWidgets.AlertBoxKind);
        Assert.False(_s.Library.MayRun(layer));
    }

    [Fact]
    public void Approving_code_that_changed_while_it_was_read_approves_nothing()
    {
        var layer = Add();
        var read = Review.Read(layer).Hash;
        _s.Code.Write(layer.ElementId!.Value, Panes with { Js = "other()" });
        Assert.False(Review.Approve(layer, read));
        Assert.False(_s.Library.MayRun(layer));
    }

    [Fact]
    public void Editing_imported_code_in_the_editor_requires_approval_again()
    {
        var layer = Add();
        Review.SaveOwn(layer, Panes with { Js = "mine()" });
        Assert.Equal("mine()", Review.Read(layer).Code.Js);
        Assert.False(_s.Library.MayRun(layer));

        Assert.True(Review.Approve(layer, Review.Read(layer).Hash));
        // The overlay reloads when the code is written, and must wait for approval.
        var runs = new List<bool>();
        _s.Code.Changed += _ => runs.Add(_s.Library.MayRun(layer));
        Review.SaveOwn(layer, Panes with { Js = "mine(2)" });
        Assert.Equal([false], runs);
        Restart();
        Assert.False(_s.Library.MayRun(Layer));
        Assert.True(Review.Approve(Layer, Review.Read(Layer).Hash));
        Assert.Equal("mine(2)", _s.Library.CodeToRun(Layer)!.Js);

        // Changed from outside, so what is saved over it is not a change to approved code.
        _s.Code.Write(Layer.ElementId!.Value, Panes with { Js = "theirs()" });
        Review.SaveOwn(Layer, Panes with { Js = "mine(3)" });
        Assert.False(_s.Library.MayRun(Layer));
    }

    [Fact]
    public void A_save_that_fails_half_way_never_leaves_mixed_code_that_runs()
    {
        var layer = AddApproved();
        // A folder in the way of one file: the panes before it are written, the rest is not.
        Directory.CreateDirectory(Pane("fields.json") + ".tmp");
        Assert.ThrowsAny<Exception>(() => Review.SaveOwn(layer, new WidgetCode("new", "new", "new()", """{"n":1}""", "{}")));
        Assert.False(_s.Library.MayRun(layer));
        Directory.Delete(Pane("fields.json") + ".tmp");
        _s.Code.Write(layer.ElementId!.Value, Panes);
        Assert.True(_s.Library.MayRun(layer));
    }

    [Fact]
    public void A_lost_or_older_library_file_does_not_unlock_the_layer()
    {
        Add();
        Restart();
        _s.Elements.Update(Layer.ElementId!.Value, e => e.Review = null);
        Assert.False(_s.Library.MayRun(Layer));
        Assert.True(Review.Approve(Layer, Review.Read(Layer).Hash));
        Assert.True(_s.Library.MayRun(Layer));
        foreach (var store in _open) store.Dispose();
        File.Delete(Path.Combine(_root.Path, "elements.json"));
        foreach (var backup in Directory.GetFiles(_root.Path, "elements.json*")) File.Delete(backup);
        _s = Open();
        Assert.Null(_s.Elements.Get(Layer.ElementId!.Value));
        Assert.False(_s.Library.MayRun(Layer));
        Assert.False(Review.Approve(Layer, Review.Read(Layer).Hash));
    }

    [Fact]
    public void The_same_library_item_shares_its_approval_and_a_duplicate_needs_its_own()
    {
        var layer = AddApproved();
        var second = _s.Overlays.Create("Second");
        var shared = _s.Library.AddFromLibrary(second.Id, layer.ElementId!.Value)!;
        Assert.True(shared.CodeNeedsApproval);
        Assert.True(_s.Library.MayRun(shared));
        var copy = _s.Library.AddFromLibrary(second.Id, _s.Library.Duplicate(layer.ElementId.Value)!.Id)!;
        Assert.False(_s.Library.MayRun(copy));
        Assert.True(_s.Library.MayRun(layer));

        var own = Add(needsApproval: false);
        Assert.Null(_s.Library.Duplicate(own.ElementId!.Value)!.Review);
    }

    [Fact]
    public async Task A_shared_package_says_that_code_needs_approval_but_never_that_it_has_it()
    {
        using var assets = new AssetStore(null);
        var packages = new OverlayPackages(_s.Overlays, _s.Elements, _s.Code, assets, _s.Library);
        AddApproved();
        var plain = Add(needsApproval: false);
        foreach (var overlay in _s.Overlays.All())
        {
            using var file = new MemoryStream();
            packages.ExportOverlay(overlay.Id, file, includeCustomCode: true);
            var needs = overlay.Layers[0].Id != plain.Id;
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true))
            using (var reader = new StreamReader(zip.GetEntry("package.json")!.Open(), Encoding.UTF8))
                Assert.Equal(needs, JsonNode.Parse(reader.ReadToEnd())!["widgets"]!["w1"]!.AsObject().ContainsKey("needsApproval"));
            file.Position = 0;
            var made = Assert.Single((await packages.ImportAsync(file)).Overlay.Layers);
            Assert.False(_s.Library.MayRun(made));
            Assert.Equal(Panes, Review.Read(made).Code);
        }
    }
}
