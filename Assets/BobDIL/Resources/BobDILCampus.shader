Shader "BobDIL/Campus Surface"
{
 Properties { _Color("Color",Color)=(.65,.57,.43,1) _Mode("Stone / brick / paving / landscape / tile",Float)=0 }
 SubShader {
  Tags { "RenderType"="Opaque" }
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows
  #pragma target 3.0
  struct Input {float3 worldPos;float3 worldNormal;};
  fixed4 _Color;float _Mode;
  float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
  float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
  void surf(Input IN,inout SurfaceOutputStandard o) {
   float3 w=IN.worldPos,n=abs(IN.worldNormal);
   float2 p=n.y>.7?w.xz:n.x>.7?w.zy:w.xy;
   float pixel=max(length(ddx(p)),length(ddy(p)));
   float grain=lerp(noise(p*105),.5,saturate(pixel*75));
   float stain=noise(p*.21)*.1+noise(p*4)*.07;
   float joint=0,variation=1;
   if(_Mode>7.5) {
    float stripe=frac((n.z>n.x?w.z:w.x)/.95);
    float aisle=1-smoothstep(.02,.07,min(frac((n.z>n.x?w.x:w.z)/15),1-frac((n.z>n.x?w.x:w.z)/15)));
    o.Albedo=_Color.rgb*lerp(.5,1,smoothstep(.1,.4,stripe));
    o.Albedo=lerp(o.Albedo,GammaToLinearSpace(float3(.72,.70,.64)),aisle);
    o.Smoothness=.16;o.Occlusion=.8+.2*stripe;return;
   }
   if(_Mode>5.5) {
    float2 q=_Mode>6.5?float2(p.x/6,w.y/4.6):float2(p.x/3.1,w.y/3.4);float2 f=frac(q);
    float aa=max(pixel,.012);
    float window=step(.22,f.x)*step(f.x,.79)*step(.30,f.y)*step(f.y,.83)*(1-step(.7,n.y));
    float mullion=1-smoothstep(.015,.025+aa*.15,abs(f.x-.50));
    if(_Mode>6.5)window=step(.14,f.x)*step(f.x,.85)*step(.54,f.y)*step(f.y,.84)*(1-step(.7,n.y));
    float shade=.82+.16*hash(floor(q));
    float3 stone=_Color.rgb*(.9+noise(p*5)*.12);
    float3 glass=GammaToLinearSpace(_Mode>6.5?float3(.12,.14,.15):float3(.20,.29,.34))*shade;
    if(_Mode>6.5)glass=lerp(glass,stone*.85,smoothstep(.58,.54,f.y));
    o.Albedo=lerp(stone,glass,window);o.Albedo*=1-window*mullion*.38;
    o.Metallic=window*.55;o.Smoothness=lerp(.18,.76,window);o.Occlusion=1-window*.15;return;
   }
   if(_Mode<1.5) {
    float2 size=_Mode<.5?float2(1.2,.45):float2(.28,.085);
    float row=floor(p.y/size.y);float2 q=p/size+float2(frac(row*.5)*.5,0);
    float2 edge=min(frac(q),1-frac(q))*size;
    joint=1-smoothstep(.001,.004+pixel*.3,min(edge.x,edge.y));variation=.87+.2*hash(floor(q));
   } else if(_Mode<2.5) {
    // Interlocking 2:1 herringbone, rotated 45 degrees, in real metres.
    float2 q=float2(p.x+p.y,p.y-p.x)*.70710678/.105;
    float2 cell=floor(q),f=frac(q);float phase=fmod(fmod(cell.x-cell.y,4)+4,4);
    float2 edge;float2 id;
    if(phase<2){edge=float2(min(f.x+phase,2-f.x-phase),min(f.y,1-f.y));id=cell-float2(phase,0);}
    else {float t=3-phase;edge=float2(min(f.x,1-f.x),min(f.y+t,2-f.y-t));id=cell-float2(0,t);}
    float aa=pixel/.105;joint=1-smoothstep(.015,.03+aa*.35,min(edge.x,edge.y));
    variation=.80+.30*hash(id);joint*=1-saturate(aa*.75);
   } else if(_Mode<3.5) {
    float patch=noise(w.xz*.037),detail=noise(w.xz*1.7);
    o.Albedo=lerp(float3(.16,.20,.075),float3(.33,.35,.17),patch)*(.8+.24*detail+.12*grain);
    o.Albedo=lerp(o.Albedo,float3(.40,.36,.26),smoothstep(.35,.7,1-n.y));
    o.Albedo=GammaToLinearSpace(o.Albedo);o.Smoothness=.02;o.Occlusion=1;o.Alpha=1;return;
   } else if(_Mode>4.5) {
    float f=frac(p.y/.18);joint=1-smoothstep(.015,.045+pixel,f);variation=.94+.07*noise(p*2);
   } else {
    float2 q=p/float2(.22,.34);float2 f=frac(q);
    joint=(1-smoothstep(.01,.035+pixel,f.x))*.4;
    variation=.77+.27*hash(floor(q))+.1*sin(f.x*6.283);
   }
   o.Albedo=_Color.rgb*variation*(.87+stain+.1*grain);
   o.Albedo=lerp(o.Albedo,_Color.rgb*.62,joint*.55);
   o.Smoothness=.13;o.Occlusion=1-joint*.15;o.Metallic=0;
  }
  ENDCG
 }
 FallBack "Standard"
}
