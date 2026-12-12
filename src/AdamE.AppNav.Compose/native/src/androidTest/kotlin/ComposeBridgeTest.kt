package dev.adame.appnav

import android.view.KeyEvent
import android.widget.TextView
import androidx.test.platform.app.InstrumentationRegistry
import androidx.lifecycle.Lifecycle
import androidx.test.core.app.ActivityScenario
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ComposeBridgeTest {
    @Test
    fun backRequestsAPopAndWaitsForManagedApproval() {
        val events = LinkedBlockingQueue<String>()
        lateinit var bridge: ComposeBridge
        lateinit var first: TextView
        lateinit var second: TextView
        ActivityScenario.launch(TestActivity::class.java).use { scenario ->
            scenario.onActivity { activity ->
                bridge = ComposeBridge(activity, object : SurfaceEvents {
                    override fun closed() { events.add("closed") }
                    override fun rendered(revision: Long, ids: Array<String>, modalId: String?) { events.add("rendered $revision") }
                    override fun back(revision: Long) { events.add("back $revision") }
                })
                first = TextView(activity).apply { text = "First" }
                second = TextView(activity).apply { text = "Second" }
                bridge.show(1, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("rendered 1", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(first.isShown)
                bridge.show(2, arrayOf("a", "b"), arrayOf(first, second), null, null)
            }
            assertEquals("rendered 2", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(second.isShown)
                it.onBackPressedDispatcher.onBackPressed()
            }
            assertEquals("back 2", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(second.isShown)
                bridge.show(3, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("rendered 3", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(first.isShown)
                assertFalse(second.isAttachedToWindow)
                bridge.show(4, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("rendered 4", events.poll(10, TimeUnit.SECONDS))
        }
    }

    @Test
    fun refreshReplacesViewsAndModalBackWaitsForApproval() {
        val events = LinkedBlockingQueue<String>()
        lateinit var bridge: ComposeBridge
        lateinit var first: TextView
        lateinit var replacement: TextView
        lateinit var modal: TextView
        ActivityScenario.launch(TestActivity::class.java).use { scenario ->
            scenario.onActivity { activity ->
                bridge = ComposeBridge(activity, object : SurfaceEvents {
                    override fun rendered(revision: Long, ids: Array<String>, modalId: String?) {
                        events.add("$revision ${ids.joinToString()} $modalId")
                    }
                    override fun back(revision: Long) { events.add("back $revision") }
                    override fun closed() { events.add("closed") }
                })
                first = TextView(activity).apply { text = "First" }
                replacement = TextView(activity).apply { text = "Replacement" }
                modal = TextView(activity).apply { text = "Modal" }
                bridge.show(1, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("1 a null", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                bridge.show(2, arrayOf("a"), arrayOf(replacement), "m", modal)
            }
            assertEquals("2 a m", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertFalse(first.isAttachedToWindow)
                assertTrue(replacement.isShown)
                assertTrue(modal.isShown)
            }
            InstrumentationRegistry.getInstrumentation().sendKeyDownUpSync(KeyEvent.KEYCODE_BACK)
            assertEquals("back 2", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(modal.isShown)
                // Cancel a same-key refresh before the new frame ever composes. Both old
                // views can still have parents when rollback requests them again.
                bridge.show(3, arrayOf("a"), arrayOf(first), "m", TextView(it))
                bridge.show(4, arrayOf("a"), arrayOf(replacement), "m", modal)
            }
            assertEquals("4 a m", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertTrue(replacement.isShown)
                assertTrue(modal.isShown)
                bridge.show(5, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("5 a null", events.poll(10, TimeUnit.SECONDS))
            scenario.onActivity {
                assertFalse(modal.isAttachedToWindow)
                assertFalse(replacement.isAttachedToWindow)
                assertTrue(first.isShown)
                bridge.show(6, arrayOf("a"), arrayOf(replacement), null, null)
                bridge.close()
                bridge.close()
                assertFalse(first.isAttachedToWindow)
            }
            assertEquals("closed", events.poll(10, TimeUnit.SECONDS))
            assertTrue(events.isEmpty())
        }
    }

    @Test
    fun stopInterruptsAnUnacknowledgedWriteAndAllowsReplacement() {
        val events = LinkedBlockingQueue<String>()
        val listener = object : SurfaceEvents {
            override fun rendered(revision: Long, ids: Array<String>, modalId: String?) {
                events.add("rendered $revision")
            }
            override fun back(revision: Long) { events.add("back $revision") }
            override fun closed() { events.add("closed") }
        }
        ActivityScenario.launch(TestActivity::class.java).use { scenario ->
            lateinit var bridge: ComposeBridge
            lateinit var first: TextView
            scenario.onActivity {
                first = TextView(it)
                bridge = ComposeBridge(it, listener)
                bridge.show(1, arrayOf("a"), arrayOf(first), null, null)
            }
            assertEquals("rendered 1", events.poll(10, TimeUnit.SECONDS))
            scenario.moveToState(Lifecycle.State.STARTED)
            scenario.onActivity {
                bridge.show(2, arrayOf("a"), arrayOf(TextView(it)), null, null)
            }
            scenario.moveToState(Lifecycle.State.CREATED)
            assertEquals("closed", events.poll(10, TimeUnit.SECONDS))
            scenario.moveToState(Lifecycle.State.RESUMED)
            scenario.onActivity {
                assertFalse(first.isAttachedToWindow)
                bridge = ComposeBridge(it, listener)
                bridge.show(3, arrayOf("a"), arrayOf(TextView(it)), null, null)
            }
            assertEquals("rendered 3", events.poll(10, TimeUnit.SECONDS))
            scenario.recreate()
            assertEquals("closed", events.poll(10, TimeUnit.SECONDS))
        }
    }

    @Test
    fun waitingHostDoesNotReplaceContentAndExternalRemovalInterruptsWrite() {
        val events = LinkedBlockingQueue<String>()
        val listener = object : SurfaceEvents {
            override fun rendered(revision: Long, ids: Array<String>, modalId: String?) {
                events.add("rendered $revision")
            }
            override fun back(revision: Long) { events.add("back $revision") }
            override fun closed() { events.add("closed") }
        }
        ActivityScenario.launch(TestActivity::class.java).use { scenario ->
            lateinit var first: ComposeBridge
            lateinit var second: ComposeBridge
            lateinit var replacement: TextView
            scenario.onActivity {
                first = ComposeBridge(it, listener)
                first.show(1, arrayOf("a"), arrayOf(TextView(it)), null, null)
                second = ComposeBridge(it, listener)
            }
            assertEquals("rendered 1", events.poll(3, TimeUnit.SECONDS))
            scenario.onActivity {
                replacement = TextView(it)
                second.show(2, arrayOf("a"), arrayOf(replacement), null, null)
            }
            assertEquals("closed", events.poll(3, TimeUnit.SECONDS))
            assertEquals("rendered 2", events.poll(3, TimeUnit.SECONDS))
            scenario.onActivity {
                first.close()
                assertTrue(replacement.isShown)
                second.show(3, arrayOf("a"), arrayOf(TextView(it)), null, null)
                it.setContentView(TextView(it))
            }
            assertEquals("closed", events.poll(3, TimeUnit.SECONDS))
            assertTrue(events.isEmpty())
        }
    }
}
