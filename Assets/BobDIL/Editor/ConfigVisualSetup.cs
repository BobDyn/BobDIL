using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class ConfigVisualSetup
    {
        static ConfigVisualSetup()
        {
            EditorApplication.delayCall += UpgradePlaceholder;
            EditorApplication.playModeStateChanged += state => {
                if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += UpgradePlaceholder;
            };
        }
        static void UpgradePlaceholder()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;
            var demo = Object.FindAnyObjectByType<BobDilDemo>();
            if (demo == null || demo.vehicle == null || demo.gameObject.scene.path != "Assets/BobDIL/Starter.unity") return;
            if (demo.vehicle.GetComponent<VehicleVisuals>() != null || demo.vehicle.Find("Chassis") == null) return;
            Apply();
        }
        [MenuItem("BobDIL/Apply Config Visuals to Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;
            var demo = Object.FindAnyObjectByType<BobDilDemo>();
            var vehicle = AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/vehicle.json");
            var frame = AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/frame.json");
            if (demo == null || demo.vehicle == null || vehicle == null || frame == null) return;
            // Validate before replacing the known scaffold geometry.
            var config = JsonUtility.FromJson<VehicleVisualConfig>(vehicle.text);
            JsonUtility.FromJson<FrameConfig>(frame.text).Validate(config);
            bool wasClean = !demo.gameObject.scene.isDirty;
            Undo.RegisterFullObjectHierarchyUndo(demo.vehicle.gameObject,"Apply config visuals");
            for (int i=demo.vehicle.childCount-1;i>=0;i--)
            {
                var child = demo.vehicle.GetChild(i);
                if (child.name == "Chassis" || child.name == "Cockpit" || child.name == "Nose" || child.name.StartsWith("Wheel "))
                    Undo.DestroyObjectImmediate(child.gameObject);
            }
            var visual = demo.vehicle.GetComponent<VehicleVisuals>();
            if (visual == null) visual = Undo.AddComponent<VehicleVisuals>(demo.vehicle.gameObject);
            visual.vehicleConfig = vehicle; visual.frameConfig = frame; visual.surfaceShader = Shader.Find("Standard");
            visual.Rebuild();
            demo.vehicle.SetPositionAndRotation(visual.Origin,Quaternion.identity);
            if (demo.cameraRig == null) demo.cameraRig = demo.view.GetComponent<VehicleOrbitCamera>();
            if (demo.cameraRig == null) demo.cameraRig = Undo.AddComponent<VehicleOrbitCamera>(demo.view.gameObject);
            demo.cameraRig.target = demo.vehicle; demo.cameraRig.distance=3.4f; demo.cameraRig.Apply();
            EditorSceneManager.MarkSceneDirty(demo.gameObject.scene);
            if (wasClean) EditorSceneManager.SaveScene(demo.gameObject.scene);
            Selection.activeGameObject=demo.vehicle.gameObject;
            if (SceneView.lastActiveSceneView != null) SceneView.lastActiveSceneView.LookAt(demo.vehicle.position,Quaternion.Euler(25,-35,0),2.6f);
            Debug.Log("BobDIL: config visuals loaded from BobSim hardpoints. Use BobDIL → Frame Editor for chassis nodes, tubes and panels.");
        }
    }
    public sealed class VisualConfigRefresh : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (string path in imported)
                if (path == FrameEditor.ConfigDir+"/vehicle.json" || path == FrameEditor.ConfigDir+"/frame.json")
                {
                    EditorApplication.delayCall += () => {
                        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                        foreach (var visual in Object.FindObjectsByType<VehicleVisuals>(FindObjectsSortMode.None)) visual.Rebuild();
                    };
                    break;
                }
        }
    }
}
