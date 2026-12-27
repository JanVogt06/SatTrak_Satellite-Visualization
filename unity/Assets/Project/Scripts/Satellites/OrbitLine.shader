Shader "SatTrak/OrbitLine"
{
    Properties
    {
        [PerRendererData] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Width ("Width in pixels at 1080 lines", Range(1, 10)) = 2.6
        _Tail ("Opacity at the end", Range(0, 1)) = 0.12
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }

        Pass
        {
            Name "OrbitLine"
            Tags { "LightMode"="UniversalForward" }

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            half4 _Color;
            float _Width;
            half _Tail;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 along : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float side : TEXCOORD0;
                half fade : TEXCOORD1;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 view = TransformWorldToView(TransformObjectToWorld(v.vertex.xyz));
                float3 along = TransformWorldToViewDir(TransformObjectToWorldDir(v.along));
                o.pos = TransformWViewToHClip(view);

                float2 direction = along.xy * -view.z + view.xy * along.z;
                direction = normalize(direction + float2(1e-6, 0.0));
                float2 across = float2(-direction.y, direction.x);

                float pixels = (_Width * 0.5 + 1.0) * _ScreenParams.y / 1080.0;
                o.pos.xy += across * v.uv.y * pixels * 2.0 / _ScreenParams.xy * abs(o.pos.w) * float2(1.0, _ProjectionParams.x < 0.0 ? -1.0 : 1.0);
                o.side = v.uv.y * (_Width * 0.5 + 1.0);
                o.fade = 1.0 - v.uv.x;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half edge = saturate(_Width * 0.5 + 0.5 - abs(i.side));
                half opacity = lerp(_Tail, 1.0, i.fade * i.fade);
                half3 color = lerp(_Color.rgb, half3(1, 1, 1), 0.55 * pow(abs(i.fade), 24.0));
                return half4(color, _Color.a * opacity * edge);
            }
            ENDHLSL
        }
    }
}
