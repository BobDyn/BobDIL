Shader "BobDIL/Day Sky"
{
    Properties { _SkyTex ("Daylight panorama",2D)="white" {} _Photographic ("Use panorama",Float)=0 _Exposure ("Exposure",Float)=1 }
    SubShader
    {
        Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"}
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _SkyTex;float _Photographic,_Exposure;
            struct v2f {float4 pos:SV_POSITION;float3 direction:TEXCOORD0;};
            v2f vert(appdata_base v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.direction=v.vertex.xyz;return o;}
            float hash(float2 p) {return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise(float2 p) {float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
            float4 frag(v2f i):SV_Target
            {
                float3 d=normalize(i.direction);
                if(_Photographic>.5) {
                    float2 uv=float2(atan2(d.z,d.x)/(2*UNITY_PI)+.5,asin(clamp(d.y,-1,1))/UNITY_PI+.5);
                    return float4(tex2D(_SkyTex,uv).rgb*_Exposure,1);
                }
                float3 sky=lerp(float3(.66,.75,.81),float3(.16,.36,.62),pow(saturate(d.y),.48));
                float2 p=d.xz/max(.16,d.y+.16)*2.5;
                float clouds=noise(p)*.55+noise(p*2.1)*.3+noise(p*4.3)*.15;
                clouds=smoothstep(.53,.73,clouds)*smoothstep(.015,.15,d.y)*.7;
                sky=lerp(sky,float3(.91,.93,.94),clouds);
                float sun=pow(saturate(dot(d,normalize(float3(-.38,.72,.57)))),800);
                sky+=float3(1,.93,.80)*sun*2;
                #ifndef UNITY_COLORSPACE_GAMMA
                sky=GammaToLinearSpace(sky);
                #endif
                return float4(sky,1);
            }
            ENDCG
        }
    }
}
