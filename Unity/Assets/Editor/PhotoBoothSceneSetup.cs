using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 一键创建 PhotoBooth 场景。
/// 菜单: Tools > PhotoBooth > Setup Scene
/// </summary>
public static class PhotoBoothSceneSetup
{
    [MenuItem("Tools/PhotoBooth/Setup Scene")]
    public static void SetupScene()
    {
        // Create new scene
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Main Camera
        GameObject cameraGo = new("Main Camera");
        Camera cam = cameraGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.tag = "MainCamera";

        // Directional Light
        GameObject lightGo = new("Directional Light");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1f;

        // Save scene
        string scenePath = "Assets/Scenes/Main.unity";
        EditorSceneManager.SaveScene(scene, scenePath);

        Debug.Log("[PhotoBooth] Scene created at " + scenePath);
        Debug.Log("[PhotoBooth] Press Play to start. The PhotoBoothApp auto-creates Canvas + UI.");
    }
}
