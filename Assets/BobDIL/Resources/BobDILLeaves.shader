Shader "BobDIL/Leaves"
{
    Properties {
        _Color ("Leaf tint",Color)=(1,1,1,1)
        _MainTex ("Photographed foliage",2D)="white" {}
        _AlphaTex ("Leaf silhouette",2D)="white" {}
        _BumpMap ("Leaf normal",2D)="bump" {}
        _Cutoff ("Cutoff",Range(0,1))=.25
    }
    SubShader
    {
        Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow vertex:vert fullforwardshadows
        #pragma multi_compile_instancing
        #pragma target 3.0
        struct Input {float2 uv_MainTex;};
        sampler2D _MainTex,_AlphaTex,_BumpMap;fixed4 _Color;
        void vert(inout appdata_full v)
        {
            float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
            v.vertex.x+=sin(_Time.y*1.4+world.z*.7+world.x*.3)*.018*saturate(v.vertex.y*.2);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            o.Alpha=tex2D(_AlphaTex,IN.uv_MainTex).r;
            o.Albedo=tex2D(_MainTex,IN.uv_MainTex).rgb*_Color.rgb;
            o.Normal=UnpackNormal(tex2D(_BumpMap,IN.uv_MainTex));
            o.Emission=o.Albedo*.035;o.Smoothness=.16;o.Occlusion=.88;
        }
        ENDCG
    }
    FallBack "Transparent/Cutout/Diffuse"
}
