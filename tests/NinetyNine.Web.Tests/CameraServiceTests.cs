using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NinetyNine.Web.Camera;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

/// <summary>Who may show a camera and who may watch it: always the sweat rules, asked again on every recheck.</summary>
public sealed class CameraServiceTests : IAsyncDisposable
{
    private static readonly Guid Table = Guid.NewGuid();
    private static readonly Guid Tom = Guid.NewGuid(), George = Guid.NewGuid(), Friend = Guid.NewGuid(), Stranger = Guid.NewGuid();
    private static readonly CameraTable Game = new(Guid.NewGuid(), false);

    private readonly FakeCloudflare _cloudflare = new();
    private readonly FakeTables _tables = new();
    private readonly CameraService _camera;
    private readonly List<Guid> _changed = [];

    public CameraServiceTests()
    {
        _tables.Players = [Tom, George];
        _tables.Allowed = [Tom, George, Friend];
        _camera = Make(configured: true);
        _camera.Changed += _changed.Add;
    }

    private CameraService Make(bool configured) => new(_cloudflare, _tables, new Rail(),
        Options.Create(configured
            ? new RealtimeOptions { AppId = "a", AppToken = "b", TurnKeyId = "c", TurnToken = "d" }
            : new RealtimeOptions()),
        NullLogger<CameraService>.Instance, TimeSpan.FromHours(1));

    [Fact]
    public async Task Nothing_works_on_a_site_without_the_keys()
    {
        await using var camera = Make(configured: false);

        camera.IsAvailable.Should().BeFalse();
        (await camera.StartAsync(Tom, Game, "offer", "0")).ErrorCode.Should().Be(CameraService.NotAvailable);
        (await camera.WatchAsync(Friend, Game)).ErrorCode.Should().Be(CameraService.NotAvailable);
    }

    [Fact]
    public async Task Only_somebody_playing_can_show_the_game()
    {
        (await _camera.StartAsync(Friend, Game, "offer", "0")).ErrorCode.Should().Be(CameraService.NotYourTable);
        (await _camera.StartAsync(Stranger, Game, "offer", "0")).ErrorCode.Should().Be(CameraService.NotYourTable);

        var started = await _camera.StartAsync(Tom, Game, "offer", "0");

        started.Success.Should().BeTrue();
        started.Value!.TableId.Should().Be(Table);
        _camera.IsOn(Table).Should().BeTrue();
        _changed.Should().Equal(Table);
    }

    [Fact]
    public async Task A_finished_game_cannot_be_shown()
    {
        _tables.Over = true;

        (await _camera.StartAsync(Tom, Game, "offer", "0")).ErrorCode.Should().Be(CameraService.NotYourTable);
    }

    [Fact]
    public async Task One_camera_a_table_but_the_same_player_can_start_again()
    {
        var first = await _camera.StartAsync(Tom, Game, "offer", "0");

        (await _camera.StartAsync(George, Game, "offer", "0")).ErrorCode.Should().Be(CameraService.CameraInUse);

        var again = await _camera.StartAsync(Tom, Game, "offer", "0");
        again.Success.Should().BeTrue();
        _cloudflare.Closed.Should().ContainSingle();        // the first one
        await _camera.StopAsync(first.Value!.StartId);       // an old page closing leaves the new camera on
        _camera.IsOn(Table).Should().BeTrue();
    }

    [Fact]
    public async Task Only_a_friend_who_may_sweat_the_game_can_watch_and_not_while_it_is_off()
    {
        (await _camera.WatchAsync(Friend, Game)).ErrorCode.Should().Be(CameraService.CameraOff);
        await _camera.StartAsync(Tom, Game, "offer", "0");

        (await _camera.WatchAsync(Stranger, Game)).ErrorCode.Should().Be(CameraService.NotYourTable);
        var watch = await _camera.WatchAsync(Friend, Game);

        watch.Success.Should().BeTrue();
        watch.Value!.OfferSdp.Should().Be("pull-offer");
    }

    [Fact]
    public async Task Only_the_viewer_a_watch_was_given_to_can_answer_it()
    {
        await _camera.StartAsync(Tom, Game, "offer", "0");
        var watch = (await _camera.WatchAsync(Friend, Game)).Value!;

        (await _camera.AnswerAsync(Stranger, watch.WatchId, "answer")).Success.Should().BeFalse();
        (await _camera.AnswerAsync(Friend, watch.WatchId, "answer")).Success.Should().BeTrue();
        _cloudflare.Renegotiated.Should().ContainSingle();
    }

    [Fact]
    public async Task Stopping_the_camera_cuts_everyone_watching_at_Cloudflare()
    {
        var started = await _camera.StartAsync(Tom, Game, "offer", "0");
        await _camera.WatchAsync(Friend, Game);

        await _camera.StopAsync(started.Value!.StartId);

        _camera.IsOn(Table).Should().BeFalse();
        _cloudflare.Closed.Should().HaveCount(2);           // the friend's, then the camera
        _changed.Should().Equal(Table, Table);
    }

