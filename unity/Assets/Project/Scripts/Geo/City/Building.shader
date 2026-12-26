Shader "SatTrak/Building"
{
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
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "../Atmosphere.hlsl"

            #define FLOOR_HEIGHT 3.2
            #define WINDOW_SPACING 2.8

            struct appdata
            {
                float4 vertex : POSITION;
                float4 normal : NORMAL;
                half4 color : COLOR;
                float2 facade : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                float2 facade : TEXCOORD2;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.positionWS = TransformObjectToWorld(v.vertex.xyz);
                o.pos = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normal.xyz);
                o.color = half4(SRGBToLinear(v.color.rgb), v.color.a);
                o.facade = v.facade;
                return o;
            }

            float Hash(float2 p)
            {
                p = frac(p * float2(0.1031, 0.1030));
                p += dot(p, p.yx + 33.33);
                return frac((p.x + p.y) * p.x);
            }

            half4 frag (v2f i) : SV_Target
            {
                half3 normal = normalize(i.normalWS);
                half3 up = SurfaceUp(i.positionWS);
                half3 albedo = i.color.rgb;
                half3 lamps = 0;

                float2 cell = i.facade / float2(WINDOW_SPACING, FLOOR_HEIGHT);
                float2 blur = fwidth(cell);
                half detail = saturate(1.4 - max(blur.x, blur.y) * 2.2);
                half wall = step(0.5, i.color.a) * step(0.0, i.facade.y);

                float2 inside = frac(cell);
                float2 edge = max(blur * 0.5, 0.02);
                float2 box = smoothstep(float2(0.24, 0.28) - edge, float2(0.24, 0.28) + edge, inside)
                           * (1.0 - smoothstep(float2(0.76, 0.80) - edge, float2(0.76, 0.80) + edge, inside));
                half window = lerp(0.27, box.x * box.y, detail) * wall;

                albedo = lerp(albedo, albedo * 0.35 + half3(0.02, 0.03, 0.05), window * 0.85);

                half shade = lerp(1.0, saturate(0.62 + i.facade.y * 0.03), step(0.5, i.color.a));
                float2 group = floor(cell / float2(5.0, 3.0));
                half lit = lerp(step(0.62, Hash(group)) * 0.8 + 0.06, step(0.68, Hash(floor(cell))), detail);
                half3 warm = lerp(half3(1.0, 0.62, 0.28), half3(0.95, 0.85, 0.68), Hash(group + 17.0));
                lamps = warm * window * lit * 0.9 * (1.0 - DayAmount());

                half3 color = albedo * GroundLight(normal, up) * shade + lamps;
                return half4(ApplyHaze(color, i.positionWS), 1);
            }
            ENDHLSL
        }
    }
}
