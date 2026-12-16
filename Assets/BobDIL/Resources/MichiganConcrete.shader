Shader "BobDIL/Michigan Concrete"
{
 Properties {
  _Color("Paint",Color)=(1,1,1,1)
  _Diffuse("Poured concrete",2D)="gray"{}
  _Normal("Normal",2D)="bump"{}
  _Roughness("Roughness",2D)="white"{}
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows vertex:vert
  #pragma target 3.0
  sampler2D _Diffuse,_Normal,_Roughness;
  fixed4 _Color;
  struct Input {float2 metres; float3 worldPos; float2 face;};
  void vert(inout appdata_full v,out Input o) {
   UNITY_INITIALIZE_OUTPUT(Input,o);
   // Project at a fixed scale along the two local axes of each batched face.
   float3 b=cross(v.normal,v.tangent.xyz)*v.tangent.w;
   o.metres=float2(dot(v.vertex.xyz,v.tangent.xyz),dot(v.vertex.xyz,b));
   o.face=v.texcoord.xy;
  }
  void surf(Input IN,inout SurfaceOutputStandard o) {
   float2 uv=IN.metres/2.15;
   float3 cast=tex2D(_Diffuse,uv).rgb;
   float grit=tex2D(_Roughness,uv).r;
   float stain=tex2D(_Diffuse,uv*float2(.53,.14)).g;
   float base=smoothstep(.11,.52,IN.worldPos.y+.32*(stain-.21));
   float edge=smoothstep(0,.009,min(IN.face.x,1-IN.face.x)+.4*fwidth(IN.face.x));
   float value=clamp(.42+1.76*cast.g+.85*stain,.54,1.25);
   o.Albedo=_Color.rgb*value*(.56+.44*base)*(.62+.38*edge);
   o.Normal=normalize(lerp(float3(0,0,1),UnpackNormal(tex2D(_Normal,uv)),.65));
   o.Smoothness=clamp(1-grit,.04,.38);o.Occlusion=1;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
