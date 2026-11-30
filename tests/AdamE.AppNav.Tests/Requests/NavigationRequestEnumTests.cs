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

    [Fact]
    public void EverySourceHasItsOwnValue()
    {
        NavigationRequestSource[] values = Enum.GetValues<NavigationRequestSource>();

        Assert.Equal(values.Length, values.Distinct().Count());
        Assert.All(values, value => Assert.True(Enum.IsDefined(value)));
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

    [Fact]
    public void EveryDispositionHasItsOwnValue()
    {
        RouterNavigationDisposition[] values = Enum.GetValues<RouterNavigationDisposition>();

        Assert.Equal(values.Length, values.Distinct().Count());
        Assert.All(values, value => Assert.True(Enum.IsDefined(value)));
    }
}
