Shader "BobDIL/Michigan Contact"
{
 Properties { _Color("Tint",Color)=(0,0,0,1) }
 SubShader {
  Tags { "Queue"="Transparent-5" "RenderType"="Transparent" }
  Blend Zero OneMinusSrcAlpha
  ZWrite Off Offset -1,-1
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half alpha:COLOR;};
   V vert(appdata_full v) {
    V o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy*2-1;o.alpha=v.color.a;return o;
   }
   half4 frag(V i):SV_Target {
    float2 q=i.uv*i.uv;
    return half4(0,0,0,i.alpha*(1-smoothstep(.01,1,dot(q,q))));
   }
   ENDCG
  }
 }
}
