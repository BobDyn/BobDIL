Shader "BobDIL/World Grid"
{
    Properties
    {
        _Color ("Ground", Color) = (0,0,0,1)
        _MinorColor ("Metre lines", Color) = (0.055,0.065,0.08,1)
        _MajorColor ("Ten metre lines", Color) = (0.14,0.17,0.21,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Lambert
        #pragma target 3.0
        struct Input { float3 worldPos; };
        fixed4 _Color, _MinorColor, _MajorColor;
        float Grid(float2 world, float spacing, float width)
        {
            float2 pixel=max(fwidth(world),float2(0.0001,0.0001));
            float2 distance=abs(frac(world/spacing+0.5)-0.5)*spacing;
            float2 coverage=1-smoothstep(max(0,width-pixel*0.5),width+pixel*0.5,distance);
            // Fade before the grid becomes smaller than a few pixels to avoid shimmer.
            coverage*=1-smoothstep(spacing*0.15,spacing*0.5,pixel);
            return max(coverage.x,coverage.y);
        }
        void surf(Input IN, inout SurfaceOutput o)
        {
            float distanceToCamera=distance(IN.worldPos,_WorldSpaceCameraPos);
            float minor=Grid(IN.worldPos.xz,1,0.012)*(1-smoothstep(35,90,distanceToCamera));
            float major=Grid(IN.worldPos.xz,10,0.025)*(1-smoothstep(140,350,distanceToCamera));
            o.Albedo=lerp(lerp(_Color.rgb,_MinorColor.rgb,minor),_MajorColor.rgb,major);
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
