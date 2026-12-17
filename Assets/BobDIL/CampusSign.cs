using UnityEngine;
namespace BobDIL
{
    [ExecuteAlways]
    public sealed class CampusSign : MonoBehaviour
    {
        Font font;Material material;
        public void Build(TextMesh text)
        {
            font=text.font;material=new Material(Resources.Load<Shader>("BobDILCampusLettering")){hideFlags=HideFlags.HideAndDontSave};
            material.color=text.color;GetComponent<MeshRenderer>().sharedMaterial=material;Font.textureRebuilt+=Atlas;Atlas(font);
        }
        void Atlas(Font changed){if(font==changed&&material!=null)material.mainTexture=font.material.mainTexture;}
        void OnDestroy(){Font.textureRebuilt-=Atlas;if(material!=null){if(Application.isPlaying)Destroy(material);else DestroyImmediate(material);}}
    }
}
