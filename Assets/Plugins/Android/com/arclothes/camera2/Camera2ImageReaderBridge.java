package com.arclothes.camera2;

import android.app.Activity;
import java.nio.ByteBuffer;

/**
 * Bridge for Unity to use Camera2 with ImageReader (RGB ByteBuffer).
 */
public class Camera2ImageReaderBridge {

    private static Camera2ImageReader imageReader;
    private static Activity activity;

    public static void setActivity(Activity a) {
        activity = a;
    }

    private static Camera2ImageReader getReader() {
        if (imageReader == null && activity != null) {
            imageReader = new Camera2ImageReader(activity);
        }
        return imageReader;
    }

    public static void startCamera(int width, int height, boolean front) {
        Camera2ImageReader r = getReader();
        if (r != null) r.startCamera(width, height, front);
    }

    public static void stopCamera() {
        if (imageReader != null) {
            imageReader.stopCamera();
        }
    }

    /** Returns direct ByteBuffer (RGB, width*height*3). Unity uses AndroidJNI.GetDirectBufferAddress. */
    public static ByteBuffer getFrameBuffer() {
        return imageReader != null ? imageReader.getFrameBuffer() : null;
    }

    public static int getBufferWidth() {
        return imageReader != null ? imageReader.getBufferWidth() : 0;
    }

    public static int getBufferHeight() {
        return imageReader != null ? imageReader.getBufferHeight() : 0;
    }
}
