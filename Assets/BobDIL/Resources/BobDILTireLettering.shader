Shader "BobDIL/Tire Lettering"
{
    Properties { _MainTex ("Letter atlas",2D)="white" {} _Cutoff ("Cutoff",Range(0,1))=.5 }
    SubShader
    {
        Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
        Cull Off Offset -1,-1
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        struct Input{float2 uv_MainTex;};
        void surf(Input IN,inout SurfaceOutputStandard o){o.Albedo=.72;o.Alpha=tex2D(_MainTex,IN.uv_MainTex).a;o.Smoothness=.08;}
        ENDCG
    }
    FallBack "Transparent/Cutout/Diffuse"
}
