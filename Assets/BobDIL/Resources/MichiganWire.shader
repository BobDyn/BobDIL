Shader "BobDIL/Michigan Wire"
{
 Properties { _Color("Wire",Color)=(.25,.27,.28,1) }
 SubShader {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" }
  Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   struct V {float4 pos:SV_POSITION; float3 world:TEXCOORD0; UNITY_FOG_COORDS(1)};
   V vert(appdata_base v) {
    V o; o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
    UNITY_TRANSFER_FOG(o,o.pos);return o;
   }
   fixed4 _Color;
   half4 frag(V i):SV_Target {
    // Integrate the two wire families over the pixel footprint so that
    // diamonds fade to a stable open-area fraction at driving distance.
    float2 q=(i.world.x+i.world.z+float2(1,-1)*i.world.y)/.105;
    float2 w=max(fwidth(q),.0001);
    float2 d=abs(frac(q+.5)-.5);
    float2 coverage=saturate((.022+.5*w-d)/w)-saturate((-.022+.5*w-d)/w);
    coverage=lerp(coverage,.044,smoothstep(.32,.96,w));
    float alpha=1-(1-coverage.x)*(1-coverage.y);
    half4 c=half4(_Color.rgb,alpha);
    UNITY_APPLY_FOG(i.fogCoord,c);return c;
   }
   ENDCG
  }
 }
}
