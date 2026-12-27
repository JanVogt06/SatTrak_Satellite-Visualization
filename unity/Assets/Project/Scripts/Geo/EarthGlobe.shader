Shader "SatTrak/EarthGlobe"
{
    Properties
    {
        [MainTexture] _BaseMap ("Imagery", 2D) = "white" {}
        _Exposure ("Exposure", Range(0.5, 3)) = 1.5
        _Water ("Water tint", Color) = (0.03, 0.09, 0.2, 1)
        _NightLight ("Night light", Color) = (0.36, 0.42, 0.56, 1)
        _RimColor ("Rim", Color) = (0.45, 0.68, 1, 1)
        _RimStrength ("Rim strength", Range(0, 1)) = 0.65
        _Twilight ("Twilight width", Range(0.02, 0.5)) = 0.18
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _Water;
            half4 _NightLight;
            half4 _RimColor;
            half _Exposure;
            half _RimStrength;
            half _Twilight;
            CBUFFER_END

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.positionWS = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Exposure + _Water.rgb;

                float3 normal = normalize(i.normalWS);
                float3 towardsCamera = normalize(_WorldSpaceCameraPos - i.positionWS);
                half facing = dot(normal, _AtmosphereSun.xyz);
                half day = smoothstep(-_Twilight, _Twilight, facing);
                half3 sunlit = lerp(_NightLight.rgb, 0.6 + 0.4 * saturate(facing), day);
                half3 light = lerp(half3(1.0, 1.0, 1.0), sunlit, _DayNightAmount);

                half rim = pow(1.0 - saturate(dot(normal, towardsCamera)), 3.0) * _RimStrength;
                return half4(lerp(albedo, _RimColor.rgb, rim) * light + CityLights(i.positionWS) * (1.0 - rim), 1);
            }
            ENDHLSL
        }
    }
}
