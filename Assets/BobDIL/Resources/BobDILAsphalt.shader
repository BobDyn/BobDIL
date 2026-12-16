Shader "BobDIL/Asphalt"
{
    Properties { _Color ("Color",Color)=(.20,.21,.22,1) _Grass ("Grass",Float)=0 _Diffuse ("Asphalt albedo",2D)="white" {} _Normal ("Asphalt normal",2D)="bump" {} _Roughness ("Asphalt roughness",2D)="white" {} _Photographic ("Use maps",Float)=0 _ParkingLot ("Parking markings",Float)=0 _LotCenter ("Lot center",Vector)=(0,0,0,0) _LotSize ("Lot size",Vector)=(100,0,100,0) _SurfaceTone ("Surface tone",Float)=1 }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        struct Input {float3 worldPos;};
        fixed4 _Color; float _Grass,_Photographic,_ParkingLot,_SurfaceTone;float4 _LotCenter,_LotSize;sampler2D _Diffuse,_Normal,_Roughness;
        float hash(float2 p) {return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
        float noise(float2 p)
        {
            float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
            return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 p=IN.worldPos.xz;
            float fine=noise(p*95),medium=noise(p*7),patch=noise(p*.055);
            float pixel=max(length(ddx(p)),length(ddy(p)));
            fine=lerp(fine,.5,saturate(pixel*65));
            float wear=.78+.25*patch+.16*medium+.12*fine;
            o.Albedo=_Color.rgb*wear;
            if(_Photographic>.5 && _Grass<.5) {
                float2 uv=p/3;
                o.Albedo=tex2D(_Diffuse,uv).rgb*(.80+.22*patch+.07*noise(p*.31));
                o.Normal=UnpackNormal(tex2D(_Normal,uv));
                o.Smoothness=(1-tex2D(_Roughness,uv).r)*.45;
            }
            else o.Smoothness=lerp(.12,.02,_Grass);
            o.Albedo*=_SurfaceTone;
            if(_ParkingLot>.5)
            {
                // Full-size 2.7 x 5.2 m stalls, paired rows and an access aisle.
                // Paint shares the asphalt normal and wears into its aggregate.
                float2 local=p-_LotCenter.xz;
                float x=abs(frac(local.x/2.7+.5)-.5)*2.7;
                float z=abs(frac(local.y/18+.5)-.5)*18;
                float aa=max(.004,pixel*.65);
                float divider=(1-smoothstep(.05-aa,.05+aa,x))*(1-smoothstep(5.15-aa,5.15+aa,z));
                float back=1-smoothstep(.05-aa,.05+aa,z);
                float2 edge=_LotSize.xz*.5-abs(local);
                float paint=max(divider,back)*smoothstep(2.5,3,min(edge.x,edge.y));
                float worn=smoothstep(.22,.65,noise(p*17))*(.5+.25*noise(p*.9));
                o.Albedo=lerp(o.Albedo,float3(.65,.63,.56),saturate(paint*worn));
                o.Smoothness=lerp(o.Smoothness,.08,paint);
            }
            o.Metallic=0;o.Occlusion=1;o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
