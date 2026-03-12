using System;
using System.Runtime.InteropServices;
using UnityEngine;

#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

/// <summary>
/// Receives camera frames from Android Camera2 plugin (ImageReader path).
/// Copy the AndroidCamera2 AAR or source into Assets/Plugins/Android.
/// Set Unity Player Settings: Android min API 24+, set package name.
/// </summary>
public class Camera2Receiver : MonoBehaviour
{
    [Header("Resolution")]
    public int width = 1280;
    public int height = 720;
    public bool useFrontCamera = true;

    [Header("Orientation (for kiosk)")]
    [Tooltip("Rotate the quad around Z (screen normal), in degrees.")]
    [SerializeField] private float rotationZDegrees = -90f;
    [Tooltip("Flip the image horizontally (mirror).")]
    [SerializeField] private bool flipX = true;
    [Tooltip("Flip the image vertically (up/down).")]
    [SerializeField] private bool flipY = true;

    [Header("Video framing")]
    [Tooltip("Video zoom (>1 means bigger person, crop edges).")]
    [SerializeField] private float videoZoom = 1.28f;
    [Tooltip("Move video up/down in view (positive moves up).")]
    [SerializeField] private float videoOffsetY = 0.16f;
    [Tooltip("Move video left/right in view (positive moves right).")]
    [SerializeField] private float videoOffsetX = 0f;

    [Header("Optional: assign a Renderer to show camera on material.mainTexture")]
    public Renderer targetRenderer;

    private Texture2D _cameraTexture;
    private bool _running;
    private int _unityWidth, _unityHeight;
#if UNITY_ANDROID && !UNITY_EDITOR
    private bool _loggedFirstFrame;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
    private AndroidJavaObject _bridge;
#endif

    private void EnsureDefaultDisplay()
    {
        if (targetRenderer != null) return;

        // Avoid GameObject.CreatePrimitive: it tries to add Collider components (e.g. MeshCollider),
        // which may be stripped out in some Unity player builds.
        var quad = new GameObject("Camera2Display");
        var meshFilter = quad.AddComponent<MeshFilter>();
        var meshRenderer = quad.AddComponent<MeshRenderer>();

        var mesh = new Mesh();
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
        };
        // Build UVs based on flipX/flipY so we can tune per device.
        Vector2 uv00 = new Vector2(flipX ? 1f : 0f, flipY ? 1f : 0f);
        Vector2 uv10 = new Vector2(flipX ? 0f : 1f, flipY ? 1f : 0f);
        Vector2 uv01 = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
        Vector2 uv11 = new Vector2(flipX ? 0f : 1f, flipY ? 0f : 1f);
        mesh.uv = new[]
        {
            uv00,
            uv10,
            uv01,
            uv11,
        };
        mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        meshFilter.sharedMesh = mesh;

        var cam = Camera.main;
        const float quadDistance = 50f; // keep camera feed far behind 3D content
        if (cam != null)
        {
            quad.transform.SetParent(cam.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, quadDistance);
        }
        else
        {
            quad.transform.position = new Vector3(0f, 0f, quadDistance);
        }

        // Rotate around Z and size to camera frustum so feed behaves like a far background.
        quad.transform.localRotation = Quaternion.Euler(0f, 0f, rotationZDegrees);
        float textureAspect = (height > 0) ? ((float)width / height) : (16f / 9f);
        if (cam != null)
        {
            float frustumHeight = 2f * quadDistance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float frustumWidth = frustumHeight * cam.aspect;
            float meshAspect = textureAspect > 0f ? textureAspect : 1f;
            // Mesh is 1x1 centered quad; preserve video aspect while filling view as much as possible.
            float scaleY = frustumHeight;
            float scaleX = scaleY * meshAspect;
            if (scaleX < frustumWidth)
            {
                scaleX = frustumWidth;
                scaleY = scaleX / meshAspect;
            }
            scaleX *= videoZoom;
            scaleY *= videoZoom;
            quad.transform.localScale = new Vector3(scaleX, scaleY, 1f);
            quad.transform.localPosition = new Vector3(
                videoOffsetX * frustumWidth * 0.5f,
                videoOffsetY * frustumHeight * 0.5f,
                quadDistance
            );
        }
        else
        {
            quad.transform.localScale = new Vector3(textureAspect * 20f * videoZoom, 20f * videoZoom, 1f);
        }

