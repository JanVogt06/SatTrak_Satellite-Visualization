Shader "SatTrak/Stars"
{
    Properties
    {
        _Brightness ("Star brightness", Range(0, 4)) = 1
        _Amount ("Share of cells with a star", Range(0, 1)) = 0.16
        _BandColor ("Milky Way", Color) = (0.030, 0.040, 0.075, 1)
        _SpaceColor ("Space", Color) = (0.004, 0.006, 0.014, 1)
        _BandPole ("Pole of the Milky Way", Vector) = (0.45, 0.62, -0.64, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Background" "Queue"="Background" "PreviewType"="Skybox" }

        Pass
        {
            Cull Off
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _BandColor;
            half4 _SpaceColor;
            float4 _BandPole;
            half _Brightness;
            half _Amount;
            CBUFFER_END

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
                return o;
            }

            float4 Hash(float3 p)
            {
                float4 q = frac(p.xyzx * float4(0.1031, 0.1030, 0.0973, 0.1099));
                q += dot(q, q.wzxy + 33.33);
                return frac((q.xxyz + q.yzzw) * q.zywx);
            }

            float Noise(float3 p)
            {
                float3 cell = floor(p);
                float3 f = p - cell;
                f = f * f * (3.0 - 2.0 * f);
                float4 low = float4(Hash(cell).x, Hash(cell + float3(1, 0, 0)).x, Hash(cell + float3(0, 1, 0)).x, Hash(cell + float3(1, 1, 0)).x);
                float4 high = float4(Hash(cell + float3(0, 0, 1)).x, Hash(cell + float3(1, 0, 1)).x, Hash(cell + float3(0, 1, 1)).x, Hash(cell + float3(1, 1, 1)).x);
                float4 mixed = lerp(low, high, f.z);
                float2 row = lerp(mixed.xz, mixed.yw, f.x);
                return lerp(row.x, row.y, f.y);
            }

            float3 OnCube(float2 uv, float face)
            {
                float side = fmod(face, 2.0) < 0.5 ? 1.0 : -1.0;
                if (face < 2.0) return normalize(float3(1.0, uv.x, uv.y) * side);
                if (face < 4.0) return normalize(float3(uv.x, 1.0, uv.y) * side);
                return normalize(float3(uv.x, uv.y, 1.0) * side);
            }

            half3 Stars(float3 direction, float2 uv, float face, float cells, float amount, float pixel)
            {
                float2 cell = floor(uv * cells);
                float3 seed = float3(cell + 200.0, face * 17.0 + cells);
                float4 look = Hash(seed + 71.7);
                if (look.x > amount) return 0;

                float4 random = Hash(seed);
                float3 star = OnCube((cell + 0.2 + 0.6 * random.xy) / cells, face);
                float magnitude = pow(random.z, 9.0);
                float size = pixel * (0.55 + 0.75 * magnitude);
                float distance = length(direction - star) / size;

                half3 tint = lerp(half3(0.62, 0.76, 1.0), half3(1.0, 0.80, 0.58), look.y * look.y);
                return lerp(half3(1, 1, 1), tint, 0.7) * exp(-distance * distance) * (0.06 + 1.5 * magnitude);
            }

            half4 frag (v2f i) : SV_Target
            {
                float3 direction = normalize(i.direction);
                float pixel = max(length(fwidth(direction)) * 0.7, 0.0004);

                float3 size = abs(direction);
                float face;
                float2 uv;
                if (size.x >= size.y && size.x >= size.z) { uv = direction.yz / direction.x; face = direction.x > 0.0 ? 0.0 : 1.0; }
                else if (size.y >= size.z) { uv = direction.xz / direction.y; face = direction.y > 0.0 ? 2.0 : 3.0; }
                else { uv = direction.xy / direction.z; face = direction.z > 0.0 ? 4.0 : 5.0; }

                float side = dot(direction, normalize(_BandPole.xyz)) / 0.24;
                float band = exp(-side * side);
                float glow = 0.0;
                if (band > 0.02)
                {
                    float cloud = Noise(direction * 6.0) * 0.55 + Noise(direction * 19.0) * 0.45;
                    glow = (band - 0.02) * smoothstep(0.28, 0.85, cloud);
                }

                half3 color = _SpaceColor.rgb + _BandColor.rgb * glow;
                color += Stars(direction, uv, face, 17.0, _Amount, pixel) * _Brightness * 1.4;
                color += Stars(direction, uv, face, 47.0, _Amount * (0.6 + 1.6 * band), pixel) * _Brightness * 0.6;
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}
