Shader "SatTrak/Footprint"
{
    Properties
    {
        [PerRendererData] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.14
        _Lift ("Share of the distance the area is drawn in front of the ground", Range(0, 0.1)) = 0.035
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }

        Pass
        {
            Name "Footprint"
            Tags { "LightMode"="UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../Geo/Atmosphere.hlsl"

            half4 _Color;
            half _Opacity;
            float _Lift;

            struct v2f
            {
                float4 pos : SV_POSITION;
                half facing : TEXCOORD0;
            };

            v2f vert (float4 vertex : POSITION)
            {
                v2f o;
                float3 world = TransformObjectToWorld(vertex.xyz);
                float3 view = TransformWorldToView(world);
                float4 lifted = TransformWViewToHClip(view * (1.0 - _Lift));
                o.pos = TransformWViewToHClip(view);
                o.pos.z = lifted.z / lifted.w * o.pos.w;
                o.facing = smoothstep(0.0, 0.12, dot(SurfaceUp(world), normalize(_WorldSpaceCameraPos - world)));
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half away = smoothstep(800000.0, 3000000.0, _AtmosphereCameraHeight);
                return half4(_Color.rgb, _Opacity * i.facing * away);
            }
            ENDHLSL
        }
    }
}
