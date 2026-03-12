using System.Collections;
using System.Collections.Generic;
using Mediapipe;
using Mediapipe.Tasks.Components.Containers;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using Mediapipe.Unity;
using Mediapipe.Unity.Sample;
using Mediapipe.Unity.Sample.PoseLandmarkDetection;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Feeds frames from Camera2Receiver into MediaPipe PoseLandmarker
/// and passes a simplified body root to MediaPipeBodyDriver / ARClothesController.
/// </summary>
public class Camera2PoseLandmarkerBridge : MonoBehaviour
{
    [Header("Inputs")]
    public Camera2Receiver camera2Receiver;
    public MediaPipeBodyDriver bodyDriver;

    [Header("Pose config")]
    public PoseLandmarkDetectionConfig poseConfig = new PoseLandmarkDetectionConfig();
    [Tooltip("Use world landmarks (meters). Usually false for screen-mapped AR overlay.")]
    public bool useWorldLandmarks = false;

    private PoseLandmarker _poseLandmarker;
    private Mediapipe.Unity.Experimental.TextureFramePool _textureFramePool;
    private bool _running;

    private void OnDestroy()
    {
        StopAllCoroutines();
        _running = false;
        _textureFramePool?.Dispose();
        _textureFramePool = null;
    }

    private void Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        StartCoroutine(RunPoseLoop());
#else
        Debug.LogWarning("Camera2PoseLandmarkerBridge: runs only on Android device.");
#endif
    }

    private IEnumerator RunPoseLoop()
    {
        if (camera2Receiver == null)
        {
            camera2Receiver = FindFirstObjectByType<Camera2Receiver>();
        }
        if (bodyDriver == null)
        {
            bodyDriver = FindFirstObjectByType<MediaPipeBodyDriver>();
        }
        if (camera2Receiver == null || bodyDriver == null)
        {
            Debug.LogError("Camera2PoseLandmarkerBridge: missing Camera2Receiver or MediaPipeBodyDriver.");
            yield break;
        }

        // Wait until Camera2 has a valid texture
        Texture2D camTex = null;
        while (camTex == null || camTex.width <= 16 || camTex.height <= 16)
        {
            camTex = camera2Receiver.GetCameraTexture();
            yield return null;
        }

        int w = camTex.width;
        int h = camTex.height;
        Debug.Log($"Camera2PoseLandmarkerBridge: camera texture {w}x{h}");

        _textureFramePool = new Mediapipe.Unity.Experimental.TextureFramePool(w, h, TextureFormat.RGBA32, 10);

        // Load model asset and create PoseLandmarker
        yield return AssetLoader.PrepareAssetAsync(poseConfig.ModelPath);

        // This bridge reads results synchronously; use VIDEO to get TryDetectForVideo output every frame.
        poseConfig.RunningMode = Mediapipe.Tasks.Vision.Core.RunningMode.VIDEO;

        var options = poseConfig.GetPoseLandmarkerOptions();
        // Use CPU delegate only; don't depend on GpuManager
        _poseLandmarker = PoseLandmarker.CreateFromOptions(options);
        var imageProcessingOptions = new Mediapipe.Tasks.Vision.Core.ImageProcessingOptions(rotationDegrees: 0);

        var waitForEndOfFrame = new WaitForEndOfFrame();
        var result = PoseLandmarkerResult.Alloc(options.numPoses, options.outputSegmentationMasks);

        _running = true;
        while (_running)
        {
            camTex = camera2Receiver.GetCameraTexture();
            if (camTex == null)
            {
                yield return null;
                continue;
            }

            if (!_textureFramePool.TryGetTextureFrame(out var textureFrame))
            {
                yield return null;
                continue;
            }

            // CPU path similar to PoseLandmarkerRunner
            yield return waitForEndOfFrame;
            textureFrame.ReadTextureOnCPU(camTex, flipHorizontally: false, flipVertically: false);
            Image image = textureFrame.BuildCPUImage();
            textureFrame.Release();

            bool ok = false;
            switch (_poseLandmarker.runningMode)
            {
                case Mediapipe.Tasks.Vision.Core.RunningMode.IMAGE:
                    ok = _poseLandmarker.TryDetect(image, imageProcessingOptions, ref result);
                    break;
                case Mediapipe.Tasks.Vision.Core.RunningMode.VIDEO:
                    ok = _poseLandmarker.TryDetectForVideo(image, GetCurrentTimestampMillisec(), imageProcessingOptions, ref result);
                    break;
                case Mediapipe.Tasks.Vision.Core.RunningMode.LIVE_STREAM:
                    _poseLandmarker.DetectAsync(image, GetCurrentTimestampMillisec(), imageProcessingOptions);
                    ok = false;
                    break;
            }

            image.Dispose();

            // Direct mapping using PoseLandmarkerResult / NormalizedLandmarks shape from the SDK.
            if (ok && result.poseLandmarks != null && result.poseLandmarks.Count > 0)
            {
                // Prefer normalized landmarks for screen-space mapping unless explicitly requested.
                Vector3[] worldLandmarks;

                if (useWorldLandmarks
                    && result.poseWorldLandmarks != null && result.poseWorldLandmarks.Count > 0
                    && result.poseWorldLandmarks[0].landmarks != null
                    && result.poseWorldLandmarks[0].landmarks.Count > 0)
                {
                    var world = result.poseWorldLandmarks[0];
                    worldLandmarks = new Vector3[world.landmarks.Count];
                    for (int i = 0; i < world.landmarks.Count; i++)
                    {
                        var lm = world.landmarks[i];
                        worldLandmarks[i] = new Vector3(lm.x, lm.y, lm.z);
                    }
                }
                else
                {
                    var first = result.poseLandmarks[0];
                    if (first.landmarks == null || first.landmarks.Count == 0)
                        yield break;

                    worldLandmarks = new Vector3[first.landmarks.Count];
                    for (int i = 0; i < first.landmarks.Count; i++)
                    {
                        var lm = first.landmarks[i];
                        worldLandmarks[i] = new Vector3(lm.x, lm.y, lm.z);
                    }
                }

                if (worldLandmarks.Length > 0)
                {
                    bodyDriver.ApplyPoseLandmarks(worldLandmarks);
                }
            }
        }

        // PoseLandmarkerResult.Alloc uses pooled buffers; no explicit Free API in this version.
    }

    private static long GetCurrentTimestampMillisec()
    {
        return (long)(Time.realtimeSinceStartup * 1000);
    }
}

