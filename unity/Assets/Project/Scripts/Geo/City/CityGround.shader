Shader "SatTrak/CityGround"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    struct appdata
    {
        float4 vertex : POSITION;
        half4 color : COLOR;
        float2 light : TEXCOORD0;
    };

    struct v2f
    {
        float4 pos : SV_POSITION;
        half4 color : COLOR;
        float2 light : TEXCOORD0;
    };

    v2f vert (appdata v)
    {
        v2f o;
        o.pos = float4(v.vertex.x * 2.0 - 1.0, 1.0 - v.vertex.y * 2.0, 0.5, 1.0);
        #if UNITY_UV_STARTS_AT_TOP
        o.pos.y = -o.pos.y;
        #endif
        o.color = v.color;
        o.light = v.light;
        return o;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZTest Always
        ZWrite Off

        Pass
        {
            Name "Ground"
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (v2f i) : SV_Target { return half4(i.color.rgb * i.color.a, i.color.a); }
            ENDHLSL
        }

        Pass
        {
            Name "Light"
            BlendOp Max
            Blend One One

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag (v2f i) : SV_Target
            {
                half across = 1.0 - abs(i.light.y);
                return i.light.x * across * across;
            }
            ENDHLSL
        }
    }
}
