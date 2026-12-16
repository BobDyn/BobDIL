Shader "BobDIL/Tire Rubber"
{
    Properties { _Color ("Rubber",Color)=(.035,.037,.039,1) _Glossiness ("Smoothness",Range(0,1))=.19 _Metallic ("Metallic",Range(0,1))=0 }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        struct Input {float3 localPos;};
        fixed4 _Color;half _Glossiness;
        void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.localPos=v.vertex.xyz;}
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float grain=frac(sin(dot(floor(IN.localPos*2200),float3(12.9898,78.233,37.719)))*43758.5453);
            float pixel=length(fwidth(IN.localPos));grain=lerp(grain,.5,saturate(pixel*1300));
            o.Albedo=_Color.rgb*(.9+.2*grain);o.Smoothness=_Glossiness*(.8+.4*grain);o.Occlusion=.94;o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
