Shader "VoxelArena/LaserTrail"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 tint : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION, half4 tint : COLOR, float2 uv : TEXCOORD0)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.tint = tint;
                output.uv = uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half ribbon = saturate(1.0 - abs(input.uv.y * 2.0 - 1.0));
                half core = smoothstep(0.52, 1.0, ribbon);
                half3 color = lerp(input.tint.rgb, half3(1.0, 0.96, 0.88), core * 0.32);
                return half4(color, input.tint.a * smoothstep(0.0, 0.55, ribbon));
            }
            ENDHLSL
        }
    }
}
