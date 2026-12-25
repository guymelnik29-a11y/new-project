// Letters on walls and vehicles. Takes only the shape from the font texture and the colour from the text itself.
Shader "Bad Ambulance/Sign"
{
    Properties
    {
        _MainTex ("Font", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
            CBUFFER_END

            struct Input
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
            };

            struct Middle
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 colour : COLOR;
                float fog : TEXCOORD1;
            };

            Middle Vertex(Input i)
            {
                Middle o;
                o.position = TransformObjectToHClip(i.position.xyz);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.colour = i.colour;
                o.fog = ComputeFogFactor(o.position.z);
                return o;
            }

            half4 Fragment(Middle i) : SV_Target
            {
                half shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                return half4(MixFog(i.colour.rgb, i.fog), i.colour.a * shape);
            }
            ENDHLSL
        }
    }
}
