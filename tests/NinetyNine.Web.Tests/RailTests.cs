using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

public class RailTests
{
    [Fact]
    public void TwoTabs_AreOnePersonOnTheRail()
    {
        var rail = new Rail();
        var (table, viewer) = (Guid.NewGuid(), Guid.NewGuid());

        var first = rail.Join(table, viewer);
        var second = rail.Join(table, viewer);
        rail.Join(table, Guid.NewGuid());
        rail.Count(table).Should().Be(2);

        first.Dispose();
        first.Dispose();
        rail.Count(table).Should().Be(2, "the other tab is still open");
        second.Dispose();
        rail.Count(table).Should().Be(1);
        rail.Count(Guid.NewGuid()).Should().Be(0);
    }

    [Fact]
    public void AClosedPage_DoesNotStopTheOthersHearing()
    {
        var rail = new Rail();
        var heard = 0;
        rail.ScoreChanged += _ => throw new ObjectDisposedException("page");
        rail.ScoreChanged += ids => heard = ids.Count;

        rail.Announce(Guid.NewGuid(), Guid.NewGuid());

        heard.Should().Be(2);
    }

    [Fact]
    public void TheRail_SaysWhoIsOnIt_InTheOrderTheyCame()
    {
        var rail = new Rail();
        var (table, tom, jeri) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var first = rail.Join(table, tom);
        rail.Join(table, jeri);
        rail.Join(table, tom);
        rail.Who(table).Should().Equal(tom, jeri);

        first.Dispose();
        rail.Who(table).Should().Equal([tom, jeri], "tom's other tab is still open");
        rail.Who(Guid.NewGuid()).Should().BeEmpty();
    }
}
