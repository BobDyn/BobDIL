Shader "Hidden/BobDIL/Finish"
{
    Properties { _MainTex ("Source",2D)="white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 frag(v2f_img i):SV_Target
            {
                float3 c=tex2D(_MainTex,i.uv).rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                c=GammaToLinearSpace(c);
                #endif
                c*=1.12;
                c=saturate((c*(2.51*c+.03))/(c*(2.43*c+.59)+.14));
                float2 p=i.uv*2-1;
                c*=1-.11*dot(p,p);
                #ifdef UNITY_COLORSPACE_GAMMA
                c=LinearToGammaSpace(c);
                #endif
                return float4(c,1);
            }
            ENDCG
        }
    }
}
