Shader "BobDIL/Campus Lettering"
{
 Properties { _Color("Letter color",Color)=(.25,.20,.14,1) _MainTex("Font atlas",2D)="white"{} _Cutoff("Cutoff",Range(0,1))=.4 }
 SubShader {
  Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
  Cull Off ZWrite On ZTest LEqual
  CGPROGRAM
  #pragma surface surf Standard alphatest:_Cutoff fullforwardshadows
  #pragma target 3.0
  sampler2D _MainTex;fixed4 _Color;
  struct Input {float2 uv_MainTex;};
  void surf(Input IN,inout SurfaceOutputStandard o){o.Albedo=_Color.rgb;o.Metallic=.5;o.Smoothness=.3;o.Alpha=tex2D(_MainTex,IN.uv_MainTex).a;}
  ENDCG
 }
 FallBack "Transparent/Cutout/Diffuse"
}
