Shader "SatTrak/Halo"
{
    Properties
    {
        _Color ("Colour", Color) = (0.30, 0.56, 1, 1)
        _Strength ("Strength", Range(0, 2)) = 0.85
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-150" }

        Pass
        {
            Name "Halo"
            Tags { "LightMode"="UniversalForward" }

            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Atmosphere.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half _Strength;
            CBUFFER_END

            float _DayNightAmount;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            v2f vert (float4 vertex : POSITION)
            {
                v2f o;
                o.positionWS = TransformObjectToWorld(vertex.xyz);
                o.pos = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                float radius = _AtmosphereCenter.w;
                float3 direction = normalize(i.positionWS - _WorldSpaceCameraPos);
                float3 toCenter = (_AtmosphereCenter.xyz - _WorldSpaceCameraPos) / radius;
                float3 closest = direction * dot(toCenter, direction) - toCenter;
                float distance = length(closest);
                float height = max(distance - 1.0, 0.0);

                half glow = exp(-height / 0.012) * 0.75 + exp(-height / 0.05) * 0.3;
                glow *= smoothstep(0.24, 0.12, height);

                half lit = lerp(0.06, 1.0, smoothstep(-0.45, 0.5, dot(closest / distance, _AtmosphereSun.xyz)));
                glow *= lerp(1.0, lit, _DayNightAmount) * _Strength;
                return half4(lerp(_Color.rgb, half3(0.8, 0.9, 1.0), saturate(glow - 0.45)) * glow, 1);
            }
            ENDHLSL
        }
    }
}
