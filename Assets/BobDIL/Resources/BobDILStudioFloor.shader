Shader "BobDIL/Studio Floor"
{
    Properties
    {
        _Color ("Pool",Color)=(.13,.15,.18,1)
        _EdgeColor ("Backdrop",Color)=(.075,.085,.10,1)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Pass
        {
            Tags {"LightMode"="ForwardBase"}
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            fixed4 _Color,_EdgeColor;
            float4 _Contacts[4];
            struct v2f {float4 pos:SV_POSITION;float3 worldPos:TEXCOORD0;SHADOW_COORDS(1)};
            v2f vert(appdata_base v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex);
                o.worldPos=mul(unity_ObjectToWorld,v.vertex).xyz;
                TRANSFER_SHADOW(o);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                UNITY_LIGHT_ATTENUATION(shadow,i,i.worldPos);
                float pool=exp(-dot(i.worldPos.xz,i.worldPos.xz)*.075);
                float contact=1;
                for(int j=0;j<4;j++)
                {
                    float2 delta=(i.worldPos.xz-_Contacts[j].xy)/max(.04,_Contacts[j].zw);
                    contact*=1-.45*exp(-dot(delta,delta)*2);
                }
                return float4(lerp(_EdgeColor.rgb,_Color.rgb,pool)*lerp(.50,1,shadow)*contact,1);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
