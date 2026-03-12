package com.arclothes.camera2;

import android.app.Activity;

/**
 * Static bridge for Unity C# to call Camera2 plugin (SurfaceTexture path).
 */
public class Camera2Bridge {

    private static Camera2Plugin plugin;
    private static Activity activity;

    public static void setActivity(Activity a) {
        activity = a;
    }

    public static Activity getActivity() {
        return activity;
    }

    private static Camera2Plugin getPlugin() {
        if (plugin == null && activity != null) {
            plugin = new Camera2Plugin(activity);
        }
        return plugin;
    }

    /** Call from Unity: start camera with SurfaceTexture (call setTextureId first from render thread). */
    public static int startCamera(int width, int height, boolean front) {
        Camera2Plugin p = getPlugin();
        return p != null ? p.startCamera(width, height, front) : -1;
    }

    public static void setTextureId(int id) {
        Camera2Plugin p = getPlugin();
        if (p != null) p.setTextureId(id);
    }

    public static void stopCamera() {
        if (plugin != null) {
            plugin.stopCamera();
        }
    }

    public static void updateTextureTransform(float[] matrix) {
        if (plugin != null) plugin.updateTextureTransform(matrix);
    }
}
