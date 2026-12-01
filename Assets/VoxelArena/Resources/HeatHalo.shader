Shader "VoxelArena/HeatHalo"
{
    Properties { _HeatClock ("Heat clock", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HeatClock;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 faceOffset : TEXCOORD0;
                float3 heat : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 offset : TEXCOORD0;
                float3 heat : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS + input.faceOffset * 1.15 + input.normalOS * 0.008;
                output.positionCS = TransformObjectToHClip(position);
                output.offset = input.faceOffset / 0.02625;
                output.heat = input.heat;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float phase = saturate((1.0 - input.heat.x) * 0.48
                    + max(0.0, _HeatClock - input.heat.y) / lerp(6.5, 8.75, input.heat.z));
                float amount = (1.0 - smoothstep(0.12, 0.70, phase)) * input.heat.x;
                float halo = (1.0 - smoothstep(0.08, 1.0, length(input.offset))) * amount * 0.15;
                half3 tint = lerp(half3(1.0, 0.19, 0.025), half3(1.0, 0.70, 0.25), 1.0 - phase);
                return half4(tint * halo, 0.0);
            }
            ENDHLSL
        }
    }
}
