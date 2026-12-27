Shader "SatTrak/TerrainTile"
{
    Properties
    {
        _MainTex ("Imagery", 2D) = "white" {}
        [NoScaleOffset] _DetailTex ("City ground", 2D) = "black" {}
        [NoScaleOffset] _LightTex ("Street lights", 2D) = "black" {}
        _DetailAmount ("City ground amount", Float) = 0
        _Exposure ("Exposure", Range(0.5, 2)) = 1.35
        _Sink ("Sink", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Atmosphere.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_DetailTex);
            SAMPLER(sampler_DetailTex);
            TEXTURE2D(_LightTex);
            SAMPLER(sampler_LightTex);

            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half _DetailAmount;
            half _Exposure;
            float _Sink;
            CBUFFER_END

            float _CityRange;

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
                o.positionWS = TransformObjectToWorld(v.vertex.xyz - v.normal * _Sink);
                o.pos = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normal);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * _Exposure;
                float distance = length(i.positionWS - _WorldSpaceCameraPos);
                half detail = _DetailAmount * (1.0 - smoothstep(_CityRange * 0.55, _CityRange, distance));
                half4 ground = SAMPLE_TEXTURE2D(_DetailTex, sampler_DetailTex, i.uv) * detail;
                half lamps = SAMPLE_TEXTURE2D(_LightTex, sampler_LightTex, i.uv).r * detail;

                half3 painted = SRGBToLinear(ground.rgb / max(ground.a, 0.001));
                albedo = lerp(albedo, painted, ground.a);

                half3 up = SurfaceUp(i.positionWS);
                half3 color = albedo * GroundLight(normalize(i.normalWS), up);
                color += half3(1.0, 0.55, 0.20) * lamps * 0.55 * (1.0 - DayAmount());
                return half4(ApplyHaze(color, i.positionWS) + CityLights(i.positionWS) * saturate(0.15 + 2.2 * dot(albedo, half3(0.3, 0.5, 0.2))), 1);
            }
            ENDHLSL
        }
    }
}
