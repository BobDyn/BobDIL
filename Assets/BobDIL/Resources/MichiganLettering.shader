Shader "BobDIL/Michigan Lettering"
{
 Properties { _Color("Ink",Color)=(1,1,1,1) _MainTex("Atlas",2D)="white"{} }
 SubShader {
  Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
  Cull Off Offset -1,-1
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   sampler2D _MainTex;
   fixed4 _Color;
   struct V {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
   V vert(appdata_base v) {
    V o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy;
    UNITY_TRANSFER_FOG(o,o.pos);return o;
   }
   half4 frag(V i):SV_Target {
    clip(tex2D(_MainTex,i.uv).a-.43);
    half4 ink=half4(_Color.rgb*.7,1);
    UNITY_APPLY_FOG(i.fogCoord,ink);return ink;
   }
   ENDCG
  }
 }
}
