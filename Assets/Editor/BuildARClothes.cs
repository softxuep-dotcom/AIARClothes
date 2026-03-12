using UnityEngine;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
#if UNITY_ANDROID
using UnityEditor.Android;
#endif

public static class BuildARClothes
{
    private const string OutputDir = "Builds";
    private const string ApkName = "ARClothes.apk";

    public static void BuildAndroid()
    {
        string projectPath = System.IO.Path.GetDirectoryName(Application.dataPath);
        string[] scenes = GetOrCreateScenes(projectPath);

        if (scenes == null || scenes.Length == 0)
        {
            Debug.LogError("BuildARClothes: No scenes to build.");
            EditorApplication.Exit(1);
            return;
        }

        // Batchmode builds can fail prereq checks if Android isn't the active target.
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        }

#if UNITY_ANDROID
        // Unity 6+ requires at least one Android application entry selected.
        PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
#endif

        if (!System.IO.Directory.Exists(OutputDir))
            System.IO.Directory.CreateDirectory(OutputDir);

        string path = System.IO.Path.Combine(OutputDir, ApkName);
        BuildPlayerOptions opts = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = path,
            target = BuildTarget.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(opts);
        if (report.summary.result == BuildResult.Succeeded)
        {
            Debug.Log("BuildARClothes: Succeeded. " + path);
            EditorApplication.Exit(0);
        }
        else
        {
            Debug.LogError("BuildARClothes: Failed. " + report.summary.result);
            EditorApplication.Exit(1);
        }
    }

    private static string[] GetOrCreateScenes(string projectPath)
    {
        EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
        foreach (var s in existing)
        {
            if (s.enabled && !string.IsNullOrEmpty(s.path))
                return new[] { s.path };
        }

        string scenePath = "Assets/Scenes/Main.unity";
        string fullScenePath = System.IO.Path.Combine(projectPath, scenePath);
        string sceneDir = System.IO.Path.GetDirectoryName(fullScenePath);
        if (!System.IO.Directory.Exists(sceneDir))
            System.IO.Directory.CreateDirectory(sceneDir);

        var newScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        if (!EditorSceneManager.SaveScene(newScene, scenePath))
        {
            Debug.LogError("BuildARClothes: Could not save scene.");
            return null;
        }

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(scenePath, true) };
        return new[] { scenePath };
    }
}
