Shader "BobDIL/Cannabis Foliage"
{
    Properties {
        _MainTex ("Cannabis fan leaf",2D)="white" {}
        _Color ("Tint",Color)=(1,1,1,1)
        _Cutoff ("Leaf silhouette",Range(0,1))=.4
    }
    SubShader
    {
        Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
        Cull Off
        AlphaToMask On
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow vertex:vert fullforwardshadows
        #pragma multi_compile_instancing
        #pragma target 3.0
        sampler2D _MainTex;fixed4 _Color;
        struct Input {float2 uv_MainTex;float4 color:COLOR;float facing:VFACE;};
        void vert(inout appdata_full v)
        {
            float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
            float wind=sin(_Time.y*1.25+world.x*.7+world.z*.45)*.018;
            v.vertex.x+=wind*saturate(v.vertex.y*.65);
            v.vertex.z+=sin(_Time.y*1.8+world.z)*.009*saturate(v.vertex.y*.6);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            fixed4 leaf=tex2D(_MainTex,IN.uv_MainTex);
            o.Albedo=leaf.rgb*IN.color.rgb*_Color.rgb;
            o.Alpha=leaf.a;
            o.Normal=float3(0,0,IN.facing>=0?1:-1);
            o.Smoothness=.17;o.Occlusion=.9;
            // A little transmitted daylight prevents black, opaque leaf backs.
            o.Emission=o.Albedo*.10;
        }
        ENDCG
    }
    FallBack "Transparent/Cutout/Diffuse"
}
