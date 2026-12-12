package dev.adame.appnav

import android.os.Looper
import android.view.View
import android.view.ViewGroup
import androidx.activity.ComponentActivity
import androidx.compose.animation.EnterTransition
import androidx.compose.animation.ExitTransition
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.withFrameNanos
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.ComposeView
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.LifecycleEventObserver
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.navigation3.runtime.NavEntry
import androidx.navigation3.ui.NavDisplay
import kotlinx.coroutines.flow.first

interface SurfaceEvents {
    fun rendered(revision: Long, ids: Array<String>, modalId: String?)
    fun back(revision: Long)
    fun closed()
}

private class Frame(
    val revision: Long,
    val screens: Map<String, View>,
    val modalId: String? = null,
    val modal: View? = null
)

private class NativeSurface(private val activity: ComponentActivity, private var events: SurfaceEvents?) :
    View.OnAttachStateChangeListener {
    private val root = ComposeView(activity)
    private val lifecycle = activity.lifecycle
    private var stopped = false
    private val observer = LifecycleEventObserver { _, event ->
        if (event == Lifecycle.Event.ON_START) stopped = false
        if (event == Lifecycle.Event.ON_STOP) {
            stopped = true
            if (current !== acknowledged) close()
        }
        if (event == Lifecycle.Event.ON_DESTROY) close()
    }
    private var current by mutableStateOf(Frame(0, emptyMap()))
    private var acknowledged = current

    init {
        check(lifecycle.currentState != Lifecycle.State.DESTROYED)
        root.setContent {
            val frame = current
            val stack = frame.screens.keys.toList()
            if (stack.isEmpty()) {
                LaunchedEffect(frame) { acknowledge(frame) }
            } else {
                NavDisplay(
                    backStack = stack,
                    onBack = { requestBack(frame) },
                    transitionSpec = { EnterTransition.None togetherWith ExitTransition.None },
                    popTransitionSpec = { EnterTransition.None togetherWith ExitTransition.None },
                    entryProvider = { id ->
                        NavEntry(id) {
                            // NavDisplay retains entries across a refresh of the same keys.
                            val active = current
                            val screen = active.screens[id] ?: return@NavEntry
                            key(screen) {
                                AndroidView(factory = { screen }, modifier = Modifier.fillMaxSize())
                            }
                            if (id == active.screens.keys.last()) {
                                val owner = LocalLifecycleOwner.current
                                LaunchedEffect(active, owner) {
                                    owner.lifecycle.currentStateFlow.first { it == Lifecycle.State.RESUMED }
                                    acknowledge(active)
                                }
                            }
                        }
                    }
                )
            }
            frame.modal?.let { modal ->
                Dialog(onDismissRequest = { requestBack(frame) }) {
                    key(modal) { AndroidView(factory = { modal }) }
                }
            }
        }
        lifecycle.addObserver(observer)
    }

    override fun onViewAttachedToWindow(view: View) = Unit

    override fun onViewDetachedFromWindow(view: View) {
        // Another content view replaced this one. The parent is already removing the root.
        finish()
    }

    fun show(revision: Long, ids: Array<String>, screens: Array<View>, modalId: String?, modal: View?) {
        check(Looper.myLooper() == Looper.getMainLooper() && events != null)
        // A stopped window cannot acknowledge a draw or a rollback. Release the waiter
        // and force a fresh attachment instead of holding up activity replacement.
        if (stopped) return close()
        require(revision > current.revision && ids.size == screens.size && ids.toSet().size == ids.size)
        require((modalId == null) == (modal == null) && modalId !in ids)
        require(screens.toSet().size == screens.size && modal !in screens)
        screens.forEachIndexed { index, view ->
            // Cancellation can supersede a write before the current frame is composed.
            require(view.parent == null || acknowledged.screens[ids[index]] === view)
        }
        require(modal?.parent == null || acknowledged.modal === modal)
        // Constructing another host must not displace an in-flight render. Only a write
        // admitted by the presenter can replace the content of the activity.
        val install = current.revision == 0L
        current = Frame(revision, ids.zip(screens).toMap(), modalId, modal)
        if (install) {
            root.addOnAttachStateChangeListener(this)
            activity.setContentView(root)
        }
    }

    fun requestBack(frame: Frame) {
        if (current === frame && acknowledged === frame) events?.back(frame.revision)
    }

    suspend fun acknowledge(frame: Frame) {
        // A dialog has a separate window. Wait for both it and the active entry to be laid out.
        val visible = listOfNotNull(frame.screens.values.lastOrNull(), frame.modal)
        do {
            withFrameNanos { }
        } while (frame === current && (visible.any { !it.isAttachedToWindow || !it.isLaidOut } ||
                frame.modal?.hasWindowFocus() == false))
        if (frame === current && acknowledged !== frame) {
            acknowledged = frame
            events?.rendered(frame.revision, frame.screens.keys.toTypedArray(), frame.modalId)
        }
    }

    fun close() {
        check(Looper.myLooper() == Looper.getMainLooper())
        if (events == null) return
        root.removeOnAttachStateChangeListener(this)
        (root.parent as? ViewGroup)?.removeView(root)
        finish()
    }

    private fun finish() {
        val listener = events ?: return
        events = null
        lifecycle.removeObserver(observer)
        root.removeOnAttachStateChangeListener(this)
        root.disposeComposition()
        current = Frame(0, emptyMap())
        acknowledged = current
        listener.closed()
    }
}
