Shader "BobDIL/Body Lettering"
{
 Properties { _MainTex("Font",2D)="white" {} _Cutoff("Cutout",Range(0,1))=.4 }
 SubShader {
  Tags {"Queue"="AlphaTest+5" "RenderType"="TransparentCutout"}
  Cull Back Offset -1,-1
  CGPROGRAM
  #pragma surface surf Standard alphatest:_Cutoff
  #pragma target 3.0
  sampler2D _MainTex;
  struct Input {float2 uv_MainTex;float4 color:COLOR;};
  void surf(Input IN,inout SurfaceOutputStandard o){o.Albedo=IN.color.rgb;o.Alpha=tex2D(_MainTex,IN.uv_MainTex).a;o.Smoothness=.35;}
  ENDCG
 }
 FallBack "Transparent/Cutout/Diffuse"
}
