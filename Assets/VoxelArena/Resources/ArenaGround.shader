Shader "VoxelArena/ArenaGround"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 ground : TEXCOORD0;
                float height : TEXCOORD1;
                half top : TEXCOORD2;
            };

            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(positionOS);
                output.positionCS = TransformWorldToHClip(world);
                output.ground = world.xz * 0.5;
                output.height = world.y;
                output.top = saturate(normalOS.y);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 tile = floor(input.ground);
                float variation = frac(sin(dot(tile, float2(12.9898, 78.233))) * 43758.5453);
                float2 grid = abs(frac(input.ground - 0.5) - 0.5);
                float2 fade = max(fwidth(input.ground), 0.001);
                float2 gridMask = 1.0 - smoothstep(0.006, 0.006 + fade, grid);
                half3 color = lerp(half3(0.37, 0.47, 0.57), half3(0.41, 0.51, 0.60), variation);
                half3 wall = lerp(half3(0.018, 0.030, 0.055), half3(0.14, 0.20, 0.27),
                    smoothstep(-2.5, 0.0, input.height));
                return half4(lerp(wall, color - max(gridMask.x, gridMask.y) * 0.022, input.top), 1.0);
            }
            ENDHLSL
        }
    }
}
