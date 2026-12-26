Shader "SatTrak/Sky"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-200" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode"="UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Atmosphere.hlsl"

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            v2f vert (float4 vertex : POSITION)
            {
                v2f o;
                o.direction = vertex.xyz;
                o.pos = TransformObjectToHClip(vertex.xyz);
                #if UNITY_REVERSED_Z
                o.pos.z = 0.0;
                #else
                o.pos.z = o.pos.w * 0.9999999;
                #endif
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                float3 direction = normalize(i.direction);
                float3 up = SurfaceUp(_WorldSpaceCameraPos);
                float rise = dot(direction, up);
                float height = max(_AtmosphereCameraHeight, 0.0);
                float here = exp(-height / AIR_SCALE_HEIGHT);

                float air = here / (abs(rise) + 0.07);
                if (rise < 0.0)
                {
                    float lowest = (_AtmosphereCenter.w + height) * sqrt(saturate(1.0 - rise * rise)) - _AtmosphereCenter.w;
                    air = 2.0 * exp(-max(lowest, 0.0) / AIR_SCALE_HEIGHT) / 0.07 - air;
                }

                half nearHorizon = 1.0 - exp(-air * 0.16);
                half3 color = lerp(_AtmosphereZenith.rgb, _AtmosphereHaze.rgb, nearHorizon);

                half low = saturate(1.0 - abs(_AtmosphereSun.w * 2.0 - 1.0));
                half towardsSun = pow(saturate(dot(direction, _AtmosphereSun.xyz) * 0.5 + 0.5), 5.0);
                color += half3(0.55, 0.22, 0.06) * low * towardsSun * nearHorizon;

                half alpha = (1.0 - exp(-air * 2.2)) * lerp(0.55, 1.0, DayAmount());
                return half4(color * lerp(1.0, DAY_EXPOSURE, DayAmount()), alpha);
            }
            ENDHLSL
        }
    }
}
