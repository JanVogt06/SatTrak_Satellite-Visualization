Shader "SatTrak/SatelliteShape"
{
    Properties
    {
        _Brightness ("Brightness", Range(0.5, 4)) = 1.7
        _Lift ("Lift of dark colours", Range(0, 0.5)) = 0.1
        [HideInInspector] _Tint ("Tint", Color) = (0, 0, 0, 0)
        _Shade ("Light on the side facing away from the sun", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half _Brightness;
            half _Lift;
            half _Shade;
            CBUFFER_END

            UNITY_INSTANCING_BUFFER_START(Props)
                UNITY_DEFINE_INSTANCED_PROP(float4, _Tint)
            UNITY_INSTANCING_BUFFER_END(Props)

            float4 _AtmosphereSun;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                half3 color : COLOR;
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 position = TransformObjectToWorld(v.vertex.xyz);
                half3 normal = normalize(mul((float3x3)GetObjectToWorldMatrix(), v.normal));
                half3 view = normalize(_WorldSpaceCameraPos - position);
                normal = dot(normal, view) < 0 ? -normal : normal;

                half sun = saturate(dot(normal, _AtmosphereSun.xyz));
                half facing = dot(normal, view);
                half3 albedo = SRGBToLinear(v.color.rgb) + _Lift;
                o.color = albedo * (_Shade * (0.6 + 0.4 * facing) + (1.0 - _Shade) * sun) * _Brightness;
                half4 tint = UNITY_ACCESS_INSTANCED_PROP(Props, _Tint);
                o.color = lerp(o.color, tint.rgb * (0.75 + 0.45 * facing), tint.a);
                o.pos = TransformWorldToHClip(position);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                return half4(i.color, 1);
            }
            ENDHLSL
        }
    }
}
