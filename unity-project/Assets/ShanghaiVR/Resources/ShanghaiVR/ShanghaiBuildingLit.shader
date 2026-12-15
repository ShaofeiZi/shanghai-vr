Shader "ShanghaiVR/BuildingLit"
{
    Properties
    {
        [MainTexture] baseColorTexture ("Base Map", 2D) = "white" {}
        [MainColor] baseColorFactor ("Base Color", Color) = (1,1,1,1)
        [Normal] normalTexture ("Normal Map", 2D) = "bump" {}
        normalScale ("Normal Scale", Float) = 1.0
        metallicRoughnessTexture ("ORM Map", 2D) = "white" {}
        metallicFactor ("Metallic", Range(0,1)) = 0.0
        roughnessFactor ("Roughness", Range(0,1)) = 0.85
        occlusionTexture ("Occlusion Map", 2D) = "white" {}
        occlusionTexture_strength ("Occlusion Strength", Range(0,1)) = 1.0
        _MacroStrength ("Macro Weathering Strength", Range(0,1)) = 0.42
        _DampHeight ("Ground Rising Damp Height", Float) = 1.45
        _RainStreaks ("Vertical Rain Streak Strength", Range(0,1)) = 0.28
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(baseColorTexture);
        SAMPLER(samplerbaseColorTexture);
        TEXTURE2D(normalTexture);
        SAMPLER(samplernormalTexture);
        TEXTURE2D(metallicRoughnessTexture);
        SAMPLER(samplermetallicRoughnessTexture);
        TEXTURE2D(occlusionTexture);
        SAMPLER(samplerocclusionTexture);

        // Kept identical in every pass by HLSLINCLUDE for SRP Batcher compatibility.
        CBUFFER_START(UnityPerMaterial)
            float4 baseColorTexture_ST;
            float4 normalTexture_ST;
            float4 metallicRoughnessTexture_ST;
            float4 occlusionTexture_ST;
            half4 baseColorFactor;
            half normalScale;
            half metallicFactor;
            half roughnessFactor;
            half occlusionTexture_strength;
            half _MacroStrength;
            float _DampHeight;
            half _RainStreaks;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend Off
            ZWrite On
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BuildingLitVert
            #pragma fragment BuildingLitFrag

            #pragma shader_feature_local_fragment _OCCLUSION

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float2 staticLightmapUV : TEXCOORD1;
                float2 dynamicLightmapUV : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    half4 fogFactorAndVertexLight : TEXCOORD4;
                #else
                    half fogFactor : TEXCOORD4;
                #endif
                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    float4 shadowCoord : TEXCOORD5;
                #endif
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 6);
                #ifdef DYNAMICLIGHTMAP_ON
                    float2 dynamicLightmapUV : TEXCOORD7;
                #endif
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Sin-free, floating-point hash: stable on Metal and mobile Vulkan.
            float ShanghaiHash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            // Smooth 3D value noise. World-space input makes adjacent meshes continuous.
            float MacroNoise(float3 p)
            {
                float3 cell = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = ShanghaiHash31(cell + float3(0.0, 0.0, 0.0));
                float n100 = ShanghaiHash31(cell + float3(1.0, 0.0, 0.0));
                float n010 = ShanghaiHash31(cell + float3(0.0, 1.0, 0.0));
                float n110 = ShanghaiHash31(cell + float3(1.0, 1.0, 0.0));
                float n001 = ShanghaiHash31(cell + float3(0.0, 0.0, 1.0));
                float n101 = ShanghaiHash31(cell + float3(1.0, 0.0, 1.0));
                float n011 = ShanghaiHash31(cell + float3(0.0, 1.0, 1.0));
                float n111 = ShanghaiHash31(cell + float3(1.0, 1.0, 1.0));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                return lerp(lerp(nx00, nx10, f.y), lerp(nx01, nx11, f.y), f.z);
            }

            float MacroNoise2D(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n00 = ShanghaiHash31(float3(cell, 0.0));
                float n10 = ShanghaiHash31(float3(cell + float2(1.0, 0.0), 0.0));
                float n01 = ShanghaiHash31(float3(cell + float2(0.0, 1.0), 0.0));
                float n11 = ShanghaiHash31(float3(cell + float2(1.0, 1.0), 0.0));
                return lerp(lerp(n00, n10, f.x), lerp(n01, n11, f.x), f.y);
            }

            Varyings BuildingLitVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normalInput = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                output.positionWS = vertexInput.positionWS;
                output.positionCS = vertexInput.positionCS;
                output.uv = input.uv;
                output.normalWS = normalInput.normalWS;
                output.tangentWS = half4(normalInput.tangentWS.xyz,
                    input.tangentOS.w * GetOddNegativeScale());

                OUTPUT_LIGHTMAP_UV(input.staticLightmapUV, unity_LightmapST, output.staticLightmapUV);
                #ifdef DYNAMICLIGHTMAP_ON
                    output.dynamicLightmapUV = input.dynamicLightmapUV.xy * unity_DynamicLightmapST.xy
                        + unity_DynamicLightmapST.zw;
                #endif
                OUTPUT_SH(output.normalWS.xyz, output.vertexSH);

                half3 vertexLight = VertexLighting(vertexInput.positionWS, normalInput.normalWS);
                half fogFactor = 0;
                #if !defined(_FOG_FRAGMENT)
                    fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
                #endif
                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    output.fogFactorAndVertexLight = half4(fogFactor, vertexLight);
                #else
                    output.fogFactor = fogFactor;
                #endif

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    output.shadowCoord = GetShadowCoord(vertexInput);
                #endif
                return output;
            }

            half4 BuildingLitFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 baseUV = TRANSFORM_TEX(input.uv, baseColorTexture);
                float2 normalUV = TRANSFORM_TEX(input.uv, normalTexture);
                float2 ormUV = TRANSFORM_TEX(input.uv, metallicRoughnessTexture);
                float2 occlusionUV = TRANSFORM_TEX(input.uv, occlusionTexture);

                half4 baseSample = SAMPLE_TEXTURE2D(baseColorTexture, samplerbaseColorTexture, baseUV);
                half3 albedo = baseSample.rgb * baseColorFactor.rgb;
                half alpha = baseSample.a * baseColorFactor.a;

                // glTF ORM packing: R = occlusion, G = roughness, B = metallic.
                half4 orm = SAMPLE_TEXTURE2D(metallicRoughnessTexture,
                    samplermetallicRoughnessTexture, ormUV);
                half roughness = saturate(orm.g * roughnessFactor);
                half metallic = saturate(orm.b * metallicFactor);
                half occlusion = orm.r;
                #if defined(_OCCLUSION)
                    half occlusionMap = SAMPLE_TEXTURE2D(occlusionTexture,
                        samplerocclusionTexture, occlusionUV).r;
                    occlusion = lerp(1.0h, occlusionMap, saturate(occlusionTexture_strength));
                #endif

                half4 packedNormal = SAMPLE_TEXTURE2D(normalTexture, samplernormalTexture, normalUV);
                half3 normalTS = UnpackNormalScale(packedNormal, normalScale);
                float sgn = input.tangentWS.w;
                float3 bitangent = sgn * cross(input.normalWS.xyz, input.tangentWS.xyz);
                half3x3 tangentToWorld = half3x3(input.tangentWS.xyz, bitangent.xyz, input.normalWS.xyz);
                half3 normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
                half3 geometricNormalWS = NormalizeNormalPerPixel(input.normalWS);

                float3 worldPos = input.positionWS;

                // Two uncorrelated octaves break 2 m texture repetition over 3-8 m patches.
                float macroCoarse = MacroNoise(worldPos * 0.14);
                float macroDetail = MacroNoise(worldPos * 0.42 + float3(17.13, 3.71, 9.47));
                float macro = macroCoarse * 0.68 + macroDetail * 0.32;
                float macroStrength = saturate(_MacroStrength);

                // At strength 1 the tonal range is +/-16%; the default remains restrained.
                float macroBrightness = 1.0 + (macro * 2.0 - 1.0) * 0.16 * macroStrength;
                half3 warmCoolGrime = lerp(half3(0.975h, 0.990h, 1.015h),
                    half3(1.025h, 1.000h, 0.965h), macro);
                albedo *= macroBrightness;
                albedo *= lerp(half3(1.0h, 1.0h, 1.0h), warmCoolGrime, macroStrength);

                // Sparse height-modulated soot adds depth without a global darkening wash.
                float upperWall = smoothstep(1.5, 12.0, worldPos.y);
                float heightGrime = (macroDetail - 0.5) * 0.08 * upperWall * macroStrength;
                albedo *= 1.0 - heightGrime;

                // Long vertical streaks: high horizontal frequency, very low Y frequency.
                float streakNoise = MacroNoise2D(float2((worldPos.x + worldPos.z) * 1.75,
                    worldPos.y * 0.075));
                float streak = smoothstep(0.50, 0.82, streakNoise);
                float verticalSurface = 1.0 - abs(geometricNormalWS.y);
                verticalSurface *= verticalSurface;
                float rainStreak = streak * verticalSurface * saturate(_RainStreaks);
                albedo *= 1.0 - rainStreak * 0.30;

                // Rising damp and splash: -22% albedo and -0.12 roughness at ground level.
                float dampHeight = max(_DampHeight, 0.001);
                float unevenHeight = worldPos.y + (macroDetail - 0.5) * 0.20;
                float damp = 1.0 - smoothstep(0.0, dampHeight, unevenHeight);
                albedo *= 1.0 - 0.22 * damp;
                roughness = saturate(roughness - 0.12 * damp);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.tangentToWorld = tangentToWorld;

                #if defined(REQUIRES_VERTEX_SHADOW_COORD_INTERPOLATOR)
                    inputData.shadowCoord = input.shadowCoord;
                #elif defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                    inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                #else
                    inputData.shadowCoord = float4(0.0, 0.0, 0.0, 0.0);
                #endif

                #ifdef _ADDITIONAL_LIGHTS_VERTEX
                    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0),
                        input.fogFactorAndVertexLight.x);
                    inputData.vertexLighting = input.fogFactorAndVertexLight.yzw;
                #else
                    inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0),
                        input.fogFactor);
                #endif

                #if defined(DYNAMICLIGHTMAP_ON)
                    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV,
                        input.dynamicLightmapUV, input.vertexSH, inputData.normalWS);
                #else
                    inputData.bakedGI = SAMPLE_GI(input.staticLightmapUV,
                        input.vertexSH, inputData.normalWS);
                #endif
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = SAMPLE_SHADOWMASK(input.staticLightmapUV);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.specular = half3(0.0h, 0.0h, 0.0h);
                surfaceData.metallic = metallic;
                surfaceData.smoothness = 1.0h - roughness;
                surfaceData.normalTS = normalTS;
                surfaceData.emission = half3(0.0h, 0.0h, 0.0h);
                surfaceData.occlusion = saturate(occlusion);
                surfaceData.alpha = alpha;
                surfaceData.clearCoatMask = 0.0h;
                surfaceData.clearCoatSmoothness = 0.0h;

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1.0h;
                return color;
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
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BuildingShadowVert
            #pragma fragment BuildingShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BuildingShadowVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                output.positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS,
                    normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    output.positionCS.z = min(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    output.positionCS.z = max(output.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return output;
            }

            half4 BuildingShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return 0.0h;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ZTest LEqual
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex BuildingDepthVert
            #pragma fragment BuildingDepthFrag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BuildingDepthVert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half BuildingDepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
