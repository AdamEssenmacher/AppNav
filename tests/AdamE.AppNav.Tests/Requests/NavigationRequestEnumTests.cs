using AdamE.AppNav.Requests;
using Xunit;

namespace AdamE.AppNav.Tests.Requests;

// The sources and dispositions of a navigation request. What each means is for the layers that read them; these
// tests pin the members, so that one is not removed or renamed unnoticed, and the default of each, which is what a
// request has when its maker says nothing.
public sealed class NavigationRequestEnumTests
{
    [Fact]
    public void TheDefaultSourceIsUnknown()
    {
        Assert.Equal(NavigationRequestSource.Unknown, default(NavigationRequestSource));
        Assert.Equal(0, (int)NavigationRequestSource.Unknown);
    }

    [Fact]
    public void TheSourcesAreTheOnesDocumented()
    {
        Assert.Equal(
            [
                "Unknown",
                "InAppCommand",
                "AppLink",
                "Push",
                "QrCode",
                "Test",
                "HostReconciliation",
                "HostBack",
            ],
            Enum.GetNames<NavigationRequestSource>());
    }

    // A value is compiled into the code that uses it, so the number of a source never changes once released.
    [Theory]
    [InlineData(NavigationRequestSource.Unknown, 0)]
    [InlineData(NavigationRequestSource.InAppCommand, 1)]
    [InlineData(NavigationRequestSource.AppLink, 2)]
    [InlineData(NavigationRequestSource.Push, 3)]
    [InlineData(NavigationRequestSource.QrCode, 4)]
    [InlineData(NavigationRequestSource.Test, 5)]
    [InlineData(NavigationRequestSource.HostReconciliation, 6)]
    [InlineData(NavigationRequestSource.HostBack, 7)]
    public void EverySourceKeepsItsNumber(NavigationRequestSource source, int number)
    {
        Assert.Equal(number, (int)source);
    }

    [Fact]
    public void EverySourceHasItsOwnValue()
    {
        NavigationRequestSource[] values = Enum.GetValues<NavigationRequestSource>();

        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Fact]
    public void TheDefaultDispositionIsAuto()
    {
        Assert.Equal(RouterNavigationDisposition.Auto, default(RouterNavigationDisposition));
        Assert.Equal(0, (int)RouterNavigationDisposition.Auto);
    }

    [Fact]
    public void TheDispositionsAreTheOnesDocumented()
    {
        Assert.Equal(
            ["Auto", "Contextual", "Canonical", "ReplaceCurrent"],
            Enum.GetNames<RouterNavigationDisposition>());
    }

    // A value is compiled into the code that uses it, so the number of a disposition never changes once released.
    [Theory]
    [InlineData(RouterNavigationDisposition.Auto, 0)]
    [InlineData(RouterNavigationDisposition.Contextual, 1)]
    [InlineData(RouterNavigationDisposition.Canonical, 2)]
    [InlineData(RouterNavigationDisposition.ReplaceCurrent, 3)]
    public void EveryDispositionKeepsItsNumber(RouterNavigationDisposition disposition, int number)
    {
        Assert.Equal(number, (int)disposition);
    }

    [Fact]
    public void EveryDispositionHasItsOwnValue()
    {
        RouterNavigationDisposition[] values = Enum.GetValues<RouterNavigationDisposition>();

        Assert.Equal(values.Length, values.Distinct().Count());
    }
}
