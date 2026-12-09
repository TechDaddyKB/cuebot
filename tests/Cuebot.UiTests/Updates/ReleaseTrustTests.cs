using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.App.Updates;
using static Cuebot.UiTests.Updates.Kit;

namespace Cuebot.UiTests.Updates;

/// <summary>Nothing is used that Cuebot did not sign, or that is about something else than it was asked for.</summary>
public sealed class ReleaseTrustTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-trust-").FullName;
    private readonly FakeUpdateServer _server = new();
    private readonly UpdaterMemoryStore _memory;
    private readonly HttpClient _http;

    public ReleaseTrustTests()
    {
        _memory = new UpdaterMemoryStore(_dir);
        _http = UpdateHttp.CreateClient(_server);
    }

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private UpdateFeed Feed(IReadOnlyList<byte[]>? keys = null) => new(_http, keys ?? FakeUpdateServer.Keys, _memory);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Embedded_keys_are_empty_or_valid_and_differ()
    {
        foreach (var key in (string[])[UpdateKeys.Current, UpdateKeys.Next])
            Assert.True(key.Length == 0 || UpdateKeys.Parse(key).Count == 1, "src/Cuebot.Update.Release/UpdateKeys.cs holds a key that is not valid");
        if (UpdateKeys.Current.Length > 0) Assert.NotEqual(UpdateKeys.Current, UpdateKeys.Next);
        Assert.Empty(UpdateKeys.Parse("", "not base64!", Convert.ToBase64String(new byte[31]), Convert.ToBase64String(new byte[32])));
    }

    [Fact]
    public async Task Good_manifest_and_index_are_accepted()
    {
        _server.PutRelease("1.2.0", [("Cuebot-win-x64.zip", [1, 2, 3])], minUpdateFrom: "1.0.0");
        _server.PutIndex(Index("1.2.0", withdrawn: new WithdrawnRelease(V("1.1.1"), "Chat stopped", true)));
        var manifest = await Feed().GetManifestAsync(V("1.2.0"), Ct);
        Assert.Equal(3, manifest.Find("Cuebot-win-x64.zip")!.Size);
        Assert.Null(manifest.Find("cuebot-win-x64.zip"));   // names are exact
        Assert.Equal("1.0.0", manifest.MinUpdateFrom!.ToString());
        var index = await Feed().GetIndexAsync(UpdateChannel.Stable, Ct);
        Assert.Equal("1.2.0", index.Latest.ToString());
        Assert.True(index.FindWithdrawn(V("1.1.1"))!.Critical);
    }

    [Fact]
    public async Task The_next_key_is_accepted_and_any_other_is_not()
    {
        _server.PutIndex(Index("1.2.0"), FakeUpdateServer.NextPrivateKey);
        Assert.Equal("1.2.0", (await Feed().GetIndexAsync(UpdateChannel.Stable, Ct)).Latest.ToString());

        _server.PutIndex(Index("1.2.0"), FakeUpdateServer.OtherPrivateKey);
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        _server.PutRelease("1.2.0", [("a.zip", [1])], key: FakeUpdateServer.OtherPrivateKey);
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetManifestAsync(V("1.2.0"), Ct));
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed([]).GetManifestAsync(V("1.2.0"), Ct));
    }

    [Fact]
    public async Task One_changed_byte_is_refused()
    {
        _server.PutIndex(Index("1.2.0", rollout: 10));
        var url = UpdateFeed.BaseUrl + "stable.json";
        _server.Files[url] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(_server.Files[url]).Replace("\"rollout\": 10", "\"rollout\": 90"));
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));

        _server.PutRelease("1.2.0", [("a.zip", [1])]);
        var manifest = FakeUpdateServer.ManifestUrl(V("1.2.0"));
        _server.Files[manifest][^2] ^= 1;
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetManifestAsync(V("1.2.0"), Ct));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("AAAA")]
    public async Task A_bad_signature_file_is_refused(string signature)
    {
        _server.PutIndex(Index("1.2.0"));
        _server.Files[UpdateFeed.BaseUrl + "stable.json.sig"] = Encoding.ASCII.GetBytes(signature);
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
    }

    [Fact]
    public async Task An_old_manifest_cannot_stand_in_for_another_version()
    {
        var old = _server.PutRelease("1.1.0", [("a.zip", [1])]);
        var from = FakeUpdateServer.ManifestUrl(V("1.1.0"));
        _server.Files[FakeUpdateServer.ManifestUrl(V("1.2.0"))] = old;
        _server.Files[FakeUpdateServer.ManifestUrl(V("1.2.0")) + ".sig"] = _server.Files[from + ".sig"];
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetManifestAsync(V("1.2.0"), Ct));

        // Even when it is signed under the other version's name, the version inside decides.
        _server.PutManifest(V("1.2.0"), old);
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetManifestAsync(V("1.2.0"), Ct));
    }

    [Fact]
    public async Task An_older_index_is_refused_also_after_a_restart()
    {
        _server.PutIndex(Index("1.2.0", serial: 9));
        await Feed().GetIndexAsync(UpdateChannel.Stable, Ct);
        await Feed().GetIndexAsync(UpdateChannel.Stable, Ct);   // the same one is fine
        _server.PutIndex(Index("1.1.0", serial: 8));
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        var restarted = new UpdateFeed(_http, FakeUpdateServer.Keys, new UpdaterMemoryStore(_dir));
        await Assert.ThrowsAsync<UpdateTrustException>(() => restarted.GetIndexAsync(UpdateChannel.Stable, Ct));
        // The other channel counts on its own.
        _server.PutIndex(Index("1.3.0-rc.1", serial: 2, channel: "prerelease"));
        await Feed().GetIndexAsync(UpdateChannel.Prerelease, Ct);
    }

    [Fact]
    public async Task A_fresh_install_refuses_an_index_from_before_it_was_built()
    {
        var floors = IndexFloors.Parse("stable=7@2026-12-01T00:00:00Z;prerelease=oops;nonsense");
        Assert.Equal((7, 0), (floors.SerialOf("stable"), floors.SerialOf("prerelease")));
        var feed = new UpdateFeed(_http, FakeUpdateServer.Keys, _memory, floors);
        var issued = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
        _server.PutIndex(Index("1.2.0", serial: 6) with { Issued = issued });
        await Assert.ThrowsAsync<UpdateTrustException>(() => feed.GetIndexAsync(UpdateChannel.Stable, Ct));
        _server.PutIndex(Index("1.2.0", serial: 8) with { Issued = issued.AddDays(-30) });
        await Assert.ThrowsAsync<UpdateTrustException>(() => feed.GetIndexAsync(UpdateChannel.Stable, Ct));
        _server.PutIndex(Index("1.2.0", serial: 8) with { Issued = issued });
        Assert.Equal(8, (await feed.GetIndexAsync(UpdateChannel.Stable, Ct)).Serial);
        Assert.Equal(0, IndexFloors.Parse(null).SerialOf("stable"));
    }

    [Fact]
    public async Task One_channels_index_is_not_accepted_for_the_other()
    {
        // The pre-release index, really signed, served as the stable one.
        _server.PutIndex(Index("1.3.0-rc.1", channel: "prerelease"), asChannel: "stable");
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        // And signed for stable, but saying it is the pre-release one.
        _server.PutIndex(Index("1.3.0", channel: "prerelease"), asChannel: "stable", contextChannel: "stable");
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        // And one that says stable, but was signed as the pre-release one.
        _server.PutIndex(Index("1.3.0"), contextChannel: "prerelease");
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        Assert.Throws<UpdateTrustException>(() => ReleaseBuilder.Index(Index("1.3.0-rc.1")));   // stable never offers a test version
    }

    [Fact]
    public void A_signed_index_cannot_be_used_as_a_release_or_the_other_way_round()
    {
        var content = "x"u8.ToArray();
        var signature = UpdateSignature.Sign(FakeUpdateServer.PrivateKey, UpdateSignature.IndexContext("stable"), content);
        Assert.True(UpdateSignature.Verify(FakeUpdateServer.Keys, UpdateSignature.IndexContext("stable"), content, signature));
        Assert.False(UpdateSignature.Verify(FakeUpdateServer.Keys, UpdateSignature.ReleaseContext("stable", "1.2.0"), content, signature));
        Assert.False(UpdateSignature.Verify(FakeUpdateServer.Keys, UpdateSignature.SumsContext, content, signature));
    }

    public static TheoryData<string, string> BrokenManifests => new()
    {
        { "schema", "2" }, { "version", "\"1.2\"" }, { "tag", "\"v1.3.0\"" }, { "channel", "\"nightly\"" }, { "minUpdateFrom", "\"old\"" }, { "published", "\"soon\"" },
        { "assets", """[{"name":"../evil.zip","size":1,"sha256":"AAAA"}]""" },
        { "assets", """[{"name":"a/b.zip","size":1,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]""" },
        { "assets", """[{"name":"a.zip","size":0,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]""" },
        { "assets", """[{"name":"a.zip","size":9999999999,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]""" },
        { "assets", """[{"name":"a.zip","size":1,"sha256":"xyz"}]""" },
        { "assets", """[{"name":"a.zip","size":1,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"},{"name":"A.zip","size":1,"sha256":"0000000000000000000000000000000000000000000000000000000000000000"}]""" },
        { "assets", "7" },
    };

    [Theory]
    [MemberData(nameof(BrokenManifests))]
    public void A_manifest_that_is_not_right_is_refused_even_when_signed(string property, string value)
    {
        var root = JsonNode.Parse(_server.PutRelease("1.2.0", [("a.zip", [1])]))!.AsObject();
        ReleaseManifest.Parse(Encoding.UTF8.GetBytes(root.ToJsonString()));
        root[property] = JsonNode.Parse(value);
        Assert.Throws<UpdateTrustException>(() => ReleaseManifest.Parse(Encoding.UTF8.GetBytes(root.ToJsonString())));
        root.Remove(property);
        if (property != "minUpdateFrom") Assert.Throws<UpdateTrustException>(() => ReleaseManifest.Parse(Encoding.UTF8.GetBytes(root.ToJsonString())));
    }

    [Theory]
    [InlineData("https://evil.example/stable.json")]
    [InlineData("http://techdaddykb.github.io/cuebot/updates/stable.json")]
    [InlineData("https://techdaddykb.github.io.evil.example/stable.json")]
    [InlineData("https://techdaddykb.github.io@evil.example/stable.json")]
    [InlineData("https://github.com:8443/stable.json")]
    public async Task A_redirect_to_another_host_is_refused(string to)
    {
        _server.PutIndex(Index("1.2.0"));
        _server.Redirects[UpdateFeed.BaseUrl + "stable.json"] = to;
        _server.Files[to] = _server.Files[UpdateFeed.BaseUrl + "stable.json"];
        await Assert.ThrowsAsync<UpdateDownloadException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        Assert.DoesNotContain(_server.Requests, r => r.RequestUri!.AbsoluteUri == to);   // not even asked
    }

    [Fact]
    public async Task Endless_redirects_and_oversized_answers_are_refused()
    {
        _server.Redirects[UpdateFeed.BaseUrl + "stable.json"] = UpdateFeed.BaseUrl + "stable.json";
        await Assert.ThrowsAsync<UpdateDownloadException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
        _server.Redirects.Clear();
        _server.Files[UpdateFeed.BaseUrl + "stable.json"] = new byte[300 * 1024];
        await Assert.ThrowsAsync<UpdateDownloadException>(() => Feed().GetIndexAsync(UpdateChannel.Stable, Ct));
    }

    [Fact]
    public async Task A_manifest_missing_on_the_site_comes_from_the_release_with_the_same_checks()
    {
        _server.PutRelease("1.2.0", [("a.zip", [1])]);
        var site = FakeUpdateServer.ManifestUrl(V("1.2.0"));
        var github = UpdateFeed.AssetUri(V("1.2.0"), ReleaseManifest.FileName).AbsoluteUri;
        (_server.Files[github], _server.Files[github + ".sig"]) = (_server.Files[site], _server.Files[site + ".sig"]);
        _server.Files.Remove(site);
        _server.Redirects[github] = "https://objects.githubusercontent.com/x";
        _server.Files["https://objects.githubusercontent.com/x"] = _server.Files[github];
        Assert.Equal("1.2.0", (await Feed().GetManifestAsync(V("1.2.0"), Ct)).Version.ToString());
        _server.Files["https://objects.githubusercontent.com/x"] = [1];
        await Assert.ThrowsAsync<UpdateTrustException>(() => Feed().GetManifestAsync(V("1.2.0"), Ct));
    }
}

