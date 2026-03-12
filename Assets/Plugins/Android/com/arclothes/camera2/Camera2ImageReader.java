package com.arclothes.camera2;

import android.app.Activity;
import android.content.Context;
import android.graphics.ImageFormat;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.media.Image;
import android.media.ImageReader;
import android.os.Handler;
import android.os.HandlerThread;
import android.util.Log;
import android.view.Surface;

import java.nio.ByteBuffer;
import java.util.Collections;

/**
 * Camera2 with ImageReader: outputs RGB frames to a direct ByteBuffer.
 * Unity can read the buffer and copy to Texture2D (no OES/GL context needed).
 */
public class Camera2ImageReader {

    private static final String TAG = "Camera2ImageReader";

    private final Activity activity;
    private CameraManager cameraManager;
    private CameraDevice cameraDevice;
    private CameraCaptureSession captureSession;
    private CaptureRequest.Builder previewRequestBuilder;
    private ImageReader imageReader;
    private HandlerThread backgroundThread;
    private Handler backgroundHandler;
    private int width = 1280;
    private int height = 720;
    private boolean useFrontCamera = true;

    private ByteBuffer frameBuffer;
    private final Object bufferLock = new Object();
    private int bufferWidth, bufferHeight;
    private volatile boolean frameReady;

    public Camera2ImageReader(Activity activity) {
        this.activity = activity;
    }

