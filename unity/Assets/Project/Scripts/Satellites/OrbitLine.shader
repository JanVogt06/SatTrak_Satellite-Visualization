Shader "SatTrak/OrbitLine"
{
    Properties
    {
        [PerRendererData] _Color ("Colour", Color) = (1, 1, 1, 1)
        _Width ("Width in pixels at 1080 lines", Range(1, 10)) = 2.6
        _Tail ("Opacity at the end", Range(0, 1)) = 0.12
        _Glow ("White glow at the start", Range(0, 1)) = 0.55
        _Lift ("Share of the distance the line is drawn in front of the ground", Range(0, 0.1)) = 0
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
            #include "../Geo/Atmosphere.hlsl"

            half4 _Color;
            float _Width;
            half _Tail;
            half _Glow;
            float _Lift;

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
                half facing : TEXCOORD2;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 world = TransformObjectToWorld(v.vertex.xyz);
                float3 view = TransformWorldToView(world);
                float3 along = TransformWorldToViewDir(TransformObjectToWorldDir(v.along));
                o.pos = TransformWViewToHClip(view);

                float2 direction = along.xy * -view.z + view.xy * along.z;
                direction = normalize(direction + float2(1e-6, 0.0));
                float2 across = float2(-direction.y, direction.x);

                float pixels = (_Width * 0.5 + 1.0) * _ScreenParams.y / 1080.0;
                o.pos.xy += across * v.uv.y * pixels * 2.0 / _ScreenParams.xy * abs(o.pos.w) * float2(1.0, _ProjectionParams.x < 0.0 ? -1.0 : 1.0);
                o.side = v.uv.y * (_Width * 0.5 + 1.0);
                o.fade = 1.0 - v.uv.x;

                float4 lifted = TransformWViewToHClip(view * (1.0 - _Lift));
                o.pos.z = _Lift > 0.0 ? lifted.z / lifted.w * o.pos.w : o.pos.z;
                o.facing = _Lift > 0.0 ? smoothstep(0.0, 0.12, dot(SurfaceUp(world), normalize(_WorldSpaceCameraPos - world))) : 1.0;
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half edge = saturate(_Width * 0.5 + 0.5 - abs(i.side));
                half opacity = lerp(_Tail, 1.0, i.fade * i.fade);
                half3 color = lerp(_Color.rgb, half3(1, 1, 1), _Glow * pow(abs(i.fade), 24.0));
                return half4(color, _Color.a * opacity * edge * i.facing);
            }
            ENDHLSL
        }
    }
}