public sealed class UpdatePlannerTests
{
    [Fact]
    public void The_bucket_is_stable_and_spreads_installs()
    {
        var id = Guid.NewGuid().ToString("N");
        Assert.Equal(UpdatePlanner.Bucket(id, V("1.2.0")), UpdatePlanner.Bucket(id, V("1.2.0")));
        var buckets = Enumerable.Range(0, 2000).Select(i => UpdatePlanner.Bucket("install" + i, V("1.2.0"))).ToArray();
        Assert.All(buckets, b => Assert.InRange(b, 0, 99));
        Assert.InRange(buckets.Count(b => b < 10), 120, 290);   // about a tenth
        Assert.Contains(Enumerable.Range(0, 50), i => UpdatePlanner.Bucket("install" + i, V("1.2.0")) != UpdatePlanner.Bucket("install" + i, V("1.3.0")));
    }

    private static string[] Candidates(ChannelIndex index, string current, bool checkNow = false) =>
        UpdatePlanner.Candidates(index, V(current), "install", checkNow).Select(v => v.ToString()).ToArray();

    [Fact]
    public void Rollout_decides_unless_the_streamer_checks_and_outsiders_get_the_version_before()
    {
        Assert.Equal(["1.2.0"], Candidates(Index("1.2.0"), "1.0.0"));
        Assert.Empty(Candidates(Index("1.2.0", rollout: 0), "1.0.0"));
        Assert.Equal(["1.2.0"], Candidates(Index("1.2.0", rollout: 0), "1.0.0", checkNow: true));
        Assert.Equal(["1.1.0"], Candidates(Index("1.2.0", rollout: 0, previous: "1.1.0"), "1.0.0"));
        Assert.Empty(Candidates(Index("1.2.0", rollout: 0, previous: "1.1.0"), "1.1.0"));
    }