    public void startCamera(final int width, final int height, final boolean front) {
        this.width = width;
        this.height = height;
        this.useFrontCamera = front;
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                startCameraInternal();
            }
        });
    }

    private void startCameraInternal() {
        if (cameraDevice != null) stopCameraInternal();

        cameraManager = (CameraManager) activity.getSystemService(Context.CAMERA_SERVICE);
        if (cameraManager == null) {
            Log.e(TAG, "CameraManager is null");
            return;
        }

        startBackgroundThread();
        imageReader = ImageReader.newInstance(width, height, ImageFormat.YUV_420_888, 2);
        imageReader.setOnImageAvailableListener(new ImageReader.OnImageAvailableListener() {
            @Override
            public void onImageAvailable(ImageReader reader) {
                Image image = null;
                try {
                    image = reader.acquireLatestImage();
                    if (image != null) copyImageToBuffer(image);
                } finally {
                    if (image != null) image.close();
                }
            }
        }, backgroundHandler);

        openCamera();
    }

    private void copyImageToBuffer(Image image) {
        int w = image.getWidth();
        int h = image.getHeight();
        int size = w * h * 3;
        ByteBuffer buf;
        synchronized (bufferLock) {
            if (frameBuffer == null || frameBuffer.capacity() != size) {
                frameBuffer = ByteBuffer.allocateDirect(size);
                bufferWidth = w;
                bufferHeight = h;
            }
            buf = frameBuffer;
        }
        yuv420ToRgb(image, buf, w, h);
        buf.rewind();
        frameReady = true;
    }

    private static void yuv420ToRgb(Image image, ByteBuffer outRgb, int width, int height) {
        Image.Plane yPlane = image.getPlanes()[0];
        Image.Plane uPlane = image.getPlanes()[1];
        Image.Plane vPlane = image.getPlanes()[2];
        ByteBuffer yBuf = yPlane.getBuffer();
        ByteBuffer uBuf = uPlane.getBuffer();
        ByteBuffer vBuf = vPlane.getBuffer();
        int yRowStride = yPlane.getRowStride();
        int yPixelStride = yPlane.getPixelStride();
        int uRowStride = uPlane.getRowStride();
        int uPixelStride = uPlane.getPixelStride();
        int vRowStride = vPlane.getRowStride();
        int vPixelStride = vPlane.getPixelStride();

        for (int row = 0; row < height; row++) {
            for (int col = 0; col < width; col++) {
                int y = yBuf.get(row * yRowStride + col * yPixelStride) & 0xff;
                int uIdx = (row / 2) * uRowStride + (col / 2) * uPixelStride;
                int vIdx = (row / 2) * vRowStride + (col / 2) * vPixelStride;
                int u = uBuf.get(uIdx) & 0xff;
                int v = vBuf.get(vIdx) & 0xff;
                int r = (int) (y + 1.402 * (v - 128));
                int g = (int) (y - 0.344 * (u - 128) - 0.714 * (v - 128));
                int b = (int) (y + 1.772 * (u - 128));
                outRgb.put((byte) Math.max(0, Math.min(255, r)));
                outRgb.put((byte) Math.max(0, Math.min(255, g)));
                outRgb.put((byte) Math.max(0, Math.min(255, b)));
            }
        }
    }

    /** Returns direct ByteBuffer (RGB) for Unity to read via GetDirectBufferAddress. */
    public ByteBuffer getFrameBuffer() {
        synchronized (bufferLock) {
            return frameBuffer != null ? frameBuffer.duplicate() : null;
        }
    }

    public int getBufferWidth() { return bufferWidth; }
    public int getBufferHeight() { return bufferHeight; }
    public boolean isFrameReady() { return frameReady; }

    public void stopCamera() {
        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                stopCameraInternal();
            }
        });
    }

    private void stopCameraInternal() {
        try {
            if (captureSession != null) {
                captureSession.close();
                captureSession = null;
            }
            if (cameraDevice != null) {
                cameraDevice.close();
                cameraDevice = null;
            }
            if (imageReader != null) {
                imageReader.close();
                imageReader = null;
            }
        } catch (Exception e) {
            Log.e(TAG, "stopCamera failed", e);
        }
        stopBackgroundThread();
        synchronized (bufferLock) {
            frameBuffer = null;
        }
    }

    private void startBackgroundThread() {
        backgroundThread = new HandlerThread("Camera2ImageReader");
        backgroundThread.start();
        backgroundHandler = new Handler(backgroundThread.getLooper());
    }

    private void stopBackgroundThread() {
        if (backgroundThread != null && backgroundThread.isAlive()) {
            backgroundThread.quitSafely();
            try {
                backgroundThread.join(1000);
            } catch (InterruptedException e) {
                Log.e(TAG, "join interrupted", e);
            }
            backgroundThread = null;
            backgroundHandler = null;
        }
    }

    private void openCamera() {
        try {
            String cameraId = getCameraId(useFrontCamera);
            if (cameraId == null) {
                Log.e(TAG, "No camera found");
                return;
            }
            cameraManager.openCamera(cameraId, new CameraDevice.StateCallback() {
                @Override
                public void onOpened(CameraDevice camera) {
                    cameraDevice = camera;
                    createCaptureSession();
                }

                @Override
                public void onDisconnected(CameraDevice camera) {
                    cameraDevice = null;
                }

                @Override
                public void onError(CameraDevice camera, int error) {
                    Log.e(TAG, "Camera error: " + error);
                    cameraDevice = null;
                }
            }, backgroundHandler);
        } catch (CameraAccessException e) {
            Log.e(TAG, "openCamera failed", e);
        }
    }

    private String getCameraId(boolean front) {
        try {
            String[] ids = cameraManager.getCameraIdList();
            for (String id : ids) {
                CameraCharacteristics characteristics = cameraManager.getCameraCharacteristics(id);
                Integer facing = characteristics.get(CameraCharacteristics.LENS_FACING);
                if (facing != null && facing == (front ? CameraCharacteristics.LENS_FACING_FRONT : CameraCharacteristics.LENS_FACING_BACK)) {
                    return id;
                }
            }
            return ids.length > 0 ? ids[0] : null;
        } catch (CameraAccessException e) {
            Log.e(TAG, "getCameraId failed", e);
            return null;
        }
    }

    private void createCaptureSession() {
        if (cameraDevice == null || imageReader == null) return;
        try {
            Surface surface = imageReader.getSurface();
            previewRequestBuilder = cameraDevice.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW);
            previewRequestBuilder.addTarget(surface);
            cameraDevice.createCaptureSession(Collections.singletonList(surface),
                    new CameraCaptureSession.StateCallback() {
                        @Override
                        public void onConfigured(CameraCaptureSession session) {
                            captureSession = session;
                            try {
                                previewRequestBuilder.set(CaptureRequest.CONTROL_AF_MODE,
                                        CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO);
                                captureSession.setRepeatingRequest(previewRequestBuilder.build(), null, backgroundHandler);
                            } catch (CameraAccessException e) {
                                Log.e(TAG, "setRepeatingRequest failed", e);
                            }
                        }

                        @Override
                        public void onConfigureFailed(CameraCaptureSession session) {
                            Log.e(TAG, "createCaptureSession failed");
                        }
                    }, backgroundHandler);
        } catch (CameraAccessException e) {
            Log.e(TAG, "createCaptureSession failed", e);
        }
    }
}
