package com.arclothes.camera2;

import android.app.Activity;
import android.content.Context;
import android.graphics.SurfaceTexture;
import android.hardware.camera2.CameraAccessException;
import android.hardware.camera2.CameraCaptureSession;
import android.hardware.camera2.CameraCharacteristics;
import android.hardware.camera2.CameraDevice;
import android.hardware.camera2.CameraManager;
import android.hardware.camera2.CaptureRequest;
import android.os.Handler;
import android.os.HandlerThread;
import android.util.Log;
import android.view.Surface;

import java.util.Collections;

/**
 * Camera2 plugin for Unity. Captures preview to a SurfaceTexture and exposes
 * the OpenGL texture ID so Unity can use Texture2D.CreateExternalTexture (GL_TEXTURE_EXTERNAL_OES).
 */
public class Camera2Plugin {

    private static final String TAG = "Camera2Plugin";

    private final Activity activity;
    private CameraManager cameraManager;
    private CameraDevice cameraDevice;
    private CameraCaptureSession captureSession;
    private CaptureRequest.Builder previewRequestBuilder;
    private SurfaceTexture surfaceTexture;
    private HandlerThread backgroundThread;
    private Handler backgroundHandler;
    private int textureId = -1;
    private int width = 1280;
    private int height = 720;
    private boolean useFrontCamera = true;

    public Camera2Plugin(Activity activity) {
        this.activity = activity;
    }

    /**
     * Initialize and start camera. Must be called from Unity on main/UI thread.
     * Returns the OpenGL ES texture ID (for GL_TEXTURE_EXTERNAL_OES).
     */
    public int startCamera(final int width, final int height, final boolean front) {
        this.width = width;
        this.height = height;
        this.useFrontCamera = front;

        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                startCameraInternal();
            }
        });
        return textureId;
    }

    private void startCameraInternal() {
        if (cameraDevice != null) {
            stopCameraInternal();
        }

        cameraManager = (CameraManager) activity.getSystemService(Context.CAMERA_SERVICE);
        if (cameraManager == null) {
            Log.e(TAG, "CameraManager is null");
            return;
        }

        // Texture ID will be set by Unity via setTextureId before we create SurfaceTexture
        if (textureId < 0) {
            Log.e(TAG, "Texture ID not set. Call setTextureId from Unity first.");
            return;
        }

        surfaceTexture = new SurfaceTexture(textureId);
        surfaceTexture.setDefaultBufferSize(width, height);
        surfaceTexture.setOnFrameAvailableListener(new SurfaceTexture.OnFrameAvailableListener() {
            @Override
            public void onFrameAvailable(SurfaceTexture st) {
                // Unity will sample this texture each frame
            }
        });

        startBackgroundThread();
        openCamera();
    }

    /**
     * Unity creates an external texture and passes its ID so we can attach SurfaceTexture to it.
     */
    public void setTextureId(int id) {
        this.textureId = id;
    }

    /**
     * Get current texture ID (for Unity to create external texture if not yet created).
     */
    public int getTextureId() {
        return textureId;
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
        if (cameraDevice == null || surfaceTexture == null) return;

        try {
            Surface surface = new Surface(surfaceTexture);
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

    private void startBackgroundThread() {
        backgroundThread = new HandlerThread("CameraBackground");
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
            if (surfaceTexture != null) {
                surfaceTexture.release();
                surfaceTexture = null;
            }
        } catch (Exception e) {
            Log.e(TAG, "stopCamera failed", e);
        }
        stopBackgroundThread();
    }

    /**
     * Update transform matrix from SurfaceTexture (for correct orientation/uv in Unity).
     */
    public void updateTextureTransform(float[] matrix) {
        if (surfaceTexture != null) {
            surfaceTexture.getTransformMatrix(matrix);
        }
    }
}
