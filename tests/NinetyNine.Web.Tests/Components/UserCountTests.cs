using System.Reflection;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NinetyNine.Repository.Repositories;
using NinetyNine.Web.Components.Shared;

namespace NinetyNine.Web.Tests.Components;

public class UserCountTests : BunitContext
{
    /// <summary>A repository that can only count.</summary>
    public class CountingRepository : DispatchProxy
    {
        public Func<Task<long>> Count { get; set; } = () => Task.FromResult(0L);
        public int Calls { get; private set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IPlayerRepository.CountActiveAsync)) throw new NotSupportedException(method?.Name);
            Calls++;
            return Count();
        }
    }

    private CountingRepository Counting(Func<Task<long>> count)
    {
        var repository = DispatchProxy.Create<IPlayerRepository, CountingRepository>();
        var counter = (CountingRepository)(object)repository;
        counter.Count = count;
        Services.AddMemoryCache();
        Services.AddSingleton(repository);
        return counter;
    }

    [Theory]
    [InlineData(1, "1 user")]
    [InlineData(6, "6 users")]
    public void ItSaysHowMany_AndAsksOnlyOnce(long count, string text)
    {
        var counter = Counting(() => Task.FromResult(count));
        Render<UserCount>().Find(".nn-user-count").TextContent.Should().Be(text);
        Render<UserCount>().Find(".nn-user-count").TextContent.Should().Be(text);
        counter.Calls.Should().Be(1);
    }

    [Fact]
    public void WhenItCannotCount_ThePageStillRenders()
    {
        Counting(() => Task.FromException<long>(new TimeoutException()));
        Render<UserCount>().Markup.Trim().Should().BeEmpty();
    }
}
