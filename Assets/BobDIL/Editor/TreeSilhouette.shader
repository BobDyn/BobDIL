Shader "Hidden/BobDIL/Tree Silhouette"
{
 Properties {_AlphaTex("Silhouette",2D)="white"{} _Cutoff("Cutoff",Float)=.14}
 SubShader {
  Tags {"RenderType"="Opaque"}
  Cull Off
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   sampler2D _AlphaTex;float _Cutoff;
   struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
   v2f vert(appdata_base v){v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;return o;}
   fixed4 frag(v2f i):SV_Target {clip(tex2D(_AlphaTex,i.uv).r-_Cutoff);return 1;}
   ENDCG
  }
 }
}
