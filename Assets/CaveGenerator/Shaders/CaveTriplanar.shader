Shader "CaveGenerator/CaveTriplanar"
{
    Properties
    {
        _BaseColor("Color", Color) = (0.24, 0.20, 0.17, 1)
        _BaseMap("Albedo", 2D) = "white" {}
        _Metallic("Metallic", Range(0, 1)) = 0.02
        _Smoothness("Smoothness", Range(0, 1)) = 0.18
        _TriplanarScale("Triplanar Scale", Float) = 0.22
        _NormalStrength("Normal Strength", Range(0, 2)) = 0.85
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _BaseMap_ST;
                float _Metallic;
                float _Smoothness;
                float _TriplanarScale;
                float _NormalStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            struct ClusterLightInput
            {
                float3 positionWS;
                float2 normalizedScreenSpaceUV;
            };

            float Hash3(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = Hash3(i);
                float n100 = Hash3(i + float3(1, 0, 0));
                float n010 = Hash3(i + float3(0, 1, 0));
                float n110 = Hash3(i + float3(1, 1, 0));
                float n001 = Hash3(i + float3(0, 0, 1));
                float n101 = Hash3(i + float3(1, 0, 1));
                float n011 = Hash3(i + float3(0, 1, 1));
                float n111 = Hash3(i + float3(1, 1, 1));
                float nx0 = lerp(n000, n100, f.x);
                float nx1 = lerp(n010, n110, f.x);
                float nx2 = lerp(n001, n101, f.x);
                float nx3 = lerp(n011, n111, f.x);
                return lerp(lerp(nx0, nx1, f.y), lerp(nx2, nx3, f.y), f.z);
            }

            float Fbm(float3 p)
            {
                float value = 0.0;
                float amplitude = 0.5;
                [unroll]
                for (int octave = 0; octave < 4; octave++)
                {
                    value += amplitude * Noise3(p);
                    p = p * 2.03 + 19.7;
                    amplitude *= 0.5;
                }
                return value;
            }

            float3 TriplanarAlbedo(float3 positionWS, float3 normalWS, float3 tint)
            {
                float3 weight = abs(normalize(normalWS));
                weight = pow(weight, 4.0);
                weight /= max(weight.x + weight.y + weight.z, 1e-4);
                float scale = max(_TriplanarScale, 0.001);
                float3 x = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, positionWS.zy * scale * _BaseMap_ST.xy + _BaseMap_ST.zw).rgb;
                float3 y = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, positionWS.xz * scale * _BaseMap_ST.xy + _BaseMap_ST.zw).rgb;
                float3 z = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, positionWS.xy * scale * _BaseMap_ST.xy + _BaseMap_ST.zw).rgb;
                return (x * weight.x + y * weight.y + z * weight.z) * tint;
            }

            float3 Shade(Light light, float3 normalWS, float3 viewDir, float3 albedo, float metallic, float smoothness)
            {
                float3 halfDir = normalize(light.direction + viewDir);
                float ndotl = saturate(dot(normalWS, light.direction));
                float ndoth = saturate(dot(normalWS, halfDir));
                float3 diffuse = albedo * (1.0 - metallic);
                float3 specColor = lerp(float3(0.04, 0.04, 0.04), albedo, metallic);
                float specPower = exp2(10.0 * smoothness + 1.0);
                float spec = pow(ndoth, specPower) * smoothness;
                float atten = light.distanceAttenuation * light.shadowAttenuation;
                return (diffuse + specColor * spec * 2.0) * light.color * atten * ndotl;
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 geometric = normalize(input.normalWS);
                float scale = max(_TriplanarScale, 0.001);
                float3 samplePos = input.positionWS * scale;
                float height = Fbm(samplePos);
                float eps = 0.12;
                float hx = Fbm((input.positionWS + float3(eps, 0, 0)) * scale);
                float hy = Fbm((input.positionWS + float3(0, eps, 0)) * scale);
                float hz = Fbm((input.positionWS + float3(0, 0, eps)) * scale);
                float3 normalWS = normalize(geometric + float3(height - hx, height - hy, height - hz) * _NormalStrength);

                float3 rock = lerp(float3(0.16, 0.13, 0.11), float3(0.46, 0.39, 0.32), height);
                float3 albedo = TriplanarAlbedo(input.positionWS, normalWS, _BaseColor.rgb * rock * 1.7);
                float smoothness = saturate(_Smoothness * lerp(0.8, 1.2, height));
                float metallic = saturate(_Metallic);

                float3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float3 color = SampleSHVertex(normalWS) * albedo;
                color += Shade(mainLight, normalWS, viewDir, albedo, metallic, smoothness);

                #if defined(_ADDITIONAL_LIGHTS)
                ClusterLightInput inputData;
                inputData.positionWS = input.positionWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint lightsCount = (uint)GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(lightsCount)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS);
                    color += Shade(light, normalWS, viewDir, albedo, metallic, smoothness);
                LIGHT_LOOP_END
                #endif

                color = MixFog(color, input.fogFactor);
                return half4(color, 1);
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
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings ShadowVert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings DepthVert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
