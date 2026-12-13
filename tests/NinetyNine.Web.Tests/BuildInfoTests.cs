using NinetyNine.Web;

namespace NinetyNine.Web.Tests;

public class BuildInfoTests
{
    [Theory]
    [InlineData("0.11.0+ecf32b4a1ec6b539e9a5a4f1e21e7b82c64e86aa", "0.11.0", "ecf32b4a1ec6b539e9a5a4f1e21e7b82c64e86aa")]
    [InlineData("0.11.0+ECF32B4", "0.11.0", "ecf32b4")]
    [InlineData("0.11.0", "0.11.0", null)]
    [InlineData("0.11.0+", "0.11.0", null)]
    [InlineData("0.11.0+local-build", "0.11.0", null)]
    [InlineData("", "unknown", null)]
    [InlineData(null, "unknown", null)]
    public void Parse_SplitsVersionAndCommit(string? informational, string version, string? commit)
    {
        BuildInfo.Parse(informational).Should().Be((version, commit));
    }

    [Fact]
    public void ThisBuild_ReportsTheProjectVersion()
    {
        BuildInfo.Version.Should().MatchRegex(@"^\d+\.\d+\.\d+");
    }
}