    [Fact]
    public async Task A_friend_who_loses_the_game_is_cut_at_the_next_recheck()
    {
        await _camera.StartAsync(Tom, Game, "offer", "0");
        var watch = (await _camera.WatchAsync(Friend, Game)).Value!;

        _tables.Allowed = [Tom, George];                     // unfriended, or "friends can sweat" turned off
        await _camera.RecheckAsync();

        _cloudflare.Closed.Should().ContainSingle();
        _camera.IsOn(Table).Should().BeTrue();
        (await _camera.AnswerAsync(Friend, watch.WatchId, "answer")).Success.Should().BeFalse();
    }

    [Fact]
    public async Task The_end_of_the_game_stops_the_camera_and_everyone_watching()
    {
        await _camera.StartAsync(Tom, Game, "offer", "0");
        await _camera.WatchAsync(Friend, Game);

        _tables.Over = true;
        await _camera.RecheckAsync();

        _camera.IsOn(Table).Should().BeFalse();
        _cloudflare.Closed.Should().HaveCount(2);
    }

    [Fact]
    public async Task A_close_Cloudflare_does_not_confirm_is_tried_again_and_does_not_spare_the_others()
    {
        var started = await _camera.StartAsync(Tom, Game, "offer", "0");
        await _camera.WatchAsync(Friend, Game);
        _cloudflare.FailCloses = 1;                          // the camera's own close times out

        await _camera.StopAsync(started.Value!.StartId);
        _cloudflare.Closed.Should().ContainSingle("the friend's close still went through");
        _camera.IsOn(Table).Should().BeFalse();

        await _camera.RecheckAsync();
        _cloudflare.Closed.Should().HaveCount(2, "the camera's close was tried again");
    }

    [Fact]
    public async Task With_sound_the_room_goes_to_the_rail_and_without_it_only_the_picture()
    {
        var quiet = await _camera.StartAsync(Tom, Game, "offer", "0");
        _camera.HasSound(Table).Should().BeFalse();
        await _camera.WatchAsync(Friend, Game);
        _cloudflare.Pulled.Last().Should().Equal("camera");

        await _camera.StopAsync(quiet.Value!.StartId);
        await _camera.StartAsync(Tom, Game, "offer", "0", soundMid: "1");
        _camera.HasSound(Table).Should().BeTrue();
        _cloudflare.Published.Last().Should().Equal(("0", "camera"), ("1", "sound"));
        await _camera.WatchAsync(Friend, Game);
        _cloudflare.Pulled.Last().Should().Equal("camera", "sound");
    }

    [Fact]
    public async Task The_players_can_watch_too_on_another_device_and_a_recheck_keeps_them()
    {
        await _camera.StartAsync(Tom, Game, "offer", "0");

        (await _camera.WatchAsync(Tom, Game)).Success.Should().BeTrue("his phone streams and his laptop shows The Rail");
        (await _camera.WatchAsync(George, Game)).Success.Should().BeTrue();
        await _camera.RecheckAsync();

        _cloudflare.Closed.Should().BeEmpty();
        _camera.IsOn(Table).Should().BeTrue();
    }

    [Fact]
    public async Task The_player_is_told_how_many_are_playing()
    {
        (await _camera.StartAsync(Tom, Game, "offer", "0")).Value!.Playing.Should().Be(2);
    }

    public ValueTask DisposeAsync() => _camera.DisposeAsync();

    private sealed class FakeTables : ICameraTables
    {
        public Guid[] Players { get; set; } = [];
        public Guid[] Allowed { get; set; } = [];
        public bool Over { get; set; }

        public Task<TableAccess?> AccessAsync(Guid personId, CameraTable table, CancellationToken ct = default) =>
            Task.FromResult(Allowed.Contains(personId) ? new TableAccess(Table, Players, Over) : null);
    }

    private sealed class FakeCloudflare : IRealtimeClient
    {
        private int _sessions;
        public List<string> Closed { get; } = [];
        public List<string> Renegotiated { get; } = [];

        public Task<string> NewSessionAsync(CancellationToken ct = default) => Task.FromResult($"s{++_sessions}");
        public List<IReadOnlyList<string>> Pulled { get; } = [];
        public List<IReadOnlyList<(string Mid, string TrackName)>> Published { get; } = [];
        public Task<string> PublishAsync(string sessionId, string offerSdp, IReadOnlyList<(string Mid, string TrackName)> tracks, CancellationToken ct = default)
        {
            Published.Add(tracks);
            return Task.FromResult("answer");
        }
        public Task<(string OfferSdp, IReadOnlyList<string> Mids)> PullAsync(string sessionId, string remoteSessionId, IReadOnlyList<string> trackNames, CancellationToken ct = default)
        {
            Pulled.Add(trackNames);
            return Task.FromResult(("pull-offer", (IReadOnlyList<string>)[.. trackNames.Select((_, n) => n.ToString())]));
        }
        public Task RenegotiateAsync(string sessionId, string answerSdp, CancellationToken ct = default)
        {
            Renegotiated.Add(sessionId);
            return Task.CompletedTask;
        }
        public int FailCloses { get; set; }
        public Task CloseAsync(string sessionId, IReadOnlyList<string> mids, CancellationToken ct = default)
        {
            if (FailCloses > 0)
            {
                FailCloses--;
                throw new TaskCanceledException("timed out");
            }
            Closed.Add(sessionId);
            return Task.CompletedTask;
        }
        public Task<JsonElement> IceServersAsync(CancellationToken ct = default) => Task.FromResult(JsonSerializer.SerializeToElement(Array.Empty<object>()));
    }
}
