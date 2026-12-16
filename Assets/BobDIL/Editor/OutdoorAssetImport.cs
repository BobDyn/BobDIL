using UnityEditor;
namespace BobDIL.Editor
{
    public sealed class OutdoorAssetImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if(!assetPath.StartsWith("Assets/BobDIL/Resources/Environment/"))return;
            var importer=(TextureImporter)assetImporter;importer.maxTextureSize=1024;importer.mipmapEnabled=true;importer.anisoLevel=8;
            if(assetPath.EndsWith("Cannabis/fan_leaf.png") || assetPath.EndsWith("Woodland/distant_tree.png"))
            {
                importer.alphaSource=TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency=true;importer.mipMapsPreserveCoverage=true;
                importer.alphaTestReferenceValue=.4f;importer.sRGBTexture=true;
                importer.textureCompression=TextureImporterCompression.CompressedHQ;
                importer.wrapMode=UnityEngine.TextureWrapMode.Clamp;
                return;
            }
            if(assetPath.EndsWith("daylight.hdr"))
            {importer.maxTextureSize=2048;importer.sRGBTexture=false;importer.isReadable=true;importer.textureCompression=TextureImporterCompression.Uncompressed;}
            else if(assetPath.Contains("nor_gl")){importer.textureType=TextureImporterType.NormalMap;importer.sRGBTexture=false;}
            else importer.sRGBTexture=!assetPath.Contains("rough")&&!assetPath.Contains("alpha");
        }
    }
}
