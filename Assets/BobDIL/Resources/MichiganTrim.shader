Shader "BobDIL/Michigan Trim"
{
 Properties {
  _Color("Plastic",Color)=(1,1,1,1)
  _Wear("Scuffs",2D)="gray"{}
  _Seating("Seat rows",Float)=0
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows
  #pragma target 3.0
  fixed4 _Color;
  sampler2D _Wear;
  float _Seating;
  struct Input {float2 uv_Wear; float3 worldPos;};
  void surf(Input IN,inout SurfaceOutputStandard o) {
   if(_Seating>.5) {
    // Each row spans 16.15 m. Fade out the narrow gaps below pixel scale.
    float seat=IN.worldPos.z*2;
    float size=max(.001,fwidth(seat));
    float gap=1-smoothstep(.038,.038+size,abs(frac(seat)-.5));
    float2 cell=floor(float2(seat+.5,IN.worldPos.y/.435));
    float sun=frac(52.982*frac(dot(cell,float2(.06711,.00584))));
    float value=lerp((.70+.29*sun)*(1-.50*gap),.76,smoothstep(.18,.94,size));
    o.Albedo=_Color.rgb*value;
    o.Smoothness=.23;
   } else {
    float3 p=IN.worldPos;
    float2 uv=float2(p.x+.73*p.z,p.y*2+.29*p.z);
    float grit=tex2D(_Wear,uv).g;
    float scrape=1-smoothstep(.066,.16,grit);
    float base=smoothstep(.015,.135,p.y);
    float dirt=(.58+.42*base)*(.87+.51*grit);
    o.Albedo=lerp(_Color.rgb,float3(.055,.038,.03),.72*scrape)*dirt;
    o.Smoothness=.23+.18*base-.13*scrape;
    o.Emission=o.Albedo*.085;
   }
   o.Occlusion=1;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