    [Fact]
    public void The_fix_for_a_withdrawn_version_skips_the_rollout()
    {
        var index = Index("1.2.1", rollout: 0, previous: "1.1.0", withdrawn: new WithdrawnRelease(V("1.2.0"), "Data loss", true));
        Assert.Equal(["1.2.1"], Candidates(index, "1.2.0"));   // running the withdrawn one
        Assert.Equal(["1.1.0"], Candidates(index, "1.0.0"));   // everyone else still follows the rollout
    }

    [Fact]
    public void Withdrawn_and_older_versions_are_never_offered()
    {
        Assert.Empty(Candidates(Index("1.2.0", withdrawn: new WithdrawnRelease(V("1.2.0"), "bad", false)), "1.0.0", checkNow: true));
        Assert.Empty(Candidates(Index("1.2.0"), "1.2.0", checkNow: true));
        Assert.Empty(Candidates(Index("1.2.0"), "1.3.0-rc.1", checkNow: true));
    }

    private static Task<ReleaseManifest?> Resolve(ChannelIndex index, string current, Dictionary<string, string?> minimums) =>
        UpdatePlanner.ResolveAsync(index, V(current), "install", true, v =>
            Task.FromResult(new ReleaseManifest(v, "stable", DateTimeOffset.UnixEpoch, minimums[v.ToString()] is { } m ? V(m) : null, [])));

