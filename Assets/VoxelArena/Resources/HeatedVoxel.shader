Shader "VoxelArena/HeatedVoxel"
{
    Properties
    {
        _HeatClock ("Heat clock", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "HeatedVoxel"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _HeatClock;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 faceOffset : TEXCOORD0;
                float4 heat : TEXCOORD1;
                float3 armorColor : TEXCOORD2;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float4 heat : TEXCOORD1;
                float3 armorColor : TEXCOORD2;
            };

            float BurnProgress(float ignitionTime)
            {
                return saturate((_HeatClock - ignitionTime) / 1.15);
            }

            float BurnPulse(float burn)
            {
                float endPhase = saturate((burn - 0.50) * 2.0);
                return sin(endPhase * 12.56637) * smoothstep(0.0, 0.25, endPhase);
            }

            float ImpactPulse(float4 heat)
            {
                if (heat.x <= 0.0)
                    return 0.0;

                float impact = saturate((_HeatClock - heat.y) / 0.28);
                return sin(impact * 3.141593) * heat.x;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz;
                float3 fromCenter = input.faceOffset + input.normalOS * 0.02625;
                float scale = 1.0 + ImpactPulse(input.heat) * 0.16;
                if (input.heat.w > 0.0)
                {
                    float burn = BurnProgress(input.heat.w);
                    scale *= (1.0 + BurnPulse(burn) * 0.14) * (1.0 - smoothstep(0.88, 1.0, burn));
                }
                position += fromCenter * (scale - 1.0);
                output.positionCS = TransformObjectToHClip(position);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.heat = input.heat;
                output.armorColor = input.armorColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float age = max(0, _HeatClock - input.heat.y);
                float phase = saturate((1.0 - input.heat.x) * 0.48 + age / lerp(6.5, 8.75, input.heat.z));
                half3 color = half3(1.0, 0.99, 0.94);
                color = lerp(color, half3(0.92, 0.025, 0.012), smoothstep(0.08, 0.18, phase));
                color = lerp(color, half3(1.0, 0.20, 0.015), smoothstep(0.15, 0.30, phase));
                color = lerp(color, half3(1.0, 0.80, 0.075), smoothstep(0.30, 0.45, phase));
                color = lerp(color, half3(0.58, 0.48, 0.15), smoothstep(0.45, 0.62, phase));
                color = lerp(color, half3(0.52, 0.54, 0.56), smoothstep(0.62, 0.79, phase));
                float grayVariation = frac(input.heat.z * 7.31);
                half3 cooledGray = lerp(half3(0.055, 0.060, 0.070), half3(0.29, 0.30, 0.31), grayVariation);
                color = lerp(color, cooledGray, smoothstep(0.79, 1.0, phase));
                half light = 0.77 + 0.23 * saturate(dot(normalize(input.normalWS), normalize(half3(0.35, 0.8, -0.5))));
                half3 surfaceColor = input.heat.x > 0.0
                    ? color * lerp(light, 1.28, 1.0 - phase)
                    : input.armorColor * light;
                if (input.heat.w > 0.0)
                {
                    float burn = BurnProgress(input.heat.w);
                    half3 ember = lerp(half3(0.8, 0.025, 0.008), half3(1.0, 0.42, 0.02), smoothstep(0.15, 0.65, burn));
                    ember = lerp(ember, half3(1.0, 0.97, 0.76), smoothstep(0.60, 1.0, burn));
                    surfaceColor = lerp(surfaceColor, ember, smoothstep(0.0, 0.48, burn));
                    surfaceColor *= 1.0 + BurnPulse(burn) * 0.30;
                }
                return half4(surfaceColor * (1.0 + ImpactPulse(input.heat) * 0.38), 1.0);
            }
            ENDHLSL
        }
    }
}
