using UnityEngine;

/// <summary>
/// Minimal bootstrap so the project runs without hand-editing the scene.
/// - Ensures a body root exists
/// - Ensures ARClothesController + MediaPipeBodyDriver are wired
/// - Optionally instantiates a clothes prefab for quick testing
/// </summary>
public class ARClothesSceneBootstrap : MonoBehaviour
{
    [Header("Optional: assign a clothes prefab (from Assets/)")]
    public Transform clothesPrefab;

    [Header("Auto-create names")]
    public string bodyRootName = "BodyRoot";
    public string clothesRootName = "ClothesRoot";

    [Header("Follow tuning")]
    [Range(0f, 1f)]
    public float followSmooth = 0.35f;
    public bool scaleClothesWithBody = false;

    [Header("Initial pose (until MediaPipe is connected)")]
    public Vector3 initialBodyPosition = new Vector3(0f, 0.9f, 1f);
    public Vector3 initialBodyEuler = Vector3.zero;
    public float initialBodyScale = 1f;

    private void Awake()
    {
        // Kiosk device can auto-sleep or background activities aggressively.
        Application.runInBackground = true;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;

        var cam = Camera.main;
        if (cam == null)
        {
            Debug.LogWarning("ARClothesSceneBootstrap: No Camera.main found.");
            return;
        }

        var camera2 = cam.GetComponent<Camera2Receiver>();
        if (camera2 == null)
            camera2 = cam.gameObject.AddComponent<Camera2Receiver>();

        Transform bodyRoot = GameObject.Find(bodyRootName)?.transform;
        if (bodyRoot == null)
        {
            var go = new GameObject(bodyRootName);
            bodyRoot = go.transform;
            bodyRoot.SetPositionAndRotation(initialBodyPosition, Quaternion.Euler(initialBodyEuler));
            bodyRoot.localScale = Vector3.one * initialBodyScale;
        }

        Transform clothesRoot = GameObject.Find(clothesRootName)?.transform;
        if (clothesRoot == null)
        {
            var go = new GameObject(clothesRootName);
            clothesRoot = go.transform;
        }

        if (clothesRoot.childCount == 0)
        {
            Transform instance = null;
            if (clothesPrefab != null)
            {
                instance = Instantiate(clothesPrefab, clothesRoot);
                instance.name = clothesPrefab.name;
            }
            else
            {
                // Fallback: create a bright, obvious placeholder in front of camera.
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "ClothPlaceholder";
                instance = go.transform;
                instance.SetParent(clothesRoot, false);
                var renderer = go.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.material.color = Color.magenta;
                }
            }

            instance.SetPositionAndRotation(bodyRoot.position, bodyRoot.rotation);
            instance.localScale = bodyRoot.localScale * 1.5f;
        }

        var controller = FindFirstObjectByType<ARClothesController>();
        if (controller == null)
        {
            var go = new GameObject("ARClothesController");
            controller = go.AddComponent<ARClothesController>();
        }

        controller.camera2Receiver = camera2;
        controller.characterRoot = bodyRoot;
        controller.bodyRoot = bodyRoot;
        controller.followSmooth = followSmooth;
        controller.scaleClothesWithBody = scaleClothesWithBody;

        if (controller.clothes == null || controller.clothes.Length == 0)
        {
            var renderers = clothesRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                var roots = new Transform[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                    roots[i] = renderers[i].transform;
                controller.clothes = roots;
            }
        }

        var driver = FindFirstObjectByType<MediaPipeBodyDriver>();
        if (driver == null)
        {
            var go = new GameObject("MediaPipeBodyDriver");
            driver = go.AddComponent<MediaPipeBodyDriver>();
        }
        driver.arClothes = controller;
    }
}

