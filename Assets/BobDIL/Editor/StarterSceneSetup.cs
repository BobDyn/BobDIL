using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class StarterSceneSetup
    {
        const string ScenePath = "Assets/BobDIL/Starter.unity";
        static StarterSceneSetup()
        {
            // One-time migration of the original empty scaffold only.
            EditorApplication.delayCall += MigrateEmptyScene;
        }

        static void MigrateEmptyScene()
        {
            if (!File.Exists(ScenePath) || !File.ReadAllText(ScenePath).Contains("m_Roots: []")) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorApplication.playModeStateChanged -= AfterStop;
                EditorApplication.playModeStateChanged += AfterStop;
                EditorApplication.isPlaying = false;
                return;
            }
            BuildScene();
        }

        static void AfterStop(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= AfterStop;
            EditorApplication.delayCall += MigrateEmptyScene;
        }

        [MenuItem("BobDIL/Open Starter Scene")]
        public static void OpenScene()
        {
            if (EditorApplication.isPlaying) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath);
            FrameVehicle();
        }

        static Material MakeMaterial(string name, Color color)
        {
            string path = "Assets/BobDIL/Materials/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Standard"));
            material.color = color;
            material.SetFloat("_Glossiness", 0.15f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static GameObject Shape(string name, PrimitiveType type, Transform parent,
            Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().sharedMaterial = material;
            return obj;
        }

        static void BuildScene()
        {
            // Keep any currently open work intact; construct the starter additively.
            var previous = SceneManager.GetActiveScene();
            // Unity cannot add a scene while an untitled scene is open.
            if (string.IsNullOrEmpty(previous.path))
            {
                string backup = AssetDatabase.GenerateUniqueAssetPath("Assets/BobDIL/PreviousScene.unity");
                if (!EditorSceneManager.SaveScene(previous, backup))
                    throw new IOException("Could not preserve the untitled scene before creating Starter.");
            }
            var scene = previous.path == ScenePath && previous.rootCount == 0
                ? previous
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            Directory.CreateDirectory("Assets/BobDIL/Materials");
            AssetDatabase.Refresh();
            var orange = MakeMaterial("VehicleOrange", new Color(0.95f, 0.28f, 0.035f));
            var rubber = MakeMaterial("Rubber", new Color(0.035f, 0.04f, 0.05f));
            var glass = MakeMaterial("Cockpit", new Color(0.08f, 0.19f, 0.25f));
            var asphalt = MakeMaterial("Ground", new Color(0.19f, 0.23f, 0.25f));
            var stripe = MakeMaterial("Markings", new Color(0.72f, 0.77f, 0.78f));
            var vehicle = new GameObject("Vehicle — FMU pose").transform;
            vehicle.position = new Vector3(0, 0.3f, 0);
            Shape("Chassis", PrimitiveType.Cube, vehicle, Vector3.zero, new Vector3(1.3f, 0.35f, 2.5f), orange);
            Shape("Cockpit", PrimitiveType.Cube, vehicle, new Vector3(0, 0.32f, -0.15f), new Vector3(0.85f, 0.35f, 0.95f), glass);
            Shape("Nose", PrimitiveType.Cube, vehicle, new Vector3(0, 0.16f, 0.95f), new Vector3(0.55f, 0.12f, 0.6f), orange);
            for (int side = -1; side <= 1; side += 2)
                for (int axle = -1; axle <= 1; axle += 2)
                {
                    var wheel = Shape("Wheel " + side + " " + axle, PrimitiveType.Cylinder, vehicle,
                        new Vector3(side * 0.78f, 0, axle * 0.85f), new Vector3(0.6f, 0.14f, 0.6f), rubber);
                    wheel.transform.localRotation = Quaternion.Euler(0, 0, 90);
                }
            var ground = new GameObject("Ground and distance markings").transform;
            Shape("Ground", PrimitiveType.Plane, ground, Vector3.zero, new Vector3(20, 1, 20), asphalt);
            for (int z = -20; z <= 60; z += 5)
                Shape("5 m marking", PrimitiveType.Cube, ground, new Vector3(0, 0.005f, z), new Vector3(16, 0.01f, 0.04f), stripe);
            for (int side = -1; side <= 1; side += 2)
                Shape("Lane edge", PrimitiveType.Cube, ground, new Vector3(side * 4, 0.01f, 20), new Vector3(0.08f, 0.01f, 80), stripe);
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.5f);
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.15f, 0.21f);
            camera.fieldOfView = 50;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300;
            camera.transform.position = vehicle.position + new Vector3(4, 3, -5);
            camera.transform.LookAt(vehicle.position + Vector3.up * 0.2f);
            var demo = new GameObject("BobDIL controls").AddComponent<BobDilDemo>();
            demo.vehicle = vehicle;
            demo.view = camera;
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            // Close only the untouched empty scaffold/default scene; keep modified user scenes.
            if (previous.IsValid() && previous != scene && !previous.isDirty)
                EditorSceneManager.CloseScene(previous, true);
            FrameVehicle();
            Debug.Log("BobDIL: saved visible Starter scene with vehicle, wheels, ground, camera, and controls.");
        }

        static void FrameVehicle()
        {
            var demo = Object.FindAnyObjectByType<BobDilDemo>();
            if (demo == null || demo.vehicle == null) return;
            Selection.activeGameObject = demo.vehicle.gameObject;
            var sceneView = EditorWindow.GetWindow<SceneView>();
            sceneView.LookAt(demo.vehicle.position, Quaternion.Euler(25, -35, 0), 6);
            sceneView.Repaint();
        }
    }
}
