Shader "SliceDemo/WatermelonCrossSection"
{
    Properties
    {
        _FleshTex ("Flesh & Seeds Texture (Tileable)", 2D) = "white" {}
        _FleshTint ("Flesh Tint", Color) = (1, 1, 1, 1)
        _FleshScale ("Triplanar Flesh Scale", Float) = 1.6
        _PithColor ("White Pith Color", Color) = (0.91, 0.96, 0.80, 1)
        _RindColor ("Outer Rind Color", Color) = (0.14, 0.45, 0.16, 1)
        _PithStart ("Pith Start Radius (0..1)", Range(0.5, 0.98)) = 0.84
        _RindStart ("Rind Start Radius (0..1)", Range(0.7, 1.0)) = 0.94
        _EdgeSoftness ("Layer Edge Softness", Range(0.002, 0.08)) = 0.025
        _NoiseFreq ("Organic Edge Noise Freq", Float) = 12.0
        _NoiseAmp ("Organic Edge Noise Amp", Range(0.0, 0.06)) = 0.02
        _Glossiness ("Juicy Wetness Gloss", Range(1, 128)) = 48.0
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float3 uv2        : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 normalOS   : TEXCOORD2;
                float3 origUv2    : TEXCOORD3;
            };

            TEXTURE2D(_FleshTex);
            SAMPLER(sampler_FleshTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _FleshTex_ST;
                half4 _FleshTint;
                float _FleshScale;
                half4 _PithColor;
                half4 _RindColor;
                float _PithStart;
                float _RindStart;
                float _EdgeSoftness;
                float _NoiseFreq;
                float _NoiseAmp;
                float _Glossiness;
                float _SpecStrength;
            CBUFFER_END

            // Simple 3D hash noise for organic pith-to-flesh boundary
            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);

                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);

                return lerp(nxy0, nxy1, f.z);
            }

            half3 SampleTriplanarFlesh(float3 localPos, float3 localNormal)
            {
                float3 blend = abs(localNormal);
                blend = pow(blend, 4.0);
                blend /= max(blend.x + blend.y + blend.z, 1e-5);

                float3 coord = localPos * _FleshScale;
                half3 cx = SAMPLE_TEXTURE2D(_FleshTex, sampler_FleshTex, coord.yz).rgb;
                half3 cy = SAMPLE_TEXTURE2D(_FleshTex, sampler_FleshTex, coord.xz).rgb;
                half3 cz = SAMPLE_TEXTURE2D(_FleshTex, sampler_FleshTex, coord.xy).rgb;

                return (cx * blend.x + cy * blend.y + cz * blend.z) * _FleshTint.rgb;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.normalOS = IN.normalOS;
                OUT.origUv2 = IN.uv2;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                // Normalized distance from fruit center [0..1+]
                float dist = length(IN.origUv2);
                float n = (ValueNoise3D(IN.origUv2 * _NoiseFreq) - 0.5) * 2.0 * _NoiseAmp;
                float d = dist + n;

                half3 fleshCol = SampleTriplanarFlesh(IN.origUv2, IN.normalOS);

                float pithBlend = smoothstep(_PithStart - _EdgeSoftness, _PithStart + _EdgeSoftness, d);
                float rindBlend = smoothstep(_RindStart - _EdgeSoftness, _RindStart + _EdgeSoftness, d);

                half3 albedo = lerp(fleshCol, _PithColor.rgb, pithBlend);
                albedo = lerp(albedo, _RindColor.rgb, rindBlend);

                // URP Lighting (Main Light + Shadows + SH Ambient + Juicy Specular)
                float3 normalWS = normalize(IN.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                float NdotL = saturate(dot(normalWS, mainLight.direction));
                half3 diffuse = mainLight.color * (NdotL * mainLight.shadowAttenuation);
                half3 ambient = SampleSH(normalWS);

                // Wet specular on inner flesh (less on dry pith/rind)
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float3 halfDir = normalize(mainLight.direction + viewDirWS);
                float spec = pow(saturate(dot(normalWS, halfDir)), _Glossiness) * _SpecStrength;
                float wetMask = 1.0 - pithBlend * 0.7;
                half3 specular = mainLight.color * (spec * wetMask * mainLight.shadowAttenuation);

                half3 finalColor = albedo * (diffuse + ambient) + specular;
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment

            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
    }
}
