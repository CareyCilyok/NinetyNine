using MongoDB.Bson;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Tests;

/// <summary>
/// Round-trips the multi-discipline aggregate through a real MongoDB.
///
/// <para>
/// Class maps compile fine and fail at runtime, so these run against a real
/// server rather than asserting on configuration objects. The interesting
/// cases are the ones NinetyNine's own storage never exercises: a rack with
/// several turns by different seats, nullable ids for guest seats, and enums
/// that will keep gaining members.
/// </para>
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class RackPersistenceTests(MongoFixture fixture)
{
    private readonly IMongoDatabase _db = fixture.GetFreshDatabase();

    private static Turn Shot(int n, int seat, TurnEndReason reason, int points = 0,
                             int[]? balls = null, bool isBreak = false, Guid? playerId = null) =>
        new()
        {
            TurnNumber = n,
            Seat = seat,
            Points = points,
            BallsPocketed = [.. balls ?? []],
            IsBreak = isBreak,
            EndReason = reason,
            PlayerId = playerId,
            EndedAt = reason == TurnEndReason.InProgress ? null : DateTime.UtcNow,
        };

    [Fact]
    public async Task Rack_RoundTrip_PreservesTurnsAndOrder()
    {
        var racks = _db.GetCollection<Rack>("racks");

        var rack = new Rack
        {
            SessionId = Guid.NewGuid(),
            RackNumber = 3,
            Discipline = GameDiscipline.OnePocket,
            BreakingSeat = 0,
            WinningSeat = 1,
            CompletedAt = DateTime.UtcNow,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.Safety, isBreak: true, playerId: Guid.NewGuid()));
        rack.Turns.Add(Shot(2, 1, TurnEndReason.Miss, points: 2, balls: [3, 7]));
        rack.Turns.Add(Shot(3, 0, TurnEndReason.Foul));
        rack.Turns.Add(Shot(4, 1, TurnEndReason.TargetReached, points: 8, balls: [1, 2, 4]));

        await racks.InsertOneAsync(rack);

        var back = await racks
            .Find(Builders<Rack>.Filter.Eq(r => r.RackId, rack.RackId))
            .FirstOrDefaultAsync();

        back.Should().NotBeNull();
        back!.RackNumber.Should().Be(3);
        back.Discipline.Should().Be(GameDiscipline.OnePocket);
        back.BreakingSeat.Should().Be(0);
        back.WinningSeat.Should().Be(1);

        back.Turns.Should().HaveCount(4);
        back.Turns.Select(t => t.TurnNumber).Should().ContainInOrder(1, 2, 3, 4);
        back.Turns.Select(t => t.Seat).Should().ContainInOrder(0, 1, 0, 1);
        back.Turns[1].BallsPocketed.Should().BeEquivalentTo([3, 7]);
        back.Turns[3].EndReason.Should().Be(TurnEndReason.TargetReached);
        back.ScoreForSeat(1).Should().Be(10);
        back.ValidateRack().Should().BeTrue();
    }

    [Fact]
    public async Task Rack_RoundTrip_PreservesNullsForOpenRackAndGuestSeat()
    {
        var racks = _db.GetCollection<Rack>("racks");

        var rack = new Rack
        {
            SessionId = Guid.NewGuid(),
            RackNumber = 1,
            Discipline = GameDiscipline.NineBall,
            BreakingSeat = 0,
            WinningSeat = null,      // still live
            CompletedAt = null,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.InProgress, isBreak: true, playerId: null));

        await racks.InsertOneAsync(rack);

        var back = await racks
            .Find(Builders<Rack>.Filter.Eq(r => r.RackId, rack.RackId))
            .FirstOrDefaultAsync();

        back!.WinningSeat.Should().BeNull();
        back.CompletedAt.Should().BeNull();
        back.IsComplete.Should().BeFalse();
        back.Turns[0].PlayerId.Should().BeNull("a guest seat has no account");
        back.Turns[0].EndReason.Should().Be(TurnEndReason.InProgress);
        back.Turns[0].EndedAt.Should().BeNull();
    }

    [Fact]
    public async Task Rack_IdsAndEnums_StoreAsReadableStrings()
    {
        // Matches the convention every other collection follows, so
        // mongo-express and mongosh stay legible.
        var racks = _db.GetCollection<Rack>("racks");
        var rack = new Rack
        {
            SessionId = Guid.NewGuid(),
            RackNumber = 1,
            Discipline = GameDiscipline.StraightPool,
            BreakingSeat = 0,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.RackExhausted, points: 14, isBreak: true));
        await racks.InsertOneAsync(rack);

        var raw = await _db.GetCollection<BsonDocument>("racks")
            .Find(new BsonDocument("_id", rack.RackId.ToString()))
            .FirstOrDefaultAsync();

        raw.Should().NotBeNull("the rack id must serialize as a string _id");
        raw!["discipline"].AsString.Should().Be("StraightPool");
        raw["sessionId"].BsonType.Should().Be(BsonType.String);
        raw["turns"].AsBsonArray[0]["endReason"].AsString.Should().Be("RackExhausted");
    }

    [Fact]
    public async Task Rack_ComputedProperties_AreNotPersisted()
    {
        var racks = _db.GetCollection<Rack>("racks");
        var rack = new Rack
        {
            SessionId = Guid.NewGuid(),
            RackNumber = 1,
            Discipline = GameDiscipline.EightBall,
            BreakingSeat = 0,
        };
        rack.Turns.Add(Shot(1, 0, TurnEndReason.Miss, isBreak: true));
        await racks.InsertOneAsync(rack);

        var raw = await _db.GetCollection<BsonDocument>("racks")
            .Find(new BsonDocument("_id", rack.RackId.ToString()))
            .FirstOrDefaultAsync();

        raw!.Contains("isComplete").Should().BeFalse();
        raw.Contains("seatsPlayed").Should().BeFalse();
        raw.Contains("isSingleTurnRack").Should().BeFalse();
        raw["turns"].AsBsonArray[0].AsBsonDocument.Contains("totalScore").Should().BeFalse();
        raw["turns"].AsBsonArray[0].AsBsonDocument.Contains("retainedTable").Should().BeFalse();
    }

    [Fact]
    public async Task Rack_UnknownField_DoesNotBreakDeserialization()
    {
        // A rolling deploy can put a document written by a newer build in
        // front of an older one; SetIgnoreExtraElements keeps that readable.
        var id = Guid.NewGuid();
        await _db.GetCollection<BsonDocument>("racks").InsertOneAsync(new BsonDocument
        {
            ["_id"] = id.ToString(),
            ["sessionId"] = Guid.NewGuid().ToString(),
            ["rackNumber"] = 1,
            ["discipline"] = "NineBall",
            ["breakingSeat"] = 0,
            ["turns"] = new BsonArray(),
            ["startedAt"] = DateTime.UtcNow,
            ["someFutureField"] = "written by a newer build",
        });

        var back = await _db.GetCollection<Rack>("racks")
            .Find(Builders<Rack>.Filter.Eq(r => r.RackId, id))
            .FirstOrDefaultAsync();

        back.Should().NotBeNull();
        back!.Discipline.Should().Be(GameDiscipline.NineBall);
    }
}
