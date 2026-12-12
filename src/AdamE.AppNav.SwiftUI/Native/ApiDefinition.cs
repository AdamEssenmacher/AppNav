using Foundation;
using UIKit;

namespace AdamE.AppNav.SwiftUI;

[Internal]
[BaseType(typeof(NSObject), Name = "AppNavSwiftUIScene")]
interface NativeScene
{
    [Export("controller")]
    UIViewController Controller { get; }

    [Export("stack")]
    UIViewController[] Stack { get; }

    [NullAllowed, Export("sheet")]
    UIViewController Sheet { get; }

    [Export("settled")]
    bool Settled { get; }

    [Export("show:sheet:revision:observed:")]
    void Show(UIViewController[] stack, [NullAllowed] UIViewController sheet, long revision,
        System.Action<long, bool> observed);

    [Export("commit")]
    void Commit();

    [Export("disconnect:")]
    void Disconnect(System.Action completed);
}
