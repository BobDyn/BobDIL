Shader "BobDIL/Michigan Wear"
{
 Properties { _Grain("Aggregate",2D)="gray"{}  _Color("Rubber",Color)=(.09,.08,.08,1) }
 SubShader {
  Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
  Blend SrcAlpha OneMinusSrcAlpha
  ZWrite Off Offset -1,-1
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   struct V {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float alpha:COLOR; float2 pavement:TEXCOORD1;};
   V vert(appdata_full v) {
    V o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord.xy;o.pavement=mul(unity_ObjectToWorld,v.vertex).xz/3;o.alpha=v.color.a;return o;
   }
   sampler2D _Grain;
   fixed4 _Color;
   half4 frag(V i):SV_Target {
    float x=i.uv.x;
    float band=1-smoothstep(.055,.5,abs(x-.5));
    float grain=tex2D(_Grain,i.pavement).g;
    float chalk=step(.4,_Color.r);
    float coverage=lerp(.91-.92*grain,.23+3.7*grain,chalk);
    float edge=lerp(band,1-smoothstep(.31,.5,abs(x-.5)),chalk);
    return half4(_Color.rgb,i.alpha*edge*saturate(coverage)*(.88+.12*cos(x*39)));
   }
   ENDCG
  }
 }
}
