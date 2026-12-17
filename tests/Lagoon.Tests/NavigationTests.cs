using Lagoon.Views;
using Xunit;

namespace Lagoon.Tests;

public class NavigationTests
{
    [Fact]
    public void EveryNavigationIconHasItsOwnVectorGeometry()
    {
        string[] ids = ["\uE80F", "\uE8D6", "\uE706", "\uE8BD", "\uE916", "\uE77F", "\uE8B7",
            "\uE70B", "\uE72E", "\uE787", "\uE950", "\uF08C", "\uE8A9", "\uE715", "\uE713"];
        var paths = ids.Select(VectorGeometry.DataFor).ToArray();
        Assert.All(paths, path => Assert.False(string.IsNullOrWhiteSpace(path)));
        Assert.Equal(ids.Length, paths.Distinct().Count());
    }
}