    [Fact]
    public async Task A_stepping_stone_is_offered_first()
    {
        var minimums = new Dictionary<string, string?> { ["2.0.0"] = "1.5.0", ["1.5.0"] = "1.2.0", ["1.2.0"] = null };
        Assert.Equal("1.2.0", (await Resolve(Index("2.0.0"), "1.1.0", minimums))!.Version.ToString());
        Assert.Equal("1.5.0", (await Resolve(Index("2.0.0"), "1.2.0", minimums))!.Version.ToString());
        Assert.Equal("2.0.0", (await Resolve(Index("2.0.0"), "1.5.0", minimums))!.Version.ToString());
        Assert.Null(await Resolve(Index("2.0.0", withdrawn: new WithdrawnRelease(V("1.5.0"), "bad", false)), "1.1.0", minimums));
        Assert.Null(await Resolve(Index("2.0.0"), "1.1.0", new() { ["2.0.0"] = "2.0.0" }));   // nonsense does not loop
    }
}

public sealed class ReleaseBuilderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_index_grows_rolls_out_and_withdraws()
    {
        var first = ReleaseBuilder.Release(null, "stable", V("1.1.0"), 100, Now);
        Assert.Equal((1, null), (first.Serial, first.Previous));
        var second = ReleaseBuilder.Release(first, "stable", V("1.2.0"), 10, Now);
        Assert.Equal((2, "1.1.0", 10), (second.Serial, second.Previous!.ToString(), second.Rollout));
        // A fix before the rollout was finished: everyone else still gets 1.1.0.
        Assert.Equal("1.1.0", ReleaseBuilder.Release(second, "stable", V("1.2.1"), 10, Now).Previous!.ToString());
        var half = ReleaseBuilder.SetRollout(second, V("1.2.0"), 50, Now);
        Assert.Equal((3, 50), (half.Serial, half.Rollout));
        Assert.Throws<InvalidOperationException>(() => ReleaseBuilder.SetRollout(half, V("1.1.0"), 50, Now));
        Assert.Throws<InvalidOperationException>(() => ReleaseBuilder.Release(half, "stable", V("1.0.0"), 10, Now));

        var withdrawn = ReleaseBuilder.Withdraw(half, V("1.2.0"), "Chat stopped", critical: true, null, Now);
        Assert.Equal((4, "1.1.0", 100), (withdrawn.Serial, withdrawn.Latest.ToString(), withdrawn.Rollout));
        Assert.Equal("Chat stopped", withdrawn.FindWithdrawn(V("1.2.0"))!.Reason);
        Assert.Throws<InvalidOperationException>(() => ReleaseBuilder.Release(withdrawn, "stable", V("1.2.0"), 10, Now));
        // Nothing before it (also the very first signed release): named, withdrawn, offered to nobody.
        var first0 = ReleaseBuilder.Withdraw(ReleaseBuilder.Release(null, "stable", V("1.1.0"), 10, Now), V("1.1.0"), "bad", true, null, Now);
        Assert.Equal((2, "1.1.0", 0), (first0.Serial, first0.Latest.ToString(), first0.Rollout));
        Assert.Empty(UpdatePlanner.Candidates(ChannelIndex.Parse(ReleaseBuilder.Index(first0)), V("1.0.0"), "x", checkNow: true));
        Assert.Equal("1.1.1", ReleaseBuilder.Release(first0, "stable", V("1.1.1"), 10, Now).Latest.ToString());
        // Running the release's job again keeps the percentage.
        Assert.Equal((4, 50, "1.1.0"), (ReleaseBuilder.Release(half, "stable", V("1.2.0"), 10, Now) is var again ? again.Serial : 0, again.Rollout, again.Previous!.ToString()));
        var undone = ReleaseBuilder.UndoWithdraw(withdrawn, V("1.2.0"), Now);
        Assert.Equal(5, undone.Serial);
        Assert.Empty(undone.Withdrawn);
        var packaged = ReleaseBuilder.SetPackages(undone, new PackageVersions(Flatpak: V("1.1.0")), Now);
        var read = ChannelIndex.Parse(ReleaseBuilder.Index(packaged));
        Assert.Equal(("1.1.0", null, 6L), (read.Packages.Flatpak!.ToString(), read.Packages.Aur, read.Serial));
        Assert.Equal("1.1.0", ReleaseBuilder.Release(read, "stable", V("1.3.0"), 10, Now).Packages.Flatpak!.ToString());   // kept by the next release
    }
}

