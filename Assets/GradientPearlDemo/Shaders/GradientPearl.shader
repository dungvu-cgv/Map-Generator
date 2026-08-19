Shader "Pearl Gem/Gradient Pearl"
{
    Properties
    {
        _GradientTex("Gradient LUT", 2D) = "white" {}
        _FillLight("Global Fill Light", Range(0,2)) = 1.15
        _DirectionalStrength("Soft Directional Light", Range(0,1)) = 0.32
        _ShadowStrength("Soft Shadow Strength", Range(0,1)) = 0.18
        _MicroVariation("Micro Surface", Range(0,0.2)) = 0.035
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "GradientLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_GradientTex); SAMPLER(sampler_GradientTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _GradientTex_ST;
                half _FillLight;
                half _DirectionalStrength;
                half _ShadowStrength;
                half _MicroVariation;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionOS : TEXCOORD2; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionOS = input.positionOS.xyz;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float gradientT = saturate(input.positionOS.y + 0.5);
                half3 baseColor = SAMPLE_TEXTURE2D(_GradientTex, sampler_GradientTex, float2(gradientT, 0.5)).rgb;
                half micro = frac(sin(dot(input.positionWS.xy + input.positionWS.z, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
                baseColor *= 1.0 + micro * _MicroVariation;

                half3 normal = normalize(input.normalWS);
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half diffuse = saturate(dot(normal, mainLight.direction));
                half softShadow = lerp(1.0 - _ShadowStrength, 1.0, mainLight.shadowAttenuation);
                half directional = diffuse * _DirectionalStrength * softShadow;
                half3 lighting = _FillLight + mainLight.color * directional;
                return half4(baseColor * lighting, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