        targetRenderer = meshRenderer;
        if (meshRenderer != null)
        {
            Shader shader = Shader.Find("Unlit/Texture");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Hidden/InternalErrorShader");
            meshRenderer.material = new Material(shader);
        }
    }

    private void Start()
    {
        EnsureDefaultDisplay();
#if UNITY_ANDROID && !UNITY_EDITOR
        Debug.Log($"Camera2Receiver: Start (w={width}, h={height}, front={useFrontCamera})");
        if (!Permission.HasUserAuthorizedPermission(Permission.Camera))
        {
            Permission.RequestUserPermission(Permission.Camera);
            return;
        }
        StartCameraInternal();
#else
        Debug.LogWarning("Camera2Receiver: Only runs on Android. Use WebCamTexture in Editor.");
        WebCamTexture w = new WebCamTexture(width, height);
        w.Play();
        _cameraTexture = new Texture2D(w.width, w.height, TextureFormat.RGB24, false);
        if (targetRenderer != null && targetRenderer.material != null)
            targetRenderer.material.mainTexture = w;
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private void StartCameraInternal()
    {
        if (_bridge == null)
            _bridge = new AndroidJavaObject("com.arclothes.camera2.Camera2ImageReaderBridge");
        if (_bridge == null)
        {
            Debug.LogError("Camera2Receiver: Failed to create Camera2ImageReaderBridge (Android plugin missing?).");
            return;
        }
        AndroidJavaObject activity = new AndroidJavaClass("com.unity3d.player.UnityPlayer")
            .GetStatic<AndroidJavaObject>("currentActivity");
        if (activity != null)
            _bridge.CallStatic("setActivity", activity);
        _cameraTexture = new Texture2D(width, height, TextureFormat.RGB24, false);
        _unityWidth = width;
        _unityHeight = height;
        _bridge.CallStatic("startCamera", width, height, useFrontCamera);
        _running = true;
    }
#endif

    private void Update()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!_running && Permission.HasUserAuthorizedPermission(Permission.Camera))
            StartCameraInternal();
#endif
        UpdateCameraTexture();
    }

    private void OnDestroy()
    {
        _running = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (_bridge != null)
            _bridge.CallStatic("stopCamera");
#endif
        if (_cameraTexture != null)
            Destroy(_cameraTexture);
    }

    private void UpdateCameraTexture()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!_running || _bridge == null || _cameraTexture == null) return;

        int w = _bridge.CallStatic<int>("getBufferWidth");
        int h = _bridge.CallStatic<int>("getBufferHeight");
        if (w <= 0 || h <= 0) return;

        AndroidJavaObject bufferObj = _bridge.CallStatic<AndroidJavaObject>("getFrameBuffer");
        if (bufferObj == null) return;

        int size = w * h * 3;
        if (_unityWidth != w || _unityHeight != h)
        {
            _unityWidth = w;
            _unityHeight = h;
            _cameraTexture.Reinitialize(w, h);
        }

        unsafe
        {
            IntPtr ptr = (IntPtr)AndroidJNI.GetDirectBufferAddress(bufferObj.GetRawObject());
            if (ptr != IntPtr.Zero)
            {
                _cameraTexture.LoadRawTextureData(ptr, size);
                if (!_loggedFirstFrame)
                {
                    _loggedFirstFrame = true;
                    Debug.Log($"Camera2Receiver: Got first frame (w={w}, h={h}, bytes={size}).");
                }
            }
        }
        _cameraTexture.Apply();

        if (targetRenderer != null && targetRenderer.material != null)
            targetRenderer.material.mainTexture = _cameraTexture;
#endif
    }

    /// <summary> Current camera texture (RGB). Use for MediaPipe or display. </summary>
    public Texture2D GetCameraTexture()
    {
        return _cameraTexture;
    }
}
