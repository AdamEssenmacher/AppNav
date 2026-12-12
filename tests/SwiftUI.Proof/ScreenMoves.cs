using AdamE.AppNav;
using AdamE.AppNav.State;
using AdamE.AppNav.SwiftUI;
using UIKit;

internal sealed partial class Scenario
{
    private async Task CheckMovesAsync(IRouterNavigator router, SwiftUIScene scene)
    {
        var root = Active("Home");
        var home = Stack("Home");
        var detail = router.CurrentState;
        var sheet = WithSheet(detail, new ModalNode("sheet", new RouteEntry("editor", new Page("Editor"))));

        // Move the very same route occurrence between native containers.
        var moving = _screens[^1];
        var entry = ((StackNode)detail.ActiveWindow!.Root!).Top;
        var asSheet = home.WithWindow(home.ActiveWindow!.PushModal(new ModalNode("sheet", entry)));
        using var cancelMove = new CancellationTokenSource();
        _onAppearance = cancelMove.Cancel;
        try
        {
            await NavigateAsync(asSheet, cancelMove.Token);
            throw new InvalidOperationException("A cancelled move completed.");
        }
        catch (OperationCanceledException) when (cancelMove.IsCancellationRequested)
        {
            Check(!moving.Released && _screens[^1].Released && moving.Lease == _screens[^1].Lease,
                "Rolled back the wrong mount");
            Visible(moving, scene);
        }

        Console.WriteLine("APPNAV STACK TO SHEET");
        await NavigateAsync(asSheet);
        var modal = _screens[^1];
        Visible(modal, scene);
        Check(moving.Released && modal != moving && modal.Lease == moving.Lease &&
            IsChildOf(modal, scene.Root.PresentedViewController),
            "The moved entry is not in its sheet");
        Console.WriteLine("APPNAV SHEET TO STACK");
        await NavigateAsync(detail);
        var restored = _screens[^1];
        Visible(restored, scene);
        Check(modal.Released && restored != modal && restored.Lease == moving.Lease &&
            IsChildOf(restored, scene.Root) && scene.Root.PresentedViewController is null,
            "The moved entry is not in its stack");

        Console.WriteLine("APPNAV DIVERGENT STACK");
        await NavigateAsync(Stack("Home", "A", "Detail"));
        var before = Active("Detail");
        Visible(before, scene);
        Check(restored.Released && before.Lease == moving.Lease, "Changed slot");
        await NavigateAsync(Stack("Home", "B", "Detail"));
        var after = Active("Detail");
        Check(before.Released && after.Lease == before.Lease && root == Active("Home"),
            "Changed ancestor did not remount the suffix");
        Visible(after, scene);

        Console.WriteLine("APPNAV OWNED SHEET");
        var owned = new ModalNode("owned", new RouteEntry("inspector", new Page("Inspector")));
        await NavigateAsync(WithSheet(Stack("Home", "B", "Detail"), owned));
        var inspector = Active("inspector");
        await NavigateAsync(WithSheet(Stack("Home", "C", "Detail"), owned));
        Visible(Active("inspector"), scene);
        Check(after.Released && after.Lease == Active("Detail").Lease && root == Active("Home") &&
            Active("inspector") == inspector, "Changed ancestor under sheet");
        await router.BackAsync(expectedModalEntryId: "inspector");
        Visible(Active("Detail"), scene);
        await NavigateAsync(detail);

        Console.WriteLine("APPNAV COVERED PUSH");
        await NavigateAsync(sheet);
        var retained = Active("Detail");
        var editor = Active("editor");
        await NavigateAsync(WithSheet(Stack("Home", "Detail", "Added"), sheet.ActiveWindow!.TopModal!));
        Visible(Active("editor"), scene);
        Check(retained == Active("Detail") && editor == Active("editor"),
            "Unchanged parent under sheet");
        await router.BackAsync(expectedModalEntryId: "editor");
        Visible(Active("Added"), scene);
        await router.BackAsync();
        Visible(retained, scene);
        var oldHome = Active("Home");
        var oldDetail = Active("Detail");
        Console.WriteLine("APPNAV ROOT SWAP");
        await NavigateAsync(Stack("Detail", "Home"));
        Check(oldHome.Released && oldDetail.Released && Active("Home").Lease == oldHome.Lease &&
            Active("Detail").Lease == oldDetail.Lease, "Root swap");
        Visible(Active("Home"), scene);
        await NavigateAsync(detail);

        Task NavigateAsync(NavigationState state, CancellationToken token = default) =>
            NavigateToAsync(router, state, token);
    }

    private static NavigationState WithSheet(NavigationState state, ModalNode sheet) =>
        state.WithWindow(state.ActiveWindow!.PushModal(sheet));

    private Screen Active(string id) => _screens.Single(screen => !screen.Released && screen.Lease.Entry.Id == id);

    private static bool IsChildOf(UIViewController child, UIViewController? owner)
    {
        for (var parent = child.ParentViewController; parent is not null; parent = parent.ParentViewController)
            if (parent == owner)
                return true;
        return false;
    }
}