public sealed class UpdateDownloaderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-dl-").FullName;
    private readonly FakeUpdateServer _server = new();
    private readonly HttpClient _http;
    private readonly byte[] _content = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 7)).ToArray();
    private readonly ManifestAsset _asset;

    public UpdateDownloaderTests()
    {
        _http = UpdateHttp.CreateClient(_server);
        _asset = ReleaseManifest.Parse(_server.PutRelease("1.2.0", [("a.zip", _content)])).Assets.Single();
    }

    public void Dispose()
    {
        _http.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private Task<string> Download() => new UpdateDownloader(_http).DownloadAsync(V("1.2.0"), _asset, _dir, null, TestContext.Current.CancellationToken);

    private static string Url => UpdateFeed.AssetUri(V("1.2.0"), "a.zip").AbsoluteUri;

    private string Part => Path.Combine(_dir, "a.zip.part");

    [Fact]
    public async Task Downloads_checks_and_keeps_the_file()
    {
        _server.Redirects[Url] = "https://release-assets.githubusercontent.com/file";
        _server.Files["https://release-assets.githubusercontent.com/file"] = _content;
        var file = await Download();
        Assert.Equal(_content, File.ReadAllBytes(file));
        Assert.Equal("https://github.com/TechDaddyKB/cuebot/releases/download/v1.2.0/a.zip", _server.Requests[0].RequestUri!.AbsoluteUri);
        var requests = _server.Requests.Count;
        await Download();   // already there
        Assert.Equal(requests, _server.Requests.Count);
        File.WriteAllText(file, "changed on disk");
        Assert.Equal(_content, File.ReadAllBytes(await Download()));
    }

    [Fact]
    public async Task A_changed_or_swapped_file_is_deleted()
    {
        var changed = (byte[])_content.Clone();
        changed[1000] ^= 1;
        _server.Files[Url] = changed;   // the right size, another content
        var error = await Assert.ThrowsAsync<UpdateTrustException>(Download);
        Assert.Equal(UpdateDownloader.DamagedMessage, error.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // the server does not say how big it is
    public async Task More_than_the_signed_size_is_cut_off(bool announced)
    {
        var big = new byte[_content.Length + 500_000];
        EndlessContent.BytesRead = 0;
        _server.Intercept = r =>
        {
            var content = announced ? new ByteArrayContent(big) : (HttpContent)new EndlessContent(big);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        };
        await Assert.ThrowsAsync<UpdateTrustException>(Download);
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.True(EndlessContent.BytesRead <= _content.Length + (1 << 17), "it read on after the signed size");
    }

    private sealed class EndlessContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();

        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new CountingStream(bytes));

        public static long BytesRead { get; set; }

        private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                var read = await base.ReadAsync(buffer, cancellationToken);
                BytesRead += read;
                return read;
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    [Fact]
    public async Task An_interrupted_download_goes_on_where_it_stopped()
    {
        _server.Intercept = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new EndlessContent(_content[..50_000]) };
        await Assert.ThrowsAsync<HttpRequestException>(Download);
        Assert.Equal(50_000, new FileInfo(Part).Length);
        _server.Intercept = null;
        Assert.Equal(_content, File.ReadAllBytes(await Download()));
        Assert.Equal(50_000, _server.Requests[^1].Headers.Range!.Ranges.Single().From);
    }

    [Fact]
    public async Task A_server_without_ranges_starts_over()
    {
        File.WriteAllBytes(Part, _content[..1000]);
        _server.SupportsRange = false;
        Assert.Equal(_content, File.ReadAllBytes(await Download()));
    }

    [Fact]
    public async Task A_wrong_first_half_is_replaced_by_one_fresh_download()
    {
        File.WriteAllBytes(Part, new byte[1000]);
        Assert.Equal(_content, File.ReadAllBytes(await Download()));
        File.Delete(Path.Combine(_dir, "a.zip"));
        File.WriteAllBytes(Part, new byte[_content.Length + 5]);   // too much already
        Assert.Equal(_content, File.ReadAllBytes(await Download()));
    }

    [Theory]
    [InlineData("https://evil.example/a.zip")]
    [InlineData("http://github.com/a.zip")]
    public async Task A_redirect_to_another_host_is_refused(string to)
    {
        _server.Redirects[Url] = to;
        _server.Files[to] = _content;
        await Assert.ThrowsAsync<UpdateDownloadException>(Download);
        Assert.Empty(Directory.GetFiles(_dir));
    }
}
