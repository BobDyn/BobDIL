using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public sealed class DrivingMenuCatalogBuilder : AssetPostprocessor, IPreprocessBuildWithReport
    {
        const string Path="Assets/BobDIL/Resources/DrivingMenuCatalog.asset";
        static bool queued;
        static DrivingMenuCatalogBuilder() { Queue(); }
        static void Queue()
        {
            if(queued) return; queued=true;
            EditorApplication.delayCall+=()=> { queued=false; if(!EditorApplication.isPlayingOrWillChangePlaymode) Refresh(); };
        }
        static void OnPostprocessAllAssets(string[] imported,string[] deleted,string[] moved,string[] oldPaths)
        {
            if(imported.Concat(deleted).Concat(moved).Concat(oldPaths).Any(p=>p.StartsWith("Assets/BobDIL/Config/"))) Queue();
        }
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) { Refresh(); }
        public static void Refresh()
        {
            var catalog=AssetDatabase.LoadAssetAtPath<DrivingMenuCatalog>(Path);
            if(catalog==null)
            {
                Directory.CreateDirectory("Assets/BobDIL/Resources");
                catalog=ScriptableObject.CreateInstance<DrivingMenuCatalog>(); AssetDatabase.CreateAsset(catalog,Path);
            }
            var models=AssetDatabase.FindAssets("t:DrivingModelProvider")
                .Select(g=>AssetDatabase.LoadAssetAtPath<DrivingModelProvider>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(m=>m!=null).OrderBy(m=>m.DisplayName).ToArray();
            var courses=AssetDatabase.FindAssets("t:TextAsset",new[] {"Assets/BobDIL/Config/Tracks"})
                .Select(AssetDatabase.GUIDToAssetPath).Where(p=>p.EndsWith(".json"))
                .Select(p=>AssetDatabase.LoadAssetAtPath<TextAsset>(p)).Where(ValidCourse)
                .OrderByDescending(m=>AssetDatabase.GetAssetPath(m)==TrackEditor.DefaultMap)
                .ThenBy(m=>m.name).ToArray();
            if(catalog.models.SequenceEqual(models) && catalog.courses.SequenceEqual(courses)) return;
            catalog.models=models; catalog.courses=courses; EditorUtility.SetDirty(catalog); AssetDatabase.SaveAssets();
        }
        static bool ValidCourse(TextAsset asset)
        {
            try { TrackConfig.Read(asset.text); return true; }
            catch { return false; }
        }
    }
}
