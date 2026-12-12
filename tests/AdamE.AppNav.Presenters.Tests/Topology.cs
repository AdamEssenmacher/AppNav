using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    [Fact]
    public async Task UnsupportedStatesAreRefusedBeforeTouchingTheSurface()
    {
        var presenter = Presenter();
        var surface = new Surface { CheckAccess = () => Assert.Fail("Unexpected surface access.") };
        await using var attachment = await presenter.AttachAsync(surface);
        var context = new NavigationPresentationContext(NavigationState.Empty, "test");
        NavigationState[] invalid =
        [
            new([new WindowNode("other")]),
            Stack("one", "two", "three", "four", "five"),
            WithModal(Stack("home"), "undeclared"),
            WithModal(Stack("home"), "owned"),
        ];
        foreach (var state in invalid)
        {
            await Assert.ThrowsAsync<NotSupportedException>(
                () => presenter.ApplyAsync(new NavigationPlan(state), context, Token).AsTask());
        }
    }

    [Fact]
    public async Task ModalDismissalRetainsTheOriginalStackAndUsesTheEntryId()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = WithModal(Stack("root", "owner"), "owned");
        var router = Router(presenter, initial);
        var reports = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (_, args) => reports.Add(args.Reconciliation);
        await using (router)
        {
            await router.RefreshAsync(Token);
            var shown = surface.Shown!;
            Assert.Equal("modal", shown.ModalEntryId);
            surface.Shown = new NavigationSurfaceSnapshot(shown.Frame, shown.StackEntryIds, null);
            await attachment.ReportChangeAsync(shown.Frame);
        }

        var report = Assert.Single(reports);
        Assert.Equal(NavigationReconciliationSource.ModalDismissed, report.Source);
        Assert.Same(initial.ActiveWindow!.Root, router.CurrentState.ActiveWindow!.Root);
        Assert.Null(router.CurrentState.ActiveWindow.TopModal);
        Assert.Null(Assert.Single(surface.Accepted)!.Modal);
        Assert.Single(surface.Plans);
    }

    [Fact]
    public async Task RemovingAnOwnerRequiresTheModalToLeaveInTheSameObservation()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = WithModal(Stack("root", "owner"), "owned");
        var router = Router(presenter, initial);
        await using (router)
        {
            await router.RefreshAsync(Token);
            var frame = surface.Shown!.Frame;
            surface.Shown = new NavigationSurfaceSnapshot(frame, ["root"], "modal");
            await Assert.ThrowsAsync<InvalidOperationException>(() => attachment.ReportChangeAsync(frame).AsTask());
            Assert.Same(initial, router.CurrentState);
            surface.Shown = new NavigationSurfaceSnapshot(frame, ["root"], null);
            await attachment.ReportChangeAsync(frame);
        }

        Assert.Equal(Stack("root"), router.CurrentState);
        Assert.Single(router.History);
        Assert.Single(surface.Accepted);
    }

    [Fact]
    public async Task EmptyStateRendersAnIdentifiableFrame()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, NavigationState.Empty);
        await router.RefreshAsync(Token);
        Assert.Empty(surface.Shown!.StackEntryIds);
        Assert.Null(surface.Shown.ModalEntryId);
        presenter.ReconciliationRequested += (_, _) => Assert.Fail("No user change.");
        await attachment.ReportChangeAsync(surface.Shown.Frame);
    }

    [Fact]
    public async Task ReorderedForeignAndMissingRootEntriesCannotIntroduceNewRoutes()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var initial = Stack("a", "b", "c");
        await using var router = Router(presenter, initial);
        await router.RefreshAsync(Token);
        var frame = surface.Shown!.Frame;
        presenter.ReconciliationRequested += (_, _) => Assert.Fail("Unexpected reconciliation.");
        string[][] invalid = [[], ["b"], ["b", "a"], ["a", "B"], ["a", "c"], ["a", "b", "c", "d"]];
        foreach (string[] ids in invalid)
        {
            surface.Shown = new NavigationSurfaceSnapshot(frame, ids, null);
            await Assert.ThrowsAsync<InvalidOperationException>(() => attachment.ReportChangeAsync(frame).AsTask());
        }

        Assert.Same(initial, router.CurrentState);
        Assert.Empty(router.History);
        Assert.Empty(surface.Accepted);
    }

    [Fact]
    public void SnapshotCopiesTheObservedIdsAndDoesNotPrintThem()
    {
        string[] entries = ["sensitive"];
        var snapshot = new NavigationSurfaceSnapshot(new NavigationSurfaceFrame(), entries, "sensitive");
        entries[0] = "changed";
        Assert.Equal("sensitive", Assert.Single(snapshot.StackEntryIds));
        Assert.DoesNotContain("sensitive", snapshot.ToString());
        Assert.Throws<NotSupportedException>(() => ((IList<string>)snapshot.StackEntryIds)[0] = "changed");
    }
}
