Shader "BobDIL/Michigan Paving"
{
 Properties {
  _Color("Tint",Color)=(1,1,1,1)
  _Diffuse("Aggregate",2D)="white"{}
  _Normal("Normal",2D)="bump"{}
  _Roughness("Roughness",2D)="white"{}
  _Patch("Fine asphalt",2D)="white"{}
  _PatchNormal("Fine normal",2D)="bump"{}
  _PatchRoughness("Fine roughness",2D)="white"{}
 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows
  #pragma target 3.0
  sampler2D _Diffuse,_Normal,_Roughness,_Patch,_PatchNormal,_PatchRoughness;
  struct Input {float3 worldPos;};
  float hash(float2 p) {
   float3 h=frac(p.xyx*float3(.1031,.1030,.0973));
   h+=dot(h,h.yzx+33.33);
   return frac((h.x+h.y)*h.z);
  }
  float noise(float2 p) {
   float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
   return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
  }
  void surf(Input IN,inout SurfaceOutputStandard o) {
   float2 p=IN.worldPos.xz;
   // Offset the old, cracked layer over several metres to break up repeated fissures.
   float wash=noise(.126*p),age=noise(.037*p);
   float2 uv=(p+.84*float2(wash,noise(.18*p.yx+19)))/3.0;
   float2 fine=p*.5+float2(.35,.1);
   float3 gravel=tex2D(_Diffuse,uv).rgb;
   float3 patch=tex2D(_Patch,fine).rgb;
   float grit=tex2D(_Roughness,uv).r;
   float dust=tex2D(_PatchRoughness,fine).r;
   float2 row=p+float2(.008*p.y,0)+.12*(noise(p*.46)-.5)+.035*(noise(p*4.4)-.5);
   // Transverse repairs end at individual paving passes.
   float strip=floor(row.x/5.85);
   row.y+=25*hash(float2(strip,12));
   float2 pitch=float2(5.85,33);
   float2 distanceToJoint=abs(frac(row/pitch+.5)-.5)*pitch;
   float2 aa=max(fwidth(p),.003);
   float2 joint=saturate((.016+.5*aa-distanceToJoint)/aa)-saturate((-.016+.5*aa-distanceToJoint)/aa);
   float seal=max(joint.x,joint.y)*(.60+.36*wash);
   float batch=hash(floor(row/pitch));
   float blend=.26+.70*smoothstep(.28,.79,.41*wash+.29*batch+.13*age+.17*noise(p*.98));
   float3 aggregate=lerp(gravel,patch*float3(.96,1.31,1.62),blend);
   float shade=(.64+.22*age+.17*batch+.10*wash)*(1-.66*seal);
   o.Albedo=aggregate*float3(.97,.99,1.02)*shade;
   float3 n=lerp(UnpackNormal(tex2D(_Normal,uv)),UnpackNormal(tex2D(_PatchNormal,fine)),blend);
   o.Normal=normalize(lerp(float3(0,0,1),n,.76-.50*seal));
   o.Smoothness=clamp(1-lerp(grit,dust,blend)+.16*seal,.06,.43);
   o.Occlusion=1;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
