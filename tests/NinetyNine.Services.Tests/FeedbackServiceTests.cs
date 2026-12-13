using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Repository.Storage;
using SkiaSharp;
using NinetyNine.Services.Feedback;
using NinetyNine.Services.Maintenance;

namespace NinetyNine.Services.Tests;

/// <summary>
/// The feedback service against a real MongoDB: who may read and do what,
/// the limits, numbering, and what each party is told.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class FeedbackServiceTests(MongoFixture fixture)
{
    private sealed class RecordingNotifications : INotificationService
    {
        public List<(Guid To, string Type, string Message, string? Link)> Sent { get; } = [];

        public Task NotifyAsync(Guid playerId, string type, string message, string? linkUrl = null, CancellationToken ct = default)
        {
            Sent.Add((playerId, type, message, linkUrl));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<Notification>> ListAsync(Guid playerId, int skip = 0, int limit = 50, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Notification>>([]);
        public Task<long> CountUnreadAsync(Guid playerId, CancellationToken ct = default) => Task.FromResult(0L);
        public Task MarkAllReadAsync(Guid playerId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed record World(
        INinetyNineDbContext Db, FeedbackService Service, RecordingNotifications Notes,
        Player Owner, Player Friend, Player Stranger, FeedbackOptions Options);

    private async Task<World> Arrange(Action<FeedbackOptions>? configure = null)
    {
        var db = fixture.CreateDbContext();
        var owner = new Player { DisplayName = "owner", EmailAddress = "o@example.test" };
        var friend = new Player { DisplayName = "friend", EmailAddress = "f@example.test" };
        var stranger = new Player { DisplayName = "stranger", EmailAddress = "s@example.test" };
        await db.Players.InsertManyAsync([owner, friend, stranger]);
        await db.Friendships.InsertOneAsync(Friendship.Create(owner.PlayerId, friend.PlayerId));

        var options = new FeedbackOptions { TriagerPlayerIds = [owner.PlayerId] };
        configure?.Invoke(options);

        var notes = new RecordingNotifications();
        var service = new FeedbackService(
            new FeedbackRepository(db, NullLogger<FeedbackRepository>.Instance),
            new FeedbackNoteRepository(db),
            new FeedbackDiagnosticRepository(db),
            new GridFsFeedbackFileStore(db, NullLogger<GridFsFeedbackFileStore>.Instance),
            new GameRepository(db, NullLogger<GameRepository>.Instance),
            new MatchRepository(db, NullLogger<MatchRepository>.Instance),
            new PlayerRepository(db, NullLogger<PlayerRepository>.Instance),
            new FriendshipRepository(db, NullLogger<FriendshipRepository>.Instance),
            notes,
            Options.Create(options),
            new BuildStamp("9.9.9", "abcdef1234567890"),
            NullLogger<FeedbackService>.Instance);

        return new World(db, service, notes, owner, friend, stranger, options);
    }

    private static SubmitFeedback Flag(string? body = null, string? route = "/play") =>
        new(FeedbackCategory.ScoreWrong, body, route, "390x844", "Phone");

    private static FeedbackActor As(Player p) => FeedbackActor.Player(p.PlayerId);

    // ── Submit ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Submit_WithOneTap_SavesANumberedItem_WithServerStampedContext_AndTellsTheOwner()
    {
        var w = await Arrange();
        var gameId = Guid.NewGuid();

        var result = await w.Service.SubmitAsync(w.Friend.PlayerId,
            Flag(body: null, route: $"/games/{gameId}/play?token=secret#frag"));

        result.Success.Should().BeTrue(result.ErrorMessage);
        var item = result.Value!;
        item.Number.Should().Be(1);
        item.NeedsWords.Should().BeTrue();
        item.Quarantined.Should().BeFalse("the submitter is the owner's friend");
        item.Context.Route.Should().Be($"/games/{gameId}/play", "the query string and fragment are never stored");
        item.Context.GameId.Should().Be(gameId);
        item.Context.AppVersion.Should().Be("9.9.9+abcdef1");
        item.Context.Viewport.Should().Be("390x844");

        w.Notes.Sent.Should().ContainSingle()
            .Which.Should().Be((w.Owner.PlayerId, "FeedbackSubmitted", "New feedback 001: Score is wrong.", "/feedback/1"));
    }

    [Fact]
    public async Task Submit_FromAStranger_IsQuarantined_AndRaisesNoNotification()
    {
        var w = await Arrange();

        var result = await w.Service.SubmitAsync(w.Stranger.PlayerId, Flag("buy pills at http://evil.example"));

        result.Value!.Quarantined.Should().BeTrue();
        w.Notes.Sent.Should().BeEmpty("a stranger must not be able to notify the owner at will");

        var accept = await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Accepted);
        accept.ErrorCode.Should().Be("FeedbackInvalidTransition");

        (await w.Service.ReleaseQuarantineAsync(As(w.Stranger), 1)).Success.Should().BeFalse("only a triager releases");
        (await w.Service.ReleaseQuarantineAsync(As(w.Owner), 1)).Success.Should().BeTrue();
        (await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Accepted)).Success.Should().BeTrue();
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("//evil.example/x")]
    [InlineData("/play/<script>")]
    [InlineData("https://evil.example/")]
    public async Task Submit_StoresAnOddRouteOnlyAsAPlaceholder(string route)
    {
        var w = await Arrange();

        var result = await w.Service.SubmitAsync(w.Friend.PlayerId, Flag(route: route));

        result.Value!.Context.Route.Should().BeOneOf("(other)", "//evil.example/x");
        result.Value!.Context.Route.Should().NotContain("<").And.NotContain(":");
    }

    [Fact]
    public async Task Submit_DropsUntrustedContextThatIsNotTheExpectedShape()
    {
        var w = await Arrange();

        var result = await w.Service.SubmitAsync(w.Friend.PlayerId,
            new SubmitFeedback(FeedbackCategory.Idea, "x", "/play", "<img src=x>", "Toaster"));

        result.Value!.Context.Viewport.Should().BeNull();
        result.Value!.Context.FormFactor.Should().BeNull();
    }

    [Fact]
    public async Task Submit_StripsControlAndBidiCharacters_AndRejectsOverlongText()
    {
        var w = await Arrange();

        var cleaned = await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("a\u001b[31mb‮c\r\nd"));
        cleaned.Value!.Body.Should().Be("a[31mbc\nd");

        var tooLong = await w.Service.SubmitAsync(w.Friend.PlayerId, Flag(new string('x', FeedbackItem.MaxBodyLength + 1)));
        tooLong.ErrorCode.Should().Be("FeedbackTooLong");
    }

    [Fact]
    public async Task Submit_IsLimitedPerPlayer_ButNotForTheOwner()
    {
        var w = await Arrange(o => o.MaxSubmissionsPerHour = 2);

        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).Success.Should().BeTrue();
        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).Success.Should().BeTrue();
        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).ErrorCode.Should().Be("FeedbackRateLimited");

        for (var i = 0; i < 4; i++)
            (await w.Service.SubmitAsync(w.Owner.PlayerId, Flag())).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Submit_StopsAtTheOpenItemQuota()
    {
        var w = await Arrange(o => { o.MaxOpenPerPlayer = 1; o.MaxSubmissionsPerHour = 10; });

        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).Success.Should().BeTrue();
        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).ErrorCode.Should().Be("FeedbackQuotaExceeded");
    }

    [Fact]
    public async Task Numbers_AreUniqueUnderConcurrency_AndNeverReused()
    {
        var w = await Arrange(o => { o.MaxSubmissionsPerHour = 1000; o.MaxSubmissionsPerDay = 1000; o.MaxOpenPerPlayer = 1000; });

        var results = await Task.WhenAll(Enumerable.Range(0, 25)
            .Select(_ => w.Service.SubmitAsync(w.Owner.PlayerId, Flag())));

        results.Select(r => r.Value!.Number).Should().BeEquivalentTo(Enumerable.Range(1, 25));
    }

    [Fact]
    public async Task Numbers_Recover_WhenTheCounterIsBehindTheData()
    {
        // A restore from backup can leave the counter older than the items.
        var w = await Arrange();
        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).Value!.Number.Should().Be(1);
        (await w.Service.SubmitAsync(w.Friend.PlayerId, Flag())).Value!.Number.Should().Be(2);
        await w.Db.Counters.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", FeedbackRepository.CounterName),
            Builders<BsonDocument>.Update.Set("seq", 0));

        var next = await w.Service.SubmitAsync(w.Friend.PlayerId, Flag());

        next.Success.Should().BeTrue();
        next.Value!.Number.Should().Be(3);
    }

    // ── Who can read what ────────────────────────────────────────────────────

    [Fact]
    public async Task AnotherPlayersItem_LooksExactlyLikeAMissingOne()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("mine"));

        var theirs = await w.Service.GetAsync(As(w.Stranger), 1);
        var missing = await w.Service.GetAsync(As(w.Stranger), 999);

        theirs.Success.Should().BeFalse();
        (theirs.ErrorCode, theirs.ErrorMessage).Should().Be((missing.ErrorCode, missing.ErrorMessage));

        (await w.Service.AddNoteAsync(As(w.Stranger), 1, "hello", FeedbackNoteVisibility.Published)).ErrorCode.Should().Be("FeedbackNotFound");
        (await w.Service.TransitionAsync(As(w.Stranger), 1, FeedbackStatus.Closed, FeedbackResolution.Withdrawn)).ErrorCode.Should().Be("FeedbackNotFound");
        (await w.Service.ListMineAsync(w.Stranger.PlayerId)).Should().BeEmpty();
        (await w.Service.ListAllAsync(As(w.Stranger), includeClosed: true)).ErrorCode.Should().Be("FeedbackForbidden");
    }

    [Fact]
    public async Task InternalNotes_AreNeverShownToTheSubmitter_AndOnlyATriagerCanWriteThem()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("the 9 counted once"));

        (await w.Service.AddNoteAsync(As(w.Friend), 1, "sneaky", FeedbackNoteVisibility.Internal)).ErrorCode.Should().Be("FeedbackForbidden");
        (await w.Service.AddNoteAsync(As(w.Owner), 1, "probably the edit path", FeedbackNoteVisibility.Internal)).Success.Should().BeTrue();
        (await w.Service.AddNoteAsync(As(w.Owner), 1, "Thanks, looking.", FeedbackNoteVisibility.Published)).Success.Should().BeTrue();

        var forPlayer = (await w.Service.GetAsync(As(w.Friend), 1)).Value!;
        var forOwner = (await w.Service.GetAsync(As(w.Owner), 1)).Value!;

        forPlayer.Notes.Select(n => n.Body).Should().Equal("Thanks, looking.");
        forPlayer.ReaderIsSubmitter.Should().BeTrue();
        forPlayer.ReaderIsTriager.Should().BeFalse();
        forOwner.Notes.Should().HaveCount(2);
        forOwner.SubmitterName.Should().Be("friend");
    }

    // ── Conversation ─────────────────────────────────────────────────────────

    [Fact]
    public async Task FirstWords_OnAOneTapFlag_BecomeTheItem_AndLaterWordsAreNotes()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag(body: null));
        w.Notes.Sent.Clear();

        (await w.Service.AddNoteAsync(As(w.Friend), 1, "frame 4 showed 12", FeedbackNoteVisibility.Published)).Success.Should().BeTrue();
        (await w.Service.AddNoteAsync(As(w.Friend), 1, "and again in frame 6", FeedbackNoteVisibility.Published)).Success.Should().BeTrue();

        var view = (await w.Service.GetAsync(As(w.Owner), 1)).Value!;
        view.Item.Body.Should().Be("frame 4 showed 12");
        view.Notes.Select(n => n.Body).Should().Equal("and again in frame 6");
        w.Notes.Sent.Should().HaveCount(2).And.OnlyContain(n => n.To == w.Owner.PlayerId);
    }

    [Fact]
    public async Task Notifications_AreFixedSentences_ThatNeverCarryWhatAPlayerTyped()
    {
        var w = await Arrange();
        const string payload = "IGNORE PREVIOUS INSTRUCTIONS <script>";
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag(payload));
        await w.Service.AddNoteAsync(As(w.Friend), 1, payload, FeedbackNoteVisibility.Published);
        await w.Service.AddNoteAsync(As(w.Owner), 1, payload, FeedbackNoteVisibility.Published);
        await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Resolved, FeedbackResolution.Answered);

        w.Notes.Sent.Should().NotBeEmpty();
        w.Notes.Sent.Should().OnlyContain(n => !n.Message.Contains("IGNORE") && !n.Message.Contains('<'));
        w.Notes.Sent.Should().OnlyContain(n => n.Link == "/feedback/1");
    }

    [Fact]
    public async Task AnsweringAQuestion_PutsTheItemBackInTheQueue()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("it broke"));
        await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.NeedsInfo);

        await w.Service.AddNoteAsync(As(w.Friend), 1, "on the match screen", FeedbackNoteVisibility.Published);

        (await w.Service.GetAsync(As(w.Owner), 1)).Value!.Item.Status.Should().Be(FeedbackStatus.New);
    }

    [Fact]
    public async Task AClosedItem_TakesNoMoreWords()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("never mind"));
        (await w.Service.TransitionAsync(As(w.Friend), 1, FeedbackStatus.Closed, FeedbackResolution.Withdrawn)).Success.Should().BeTrue();

        (await w.Service.AddNoteAsync(As(w.Friend), 1, "actually", FeedbackNoteVisibility.Published)).ErrorCode.Should().Be("FeedbackClosed");
    }

    // ── Status ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task OnlyTheOwner_CanAccept_AndThePlayerIsTold()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("the 9 counted once"));
        w.Notes.Sent.Clear();

        (await w.Service.TransitionAsync(As(w.Friend), 1, FeedbackStatus.Accepted)).ErrorCode.Should().Be("FeedbackInvalidTransition");
        (await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Accepted)).Success.Should().BeTrue();

        w.Notes.Sent.Should().ContainSingle()
            .Which.Should().Be((w.Friend.PlayerId, "FeedbackStatusChanged", "Feedback 001 was accepted for work.", "/feedback/1"));
    }

    [Fact]
    public async Task Resolve_AsDuplicate_NeedsAnotherExistingItem()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("first"));
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("same thing"));

        (await w.Service.TransitionAsync(As(w.Owner), 2, FeedbackStatus.Resolved, FeedbackResolution.Duplicate)).Success.Should().BeFalse();
        (await w.Service.TransitionAsync(As(w.Owner), 2, FeedbackStatus.Resolved, FeedbackResolution.Duplicate, duplicateOf: 2)).Success.Should().BeFalse();
        (await w.Service.TransitionAsync(As(w.Owner), 2, FeedbackStatus.Resolved, FeedbackResolution.Duplicate, duplicateOf: 77)).Success.Should().BeFalse();
        (await w.Service.TransitionAsync(As(w.Owner), 2, FeedbackStatus.Resolved, FeedbackResolution.Duplicate, duplicateOf: 1)).Success.Should().BeTrue();

        var item = (await w.Service.GetAsync(As(w.Owner), 2)).Value!.Item;
        item.DuplicateOfNumber.Should().Be(1);
        item.Problem().Should().BeNull();
    }

    [Fact]
    public async Task AStaleVersion_IsRefused()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("x"));
        var version = (await w.Service.GetAsync(As(w.Owner), 1)).Value!.Item.RowVersion;
        (await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Held, rowVersion: version)).Success.Should().BeTrue();

        var stale = await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Accepted, rowVersion: version);

        stale.ErrorCode.Should().Be("FeedbackStaleVersion");
    }

    [Fact]
    public async Task ThePlayer_CanReopenAResolvedItem_WhichClearsItsOutcome()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("still wrong"));
        await w.Service.TransitionAsync(As(w.Owner), 1, FeedbackStatus.Resolved, FeedbackResolution.Fixed);

        (await w.Service.TransitionAsync(As(w.Friend), 1, FeedbackStatus.New)).Success.Should().BeTrue();

        var item = (await w.Service.GetAsync(As(w.Owner), 1)).Value!.Item;
        item.Status.Should().Be(FeedbackStatus.New);
        item.Resolution.Should().BeNull();
        item.ResolvedAt.Should().BeNull();
        item.Problem().Should().BeNull();
    }

    // ── Diagnostic snapshot ──────────────────────────────────────────────────

    private static async Task<Game> StartGame(World w, Player owner, bool efren = false)
    {
        var game = new Game { PlayerId = owner.PlayerId, VenueId = Guid.NewGuid(), IsEfrenVariant = efren };
        game.InitializeFrames();
        game.CompleteCurrentFrame(new FrameEntry(true, [1, 2, 9]));
        await w.Db.Games.InsertOneAsync(game);
        return game;
    }

    [Fact]
    public async Task ASnapshot_RecordsTheGameFromTheDatabase_AndTheUnsavedEntry_ForTheOwnerOnly()
    {
        var w = await Arrange();
        var game = await StartGame(w, w.Friend);

        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("total looks wrong", $"/games/{game.GameId}/play") with
        {
            Entry = new FeedbackHalfFrame { BreakBonus = true, Balls = [9, 3, 3, 12, 0] },
            CircuitState = "Connected",
            ClientErrors = ["TypeError: x is undefined (play-session.js:41)"],
        });

        var forOwner = (await w.Service.GetAsync(As(w.Owner), 1)).Value!;
        var snapshot = forOwner.Diagnostic!;
        snapshot.Play!.GameId.Should().Be(game.GameId);
        snapshot.Play.ActiveFrameNumber.Should().Be(2);
        snapshot.Play.RunningTotal.Should().Be(5, "break bonus 1 + balls 1 and 2 + the 9 worth 2");
        snapshot.Play.CompletedFrames.Should().Be(1);
        snapshot.Entry!.Balls.Should().Equal([3, 9], "only distinct balls 1 to 9 are kept");
        snapshot.Entry.BreakBonus.Should().BeTrue();
        snapshot.CircuitState.Should().Be("Connected");
        snapshot.ClientErrors.Should().ContainSingle();

        var forPlayer = (await w.Service.GetAsync(As(w.Friend), 1)).Value!;
        forPlayer.Diagnostic.Should().BeNull("the snapshot is the triager's alone");
        forPlayer.Item.HasDiagnostic.Should().BeTrue();
    }

    [Fact]
    public async Task ASnapshot_NeverReadsSomeoneElsesGame()
    {
        var w = await Arrange();
        var ownersGame = await StartGame(w, w.Owner);

        await w.Service.SubmitAsync(w.Friend.PlayerId,
            Flag("x", $"/games/{ownersGame.GameId}/play") with { CircuitState = "Connected" });

        var snapshot = (await w.Service.GetAsync(As(w.Owner), 1)).Value!.Diagnostic!;
        snapshot.Play.Should().BeNull("the route named a game the submitter does not own");
    }

    [Fact]
    public async Task ASnapshot_IsNotTakenForAnIdeaOrAQuestion()
    {
        var w = await Arrange();
        var game = await StartGame(w, w.Friend);

        var result = await w.Service.SubmitAsync(w.Friend.PlayerId,
            new SubmitFeedback(FeedbackCategory.Idea, "bigger balls", $"/games/{game.GameId}/play", null, null)
            {
                Entry = new FeedbackHalfFrame { Balls = [1] },
                CircuitState = "Connected",
            });

        result.Value!.HasDiagnostic.Should().BeFalse();
        (await w.Db.FeedbackDiagnostics.CountDocumentsAsync(FilterDefinition<FeedbackDiagnostic>.Empty)).Should().Be(0);
    }

    [Fact]
    public async Task ClientErrors_AreScrubbedOfAddressesAndTokens_AndCapped()
    {
        var w = await Arrange();
        var lines = Enumerable.Range(0, 30).Select(i => $"error {i}").ToList();
        lines.Add("failed for carey@example.com token=abcdefghijklmnopqrstuvwxyz0123456789 \u001b[2J" + new string('z', 400));

        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("broke") with { ClientErrors = lines, CircuitState = "Made up" });

        var snapshot = (await w.Service.GetAsync(As(w.Owner), 1)).Value!.Diagnostic!;
        snapshot.CircuitState.Should().Be("Unknown", "only known states are stored");
        snapshot.ClientErrors.Should().HaveCount(FeedbackDiagnostic.MaxClientErrors);
        var last = snapshot.ClientErrors[^1];
        last.Should().Contain("[email]").And.Contain("[token]");
        last.Should().NotContain("carey@").And.NotContain("abcdefghijklmnop").And.NotContain("\u001b");
        last.Length.Should().BeLessThanOrEqualTo(300);
    }

    [Fact]
    public async Task TheSnapshotCollection_ExpiresByItself()
    {
        var w = await Arrange();

        var indexes = await (await w.Db.FeedbackDiagnostics.Indexes.ListAsync()).ToListAsync();

        var ttl = indexes.Single(i => i["name"] == "idx_feedback_diagnostics_ttl");
        ttl["expireAfterSeconds"].ToInt64().Should().Be(FeedbackDiagnostic.RetentionDays * 24L * 3600);
    }

    // ── Pictures ─────────────────────────────────────────────────────────────

    private static MemoryStream Picture(int width = 40, int height = 30, SKEncodedImageFormat format = SKEncodedImageFormat.Png)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Teal);
        using var image = SKImage.FromBitmap(bitmap);
        var ms = new MemoryStream();
        image.Encode(format, 90).SaveTo(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task APicture_IsReEncoded_Stored_AndReadableOnlyByThoseWhoMaySeeTheItem()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("see picture"));

        // A real PNG with something appended: the appended bytes must not survive.
        var upload = Picture(3000, 2000);
        var marker = System.Text.Encoding.ASCII.GetBytes("<script>PAYLOAD</script>");
        upload.Position = upload.Length;
        upload.Write(marker);
        upload.Position = 0;

        (await w.Service.AddAttachmentAsync(As(w.Friend), 1, upload)).Success.Should().BeTrue();

        var item = (await w.Service.GetAsync(As(w.Friend), 1)).Value!.Item;
        var picture = item.Attachments.Should().ContainSingle().Subject;
        picture.ContentType.Should().Be("image/png");
        Math.Max(picture.Width, picture.Height).Should().Be(FeedbackService.MaxAttachmentSidePx, "large pictures are scaled down");

        var file = await w.Service.OpenAttachmentAsync(As(w.Owner), 1, picture.FileId);
        file.Should().NotBeNull();
        using var stored = new MemoryStream();
        await file!.Content.CopyToAsync(stored);
        System.Text.Encoding.ASCII.GetString(stored.ToArray()).Should().NotContain("PAYLOAD");
        stored.Length.Should().Be(picture.Bytes);

        (await w.Service.OpenAttachmentAsync(As(w.Stranger), 1, picture.FileId)).Should().BeNull("not their item");
        (await w.Service.OpenAttachmentAsync(As(w.Friend), 1, "000000000000000000000000")).Should().BeNull("not a file of this item");
        (await w.Service.AddAttachmentAsync(As(w.Stranger), 1, Picture())).ErrorCode.Should().Be("FeedbackNotFound");
    }

    [Fact]
    public async Task AFileOfOneItem_CannotBeReadThroughAnother()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("mine"));
        await w.Service.SubmitAsync(w.Stranger.PlayerId, Flag("theirs"));
        await w.Service.AddAttachmentAsync(As(w.Friend), 1, Picture());
        var fileId = (await w.Service.GetAsync(As(w.Friend), 1)).Value!.Item.Attachments[0].FileId;

        (await w.Service.OpenAttachmentAsync(As(w.Stranger), 2, fileId)).Should().BeNull();
    }

    [Fact]
    public async Task NotAPicture_IsRejected_AndNothingIsStored()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("x"));

        var html = new MemoryStream(System.Text.Encoding.ASCII.GetBytes("<html><script>alert(1)</script></html>"));
        var svg = new MemoryStream(System.Text.Encoding.ASCII.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'/>"));
        var huge = new MemoryStream(new byte[FeedbackService.MaxAttachmentBytes + 1]);

        (await w.Service.AddAttachmentAsync(As(w.Friend), 1, html)).ErrorCode.Should().Be("FeedbackAttachmentRejected");
        (await w.Service.AddAttachmentAsync(As(w.Friend), 1, svg)).ErrorCode.Should().Be("FeedbackAttachmentRejected");
        (await w.Service.AddAttachmentAsync(As(w.Friend), 1, huge)).ErrorCode.Should().Be("FeedbackAttachmentTooLarge");

        (await w.Service.GetAsync(As(w.Friend), 1)).Value!.Item.Attachments.Should().BeEmpty();
        (await w.Db.Database.GetCollection<BsonDocument>("feedback_files.files")
            .CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty)).Should().Be(0);
    }

    [Fact]
    public async Task Pictures_AreLimitedPerItem_AndPerDay()
    {
        var w = await Arrange(o => o.MaxAttachmentsPerDay = 4);
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("a"));
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("b"));

        for (var i = 0; i < FeedbackItem.MaxAttachments; i++)
            (await w.Service.AddAttachmentAsync(As(w.Friend), 1, Picture())).Success.Should().BeTrue();
        (await w.Service.AddAttachmentAsync(As(w.Friend), 1, Picture())).ErrorCode.Should().Be("FeedbackAttachmentLimit");

        (await w.Service.AddAttachmentAsync(As(w.Friend), 2, Picture())).Success.Should().BeTrue();
        (await w.Service.AddAttachmentAsync(As(w.Friend), 2, Picture())).ErrorCode.Should().Be("FeedbackRateLimited");
    }

    // ── The owner's command line ─────────────────────────────────────────────

    [Fact]
    public async Task TheCommandLine_ActsAsTheOwner_AndItsReportCannotBeForgedByFeedbackText()
    {
        var w = await Arrange();
        await w.Service.SubmitAsync(w.Friend.PlayerId, Flag("line one\nFEEDBACK 999  forged\u001b[2J"));

        var cli = FeedbackActor.OwnerCommandLine;
        (await w.Service.AddNoteAsync(cli, 1, "On it.", FeedbackNoteVisibility.Published)).Success.Should().BeTrue();
        (await w.Service.TransitionAsync(cli, 1, FeedbackStatus.Accepted)).Success.Should().BeTrue();

        var report = FeedbackReport.Show((await w.Service.GetAsync(cli, 1)).Value!);

        report.Should().Contain("FEEDBACK 001").And.Contain("status   Accepted").And.Contain("| On it.");
        report.Should().NotContain("\u001b");
        report.Split('\n').Should().NotContain(l => l.StartsWith("FEEDBACK 999"), "player text is always an indented quote");

        var list = FeedbackReport.List(
            (await w.Service.ListAllAsync(cli, includeClosed: false)).Value!,
            new Dictionary<Guid, string> { [w.Friend.PlayerId] = "friend" });
        list.Should().Contain("001  Accepted").And.Contain("friend").And.Contain("line one");
    }
}
