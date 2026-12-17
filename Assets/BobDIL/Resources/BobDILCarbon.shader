Shader "BobDIL/Carbon Livery"
{
 Properties { _Color("Base",Color)=(.025,.027,.03,1) _Orange("Burnt orange",Color)=(.5,.15,.025,1) _Purple("Purple",Color)=(.08,.035,.15,1) _Livery("Livery",Float)=0 _ExteriorOnly("Paint exterior only",Float)=0 _PatternOffset("Panel pattern origin",Float)=0 _Glossiness("Resin smoothness",Range(0,1))=.48 }
 SubShader {
  Tags {"RenderType"="Opaque"}
  Cull Off
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
  #pragma target 3.0
  struct Input {float3 local;float facing:VFACE;};
  fixed4 _Color,_Orange,_Purple;float _Livery,_ExteriorOnly,_Glossiness,_PatternOffset;
  void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.local=v.vertex.xyz;}
  void surf(Input IN,inout SurfaceOutputStandard o)
  {
   float2 p=float2(IN.local.z,IN.local.y-_PatternOffset+abs(IN.local.x)*.35);
   float2 weave=p*540;float2 f=frac(weave);float checker=fmod(floor(weave.x)+floor(weave.y),2);
   float fiber=lerp(sin(f.x*3.14159),sin(f.y*3.14159),checker);
   float visible=1-saturate(max(length(ddx(p)),length(ddy(p)))*500);
   o.Albedo=_Color.rgb*(.83+.3*lerp(.5,fiber,visible));
   float painted=0;
   if(_Livery>.5 && (_ExteriorOnly<.5 || IN.facing>=0))
   {
    float sweep=.31+.17*sin(p.x*3.3+.8);
    float stripe=p.y-sweep;
    float aa=max(.001,length(fwidth(p)));
    float orange=1-smoothstep(.10-aa,.10+aa,abs(stripe));
    float purple=1-smoothstep(.24-aa,.24+aa,abs(stripe+.13));
    float white=(1-smoothstep(.005-aa,.005+aa,abs(abs(stripe)-.112)));
    o.Albedo=lerp(o.Albedo,_Purple.rgb,purple*.94);
    o.Albedo=lerp(o.Albedo,_Orange.rgb,orange*.96);
    o.Albedo=lerp(o.Albedo,float3(.77,.78,.76),white*.9);
    // Restrained constellation motif across the painted panels.
    float2 starGrid=float2(p.x*4.2,(p.y+.06*sin(p.x*8))*8);
    float2 star=abs(frac(starGrid)-.5);
    float rays=min(max(star.x*.32,star.y*3),max(star.x*3,star.y*.32));
    float sparkle=1-smoothstep(.032,.05+aa*8,rays);
    o.Albedo=lerp(o.Albedo,float3(.8,.8,.77),sparkle*.32*purple);
    painted=max(orange,purple);
   }
   o.Normal=float3(0,0,IN.facing>=0?1:-1);
   o.Metallic=0;o.Smoothness=_Glossiness-.08*painted+.025*(fiber-.5)*visible;o.Occlusion=1;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
