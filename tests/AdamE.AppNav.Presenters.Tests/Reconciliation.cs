using AdamE.AppNav.Planning;
using AdamE.AppNav.Presentation;
using AdamE.AppNav.Requests;
using AdamE.AppNav.State;
using Xunit;

namespace AdamE.AppNav.Presenters.Tests;

public sealed partial class NavigationSurfacePresenterTests
{
    [Fact]
    public async Task NativePopCommitsTheWholeObservedPrefixWithoutWritingItBack()
    {
        var initial = Stack("home", "one", "two");
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        var router = Router(presenter, initial);
        await using (router)
        {
            await router.RefreshAsync(Token);
            var frame = surface.Shown!.Frame;
            surface.Shown = new NavigationSurfaceSnapshot(frame, ["home"], null);
            await attachment.ReportChangeAsync(frame);
        }

        Assert.Single(surface.Plans);
        Assert.Equal(Stack("home"), router.CurrentState);
        Assert.Same(((StackNode)initial.ActiveWindow!.Root!).Entries[0],
            ((StackNode)router.CurrentState.ActiveWindow!.Root!).Top);
        var entry = Assert.Single(router.History);
        Assert.Equal(NavigationPlanKind.Reconcile, entry.Kind);
        Assert.Equal(NavigationRequestSource.HostReconciliation, entry.Source);
    }

    [Fact]
    public async Task ReconcileRequiresTheExactLatestReportAndALiveMatchEvenWhenIdsRepeat()
    {
        var initial = Stack("home", "one", "two");
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await presenter.ApplyAsync(new NavigationPlan(initial), new NavigationPresentationContext(initial, "a"), Token);
        var frame = surface.Shown!.Frame;
        var reports = new List<NavigationReconciliation>();
        presenter.ReconciliationRequested += (sender, arguments) =>
        {
            Assert.Same(presenter, sender);
            reports.Add(arguments.Reconciliation);
        };

        ValueTask Accept(NavigationReconciliation report) =>
            presenter.ApplyAsync(
                new NavigationPlan(report.TargetState, NavigationPlanKind.Reconcile, false, null),
                new NavigationPresentationContext(initial, "b", report), Token);

        surface.Shown = new NavigationSurfaceSnapshot(frame, ["home", "one"], null);
        await attachment.ReportChangeAsync(frame);
        surface.Shown = new NavigationSurfaceSnapshot(frame, ["home"], null);
        await attachment.ReportChangeAsync(frame);
        var latest = surface.Shown;
        Assert.Equal(2, reports.Count);
        Assert.All(reports, report => Assert.Same(initial, report.BaseState));
        surface.Shown = new NavigationSurfaceSnapshot(frame, ["home", "one"], null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accept(reports[0]).AsTask());
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accept(reports[1]).AsTask());
        surface.Shown = latest;
        var copy = new NavigationReconciliation(initial, reports[1].TargetState, reports[1].Source);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accept(copy).AsTask());
        await Accept(reports[1]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Accept(reports[1]).AsTask());
        Assert.Single(surface.Plans);
        Assert.Same(latest, surface.Shown);
        Assert.Equal("home", Assert.Single(surface.Accepted)!.Stack.Top.Id);
    }

    [Fact]
    public async Task LateFramesAndOldAttachmentsCannotReportAgainstANewerRender()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var first = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home", "two"));
        await router.RefreshAsync(Token);
        var old = surface.Shown!.Frame;
        await using var second = await presenter.AttachAsync(surface);
        await router.RefreshAsync(Token);
        var next = surface.Shown!.Frame;
        await router.RefreshAsync(Token);
        surface.Shown = new NavigationSurfaceSnapshot(surface.Shown!.Frame, ["home"], null);
        presenter.ReconciliationRequested += (_, _) => Assert.Fail("Received an obsolete report.");
        await first.ReportChangeAsync(old);
        await second.ReportChangeAsync(next);
        await first.ReportChangeAsync(surface.Shown.Frame);
    }

    [Fact]
    public async Task UserInterruptionAbortsTheWriteEvenIfTheTargetIsVisibleAgain()
    {
        var presenter = Presenter();
        var surface = new Surface();
        await using var attachment = await presenter.AttachAsync(surface);
        await using var router = Router(presenter, Stack("home"), Stack("home", "two"));
        await router.RefreshAsync(Token);
        var before = surface.Shown;
        surface.Applying = async _ =>
        {
            var pending = surface.Shown!;
            surface.Shown = new NavigationSurfaceSnapshot(pending.Frame, ["home"], null);
            await attachment.ReportChangeAsync(pending.Frame);
            surface.Shown = pending;
        };
        await Assert.ThrowsAsync<InvalidOperationException>(() => NavigateAsync(router, Token));
        Assert.Same(before, surface.Shown);
        Assert.Equal(1, surface.Rollbacks);
        Assert.Empty(router.History);
    }
}
