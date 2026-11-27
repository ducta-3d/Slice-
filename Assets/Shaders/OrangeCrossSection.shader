Shader "SliceDemo/OrangeCrossSection"
{
    Properties
    {
        _FleshTex ("Orange Pulp Texture (Tileable)", 2D) = "white" {}
        _FleshTint ("Flesh Tint", Color) = (1, 1, 1, 1)
        _FleshScale ("Triplanar Pulp Scale", Float) = 2.2
        _PithColor ("White Pith & Vein Color", Color) = (0.98, 0.96, 0.88, 1)
        _RindColor ("Outer Orange Rind Color", Color) = (0.95, 0.50, 0.06, 1)
        _PithStart ("Pith Start Radius (0..1)", Range(0.5, 0.98)) = 0.89
        _RindStart ("Rind Start Radius (0..1)", Range(0.7, 1.0)) = 0.95
        _CoreRadius ("Center Core Radius", Range(0.01, 0.25)) = 0.045
        _SegmentCount ("Citrus Segment Count", Float) = 10.0
        _MembraneWidth ("Segment Membrane Width", Range(0.02, 0.35)) = 0.075
        _EdgeSoftness ("Layer Edge Softness", Range(0.002, 0.08)) = 0.02
        _NoiseFreq ("Organic Edge Noise Freq", Float) = 14.0
        _NoiseAmp ("Organic Edge Noise Amp", Range(0.0, 0.05)) = 0.015
        _Glossiness ("Juicy Wetness Gloss", Range(1, 128)) = 56.0
        _SpecStrength ("Specular Strength", Range(0, 1)) = 0.42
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
                float _CoreRadius;
                float _SegmentCount;
                float _MembraneWidth;
                float _EdgeSoftness;
                float _NoiseFreq;
                float _NoiseAmp;
                float _Glossiness;
                float _SpecStrength;
            CBUFFER_END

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

                return lerp(
                    lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                    lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y),
                    f.z);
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
                float dist = length(IN.origUv2);
                float n = (ValueNoise3D(IN.origUv2 * _NoiseFreq) - 0.5) * 2.0 * _NoiseAmp;
                float d = dist + n;

                half3 fleshCol = SampleTriplanarFlesh(IN.origUv2, IN.normalOS);

                // Citrus radial segments around Y axis (stem-to-blossom axis)
                float radialDist = length(IN.origUv2.xz);
                float angle = atan2(IN.origUv2.z, IN.origUv2.x);
                float segWave = abs(sin(angle * _SegmentCount * 0.5 + n * 3.0));
                // Thin subtle membranes; fade near outer pith so they blend naturally
                float veinMask = (1.0 - smoothstep(0.0, _MembraneWidth, segWave)) * 0.55;

                // Small fibrous center pith core (tapers slightly toward poles)
                float coreMask = (1.0 - smoothstep(_CoreRadius - 0.015, _CoreRadius + 0.02, radialDist + n * 0.5)) * 0.75;

                // Outer pith & rind
                float pithBlend = smoothstep(_PithStart - _EdgeSoftness, _PithStart + _EdgeSoftness, d);
                float rindBlend = smoothstep(_RindStart - _EdgeSoftness, _RindStart + _EdgeSoftness, d);

                float whiteMask = saturate(max(max(veinMask, coreMask), pithBlend));
                half3 albedo = lerp(fleshCol, _PithColor.rgb, whiteMask);
                albedo = lerp(albedo, _RindColor.rgb, rindBlend);

                float3 normalWS = normalize(IN.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                float NdotL = saturate(dot(normalWS, mainLight.direction));
                half3 diffuse = mainLight.color * (NdotL * mainLight.shadowAttenuation);
                half3 ambient = SampleSH(normalWS);

                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float3 halfDir = normalize(mainLight.direction + viewDirWS);
                float spec = pow(saturate(dot(normalWS, halfDir)), _Glossiness) * _SpecStrength;
                float wetMask = 1.0 - whiteMask * 0.75;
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
