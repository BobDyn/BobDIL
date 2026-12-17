Shader "BobDIL/Distant Woodland"
{
 Properties {_MainTex("Baked tree",2D)="white"{} _Color("Tint",Color)=(.9,1,.87,1)}
 SubShader {
  Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
  Cull Off
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile_fog
   #include "UnityCG.cginc"
   sampler2D _MainTex;float4 _Color;
   struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
   v2f vert(appdata v){UNITY_SETUP_INSTANCE_ID(v);v2f o;float3 center=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
    float3 view=normalize(_WorldSpaceCameraPos-center),right=normalize(cross(float3(0,1,0),view));
    float sx=length(float3(unity_ObjectToWorld._m00,unity_ObjectToWorld._m10,unity_ObjectToWorld._m20));
    float sy=length(float3(unity_ObjectToWorld._m01,unity_ObjectToWorld._m11,unity_ObjectToWorld._m21));
    float3 world=center+right*v.vertex.x*sx+float3(0,v.vertex.y*sy,0);o.pos=mul(UNITY_MATRIX_VP,float4(world,1));o.uv=v.uv;UNITY_TRANSFER_FOG(o,o.pos);return o;}
   fixed4 frag(v2f i):SV_Target {fixed4 c=tex2D(_MainTex,i.uv);clip(c.a-.2);c.rgb*=_Color.rgb;UNITY_APPLY_FOG(i.fogCoord,c);return c;}
   ENDCG
  }
 }
}
