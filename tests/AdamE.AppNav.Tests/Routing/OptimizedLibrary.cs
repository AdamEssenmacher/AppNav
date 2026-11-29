using System.Diagnostics;
using System.Reflection;
using AdamE.AppNav.Routing;
using Xunit;

namespace AdamE.AppNav.Tests.Routing;

// For the tests whose allocation budget holds only when the JIT optimizes the library: the library converts a generic
// value to its own type through a cast that an optimizing JIT removes and that otherwise allocates a box, which is
// exactly what those tests assert is absent. A Debug build of the library turns the optimizer off, so such a test
// skips there, with a reason that says how to run it, rather than fail for a reason the change under test did not
// cause.
internal static class OptimizedLibrary
{
    private static readonly bool IsOptimized =
        typeof(RouteTable).Assembly.GetCustomAttribute<DebuggableAttribute>() is not { IsJITOptimizerDisabled: true };

    public static void Require()
    {
        Assert.SkipUnless(
            IsOptimized,
            "This allocation budget holds only when the library is built with optimizations. " +
            "Run the tests in the Release configuration: dotnet test AppNav.slnx -c Release");
    }
}
