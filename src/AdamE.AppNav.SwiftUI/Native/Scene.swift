import SwiftUI

@MainActor @objc(AppNavSwiftUIScene)
final class Scene: NSObject {
    private let surface = Surface()
    private lazy var root = SceneController(rootView: Shell(surface: surface))
    @objc var controller: UIViewController { root }

    @objc var stack: [UIViewController] { surface.stack.map(\.controller) }
    @objc var sheet: UIViewController? { surface.sheet?.controller }
    @objc var settled: Bool { surface.settled }

    @objc func show(_ stack: [UIViewController], sheet: UIViewController?, revision: Int64,
                    observed: @escaping (Int64, Bool) -> Void) {
        surface.host = controller
        surface.observed = observed
        surface.revision = revision
        surface.busy = true
        surface.update(stack.map(Screen.init), sheet.map(Screen.init))
    }

    @objc func commit() {
        surface.busy = false
    }

    @objc func disconnect(_ completed: @escaping () -> Void) {
        surface.stop()
        Task { @MainActor in
            // Do not unmount a controller during an active push or dismissal.
            while surface.inTransition {
                try? await Task.sleep(for: .milliseconds(16))
            }
            if root.presentedViewController != nil {
                await withCheckedContinuation { done in
                    root.dismiss(animated: false) { done.resume() }
                }
            }
            if let window = root.viewIfLoaded?.window, window.rootViewController === root {
                window.rootViewController = nil
            }
            // UIKit detaches the view before it forwards viewDidDisappear.
            // Keep both generations of screens alive through that forwarding.
            while root.appeared || surface.inTransition {
                try? await Task.sleep(for: .milliseconds(16))
            }
            completed()
        }
    }
}

private final class SceneController: UIHostingController<Shell> {
    private(set) var appeared = false

    override func viewDidAppear(_ animated: Bool) {
        super.viewDidAppear(animated)
        appeared = true
    }

    override func viewDidDisappear(_ animated: Bool) {
        super.viewDidDisappear(animated)
        appeared = false
    }
}

private struct Screen: Identifiable, Hashable {
    let controller: UIViewController
    var id: ObjectIdentifier { ObjectIdentifier(controller) }
    static func == (lhs: Self, rhs: Self) -> Bool { lhs.id == rhs.id }
    func hash(into hasher: inout Hasher) { hasher.combine(id) }
}

@MainActor @Observable
private final class Surface {
    weak var host: UIViewController?
    var stack: [Screen] = []
    var sheet: Screen?
    var busy = false
    var revision: Int64 = 0
    var change: Int64 = 0
    var stackIdentity: Int64 = 0
    var observed: ((Int64, Bool) -> Void)?
    var settled = true
    private var departing: Set<Screen> = []
    private var observation: Task<Void, Never>?
    private var screens: [Screen] { stack + [sheet].compactMap { $0 } }

    var inTransition: Bool {
        host?.transitionCoordinator != nil ||
            (screens + departing).contains { $0.controller.transitionCoordinator != nil }
    }

    func pop(_ path: [Screen]) {
        guard !busy, sheet == nil, let root = stack.first,
              path.count < stack.count - 1, stack.dropFirst().starts(with: path) else { return }
        update([root] + path, nil)
    }

    func update(_ next: [Screen], _ modal: Screen?) {
        observation?.cancel()
        settled = false
        departing.formUnion(screens)
        // A replacement at the same depth can keep an old SwiftUI destination alive.
        // Keep the native stack for pushes and pops, rebuild it for divergent paths.
        if !next.starts(with: stack) && !stack.starts(with: next) {
            stackIdentity += 1
        }
        stack = next
        sheet = modal
        departing.subtract(screens)
        change += 1
    }

    func stop() {
        observed = nil
        observation?.cancel()
        busy = true
    }

    // The marker belongs to the scene, independent of path and sheet identity. It
    // observes every SwiftUI update, including an equal path and an empty stack.
    func rendered(_ stamp: Int64) {
        guard stamp == change, !settled, observed != nil else { return }
        observation?.cancel()
        observation = Task { @MainActor [weak self] in
            while !Task.isCancelled, let self, self.change == stamp {
                if self.isVisible {
                    self.departing.removeAll()
                    self.settled = true
                    self.observed?(self.revision, !self.busy)
                    return
                }
                try? await Task.sleep(for: .milliseconds(16))
            }
        }
    }

    private var isVisible: Bool {
        guard let host, let window = host.viewIfLoaded?.window,
              !inTransition, !departing.contains(where: { $0.controller.viewIfLoaded?.window != nil })
        else { return false }
        if let sheet {
            return host.presentedViewController != nil && sheet.controller.viewIfLoaded?.window === window
        }
        guard host.presentedViewController == nil else { return false }
        guard let top = stack.last else { return true }
        return top.controller.viewIfLoaded?.window === window
    }
}

private struct Shell: View {
    let surface: Surface

    var body: some View {
        NavigationStack(path: Binding(
            get: { Array(surface.stack.dropFirst()) },
            set: { surface.pop($0) }
        )) {
            Group {
                if let root = surface.stack.first {
                    content(root)
                } else {
                    Color.clear
                }
            }
            .navigationDestination(for: Screen.self) { content($0) }
        }
        .id(surface.stackIdentity)
        .allowsHitTesting(!surface.busy)
        .sheet(item: Binding(
            get: { surface.sheet },
            set: { value in
                guard value == nil, surface.sheet != nil, !surface.busy else { return }
                surface.update(surface.stack, nil)
            }
        )) { screen in
            content(screen)
                .interactiveDismissDisabled(surface.busy)
                .allowsHitTesting(!surface.busy)
        }
        .onChange(of: surface.change, initial: true) { _, stamp in surface.rendered(stamp) }
    }

    private func content(_ screen: Screen) -> some View {
        ControllerView(screen: screen)
            .id(screen.id)
            .navigationTitle(screen.controller.title ?? "")
    }
}

private struct ControllerView: UIViewControllerRepresentable {
    let screen: Screen
    func makeUIViewController(context: Context) -> UIViewController { screen.controller }
    func updateUIViewController(_ controller: UIViewController, context: Context) {}
}
