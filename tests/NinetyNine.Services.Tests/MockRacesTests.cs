using System.Text.Json;
using NinetyNine.Model;
using NinetyNine.Services.SeedData;

namespace NinetyNine.Services.Tests;

/// <summary>The mock races, as they are committed in <c>mock-races.json</c>.</summary>
public class MockRacesTests
{
    private static readonly string[] MockAmateurs = [.. MockDataTemplates.Amateurs.Select(a => a.DisplayName)];

    private static string SnapshotPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "NinetyNine.sln"))) dir = dir.Parent;
        return Path.Combine(dir.FullName, "src", "NinetyNine.Services", "SeedData", "mock-races.json");
    }

    private sealed record RacesFile(RaceRow[] Races);
    private sealed record RaceRow(
        string Key, GameDiscipline Game, SessionFormat Format, int FirstBreakingSeat, SessionOptions Options,
        SeatRow[] Seats, SessionStatus Status, int? WinningSeat, RackRow[] Racks);
    private sealed record SeatRow(
        string? DisplayName, string? GuestName, bool Ghost, int? Target, int? RackTarget,
        int StartingScore, bool HasTheBreaks, int[]? SpotBalls);
    private sealed record RackRow(
        int RackNumber, int BreakingSeat, int? WinningSeat, RackEndReason? EndReason, int[] SeatScores, EventRow[] Events);
    private sealed record EventRow(
        TableEventKind Kind, BreakOutcome? Break, FoulKind? Foul, TableChoice? Choice, List<int>? Balls, int Count);

    [Fact]
    public void Snapshot_ReplaysThroughTheEngine_ToTheResultsItClaims()
    {
        var races = JsonSerializer.Deserialize<RacesFile>(
            File.ReadAllText(SnapshotPath()), MockDataSnapshot.JsonOptions)!.Races;
        races.Select(r => r.Key).Should().OnlyHaveUniqueItems();

        foreach (var race in races)
        {
            var session = new PlaySession
            {
                Format = race.Format,
                Options = race.Options,
                Seats = [.. race.Seats.Select(s => new Seat
                {
                    Players = s.Ghost ? [] : [new SeatPlayer
                    {
                        PlayerId = s.DisplayName is null ? null : Guid.NewGuid(), GuestName = s.GuestName,
                    }],
                    IsGhost = s.Ghost,
                    Target = s.Target,
                    RackTarget = s.RackTarget,
                    StartingScore = s.StartingScore,
                    HasTheBreaks = s.HasTheBreaks,
                    Spot = s.SpotBalls is null ? null : new SpotBalls { Balls = [.. s.SpotBalls] },
                })],
                Parts = [new SessionPart { Discipline = race.Game, FirstBreakingSeat = race.FirstBreakingSeat }],
            };
            session.Validate().Should().BeNull(race.Key);

            var racks = new List<Rack>();
            foreach (var row in race.Racks)
            {
                var because = $"{race.Key}, rack {row.RackNumber}";
                SessionScorer.Score(session, session.Parts[0], racks).WinningSeat.Should().BeNull(because + " was still to play");
                var setup = SessionScorer.SetupFor(session, session.Parts[0], row.RackNumber, racks);
                setup.BreakingSeat.Should().Be(row.BreakingSeat, because);

                var rack = new Rack { RackNumber = row.RackNumber };
                foreach (var e in row.Events)
                    RackEngine.Record(rack, setup, new TableEvent
                    {
                        Kind = e.Kind,
                        Break = e.Break,
                        Foul = e.Foul,
                        Choice = e.Choice,
                        Balls = e.Balls ?? [],
                        Count = e.Count,
                    }).Problem.Should().BeNull(because);

                rack.ValidateRack().Should().BeTrue(because);
                rack.WinningSeat.Should().Be(row.WinningSeat, because);
                rack.EndReason.Should().Be(row.EndReason, because);
                rack.SeatScores.Should().Equal(row.SeatScores, because);
                racks.Add(rack);
            }

            SessionScorer.Score(session, session.Parts[0], racks).WinningSeat.Should().Be(race.WinningSeat, race.Key);
            racks[^1].IsComplete.Should().Be(race.Status == SessionStatus.Completed, race.Key);
        }
    }

    [Fact]
    public void Races_CoverEveryGame_AndAlwaysHaveAMockPlayer_AndNeverAPro()
    {
        MockRaces.Templates.Select(t => t.Game).Distinct()
            .Should().BeEquivalentTo(RuleSet.Supported.Select(r => r.Discipline));
        var pros = MockDataTemplates.Pros.Select(p => p.DisplayName).ToList();
        foreach (var race in MockRaces.Templates)
        {
            var names = race.Seats.Select(s => s.Player).OfType<string>().ToList();
            names.Should().Contain(n => MockAmateurs.Contains(n), $"--prune finds {race.Key} by its mock player");
            names.Should().NotContain(n => pros.Contains(n), "those are real people");
            if (race.Venue is not null) DataSeeder.SeededVenueNames.Should().Contain(race.Venue);
        }
    }

    [Fact]
    public void Snapshot_IsWhatTheSeedPlays()
    {
        var dir = Directory.CreateTempSubdirectory("mock-races");
        try
        {
            File.ReadAllText(MockDataExporter.WriteRacesSnapshot(dir.FullName)).Should().Be(
                File.ReadAllText(SnapshotPath()), "regenerate the snapshots after changing a race or the rules");
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }
}
