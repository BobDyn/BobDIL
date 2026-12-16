using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class WoodlandImpostor
    {
        static WoodlandImpostor(){EditorApplication.update+=()=>{
            if(!File.Exists("build/woodland-bake.request")||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
            File.Delete("build/woodland-bake.request");Bake();
        };}
        [MenuItem("BobDIL/Rebuild Distant Woodland")]
        public static void Bake()
        {
            var tree=Object.Instantiate(Resources.Load<GameObject>("Environment/Woodland/TreeNear"));
            tree.hideFlags=HideFlags.HideAndDontSave;
            var mats=new System.Collections.Generic.List<Material>();var cameraObject=new GameObject("Tree bake camera");var lightObject=new GameObject("Tree bake sun");
            var oldMode=RenderSettings.ambientMode;var oldAmbient=RenderSettings.ambientLight;bool oldFog=RenderSettings.fog;
            var lights=Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude,FindObjectsSortMode.None);var masks=new int[lights.Length];
            RenderTexture rt=null;Texture2D image=null;
            try
            {
                for(int i=0;i<lights.Length;i++){masks[i]=lights[i].cullingMask;lights[i].cullingMask&=~(1<<28);}
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.45f,.49f,.53f);RenderSettings.fog=false;
                foreach(var t in tree.GetComponentsInChildren<Transform>())t.gameObject.layer=28;
                var bounds=new Bounds(Vector3.up*3,Vector3.zero);
                foreach(var renderer in tree.GetComponentsInChildren<MeshRenderer>())
                {
                    string type=renderer.name.Contains("Leaves")?"leaves":renderer.name.Contains("Trunk")?"trunk":"branch";
                    var mat=new Material(Shader.Find(type=="leaves"?"BobDIL/Leaves":"Standard"));mats.Add(mat);
                    mat.mainTexture=Resources.Load<Texture2D>("Environment/Woodland/"+type+"_diff");
                    mat.SetTexture("_BumpMap",Resources.Load<Texture2D>("Environment/Woodland/"+type+"_nor_gl"));mat.EnableKeyword("_NORMALMAP");
                    if(type=="leaves"){mat.SetTexture("_AlphaTex",Resources.Load<Texture2D>("Environment/Woodland/leaves_alpha"));mat.SetFloat("_Cutoff",.14f);}
                    renderer.sharedMaterial=mat;bounds.Encapsulate(renderer.bounds);
                }
                var sun=lightObject.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=1.2f;sun.cullingMask=1<<28;
                sun.transform.rotation=Quaternion.Euler(45,-35,0);
                var cam=cameraObject.AddComponent<Camera>();cam.enabled=false;cam.orthographic=true;cam.cullingMask=1<<28;
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.clear;cam.allowHDR=false;
                float extent=Mathf.Max(bounds.extents.y,bounds.extents.x,bounds.extents.z)*1.12f;
                cam.orthographicSize=extent;cam.transform.position=new Vector3(0,bounds.center.y,-30);cam.transform.rotation=Quaternion.identity;
                rt=new RenderTexture(1024,1024,24,RenderTextureFormat.ARGB32);rt.antiAliasing=4;rt.Create();cam.targetTexture=rt;cam.Render();
                var previous=RenderTexture.active;RenderTexture.active=rt;image=new Texture2D(1024,1024,TextureFormat.RGBA32,false);
                image.ReadPixels(new Rect(0,0,1024,1024),0,0);image.Apply();var colors=image.GetPixels32();
                // Surface-shader lighting passes do not preserve foliage coverage in
                // the framebuffer alpha. Render an explicit antialiased coverage pass.
                var silhouette=AssetDatabase.LoadAssetAtPath<Shader>("Assets/BobDIL/Editor/TreeSilhouette.shader");
                foreach(var renderer in tree.GetComponentsInChildren<MeshRenderer>())
                {
                    var coverage=new Material(silhouette);mats.Add(coverage);
                    coverage.SetTexture("_AlphaTex",renderer.name.Contains("Leaves")?Resources.Load<Texture2D>("Environment/Woodland/leaves_alpha"):Texture2D.whiteTexture);
                    coverage.SetFloat("_Cutoff",.14f);renderer.sharedMaterial=coverage;
                }
                cam.Render();
                RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1024,1024),0,0);image.Apply();var mask=image.GetPixels32();
                for(int i=0;i<colors.Length;i++)colors[i].a=mask[i].r;
                image.SetPixels32(colors);image.Apply();RenderTexture.active=previous;
                const string path="Assets/BobDIL/Resources/Environment/Woodland/";
                File.WriteAllBytes(path+"distant_tree.png",image.EncodeToPNG());
                File.WriteAllText(path+"distant_tree.json",JsonUtility.ToJson(new TreeImpostorDimensions{extent=extent,centerY=bounds.center.y}));
                Debug.Log("Baked woodland silhouette "+bounds);AssetDatabase.Refresh();
            }
            finally
            {
                for(int i=0;i<lights.Length;i++)if(lights[i]!=null)lights[i].cullingMask=masks[i];
                RenderSettings.ambientMode=oldMode;RenderSettings.ambientLight=oldAmbient;RenderSettings.fog=oldFog;
                Object.DestroyImmediate(tree);Object.DestroyImmediate(cameraObject);Object.DestroyImmediate(lightObject);foreach(var m in mats)Object.DestroyImmediate(m);
                if(rt!=null){rt.Release();Object.DestroyImmediate(rt);}if(image!=null)Object.DestroyImmediate(image);
            }
        }
    }
}
