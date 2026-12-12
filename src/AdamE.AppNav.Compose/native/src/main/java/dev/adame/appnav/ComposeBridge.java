package dev.adame.appnav;

import android.view.View;
import androidx.activity.ComponentActivity;

public final class ComposeBridge {
    private final NativeSurface surface;

    public ComposeBridge(ComponentActivity activity, SurfaceEvents events) {
        surface = new NativeSurface(activity, events);
    }

    public void show(long revision, String[] ids, View[] screens, String modalId, View modal) {
        surface.show(revision, ids, screens, modalId, modal);
    }

    public void close() {
        surface.close();
    }
}
