Shader "Universal Grass System/Grass"
{
    Properties
    {
        _ClumpColorBlend("_ClumpColorBlend", Range (0, 1)) = 1
         [Header(Albedo)]
        _GrassAlbedo("Grass albedo", 2D) = "white" {}
        _AlbedoScale("Albedo Scale", Float) = 0
        _AlbedoStrength("Albedo Strength", Float) = 0
        [Header(Gloss)]
        _GrassGloss("Grass gloss", 2D) = "white" {}
        [Header(Shape)]
        _TaperAmount ("Taper Amount", Float) = 0
        _CurvedNormalAmount("Curved Normal Amount", Float) = 1
        _p1Offset ("p1Offset", Float) = 1
        _p2Offset ("p2Offset", Float) = 1
        [Header(Animation)]
        _WaveAmplitude("Wave Amplitude", Float) = 1
        _WaveSpeed("Wave Speed", Float) = 1
        _WavePower("Wave Power", Float) = 1
        _SinOffsetRange("Sin OffsetRange", Float) = 1
        _PushTipOscillationForward("_PushTipOscillationForward", Float) = 1
        [Header(Shading)]
        _TipCol ("Tip Color", Color) = (.25, .5, .5, 1)
        _TipColLowerDist("_TipColLowerDist", Float) = 0.8
        _TipColUpperDist("_TipColUpperDist", Float) = 1
        _TopColor ("Top Color", Color) = (.25, .5, .5, 1)
        _BottomColor ("Bottom Color", Color) = (.25, .5, .5, 1)
        [Header(Distance shading)]
        _BlendSurfaceNormalDistLower("Start Distance (Blend Surface Normal)", Float) = 1
        _BlendSurfaceNormalDistUpper("End Distance (Blend Surface Normal)", Float) = 1
    }
    SubShader
    {
        Tags {"RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True"}
        LOD 300
        Cull off

        Pass
        {
            Name "ForwardLit"
            Tags {"LightMode" = "UniversalForward"}

            HLSLPROGRAM
            #pragma prefer_hlslcc gles
            #pragma exclude_renderers d3d11_9x
            #pragma target 2.0

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/AmbientOcclusion.hlsl"
            #include "GrassVertexHelper.hlsl"

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                uint instanceID : SV_InstanceID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
                float2 uv : TEXCOORD3;
                float4 color : COLOR0;
                float3 curvedNorm : TEXCOORD4;
                float3 originalNorm : TEXCOORD5;
                float3 surfaceNorm : TEXCOORD6;
                float4 vertexColor : TEXCOORD7;
                float4 screenPos : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;

                float t;
                float3 worldPos;
                float3 normal;
                float3 curvedNormal;
                float3 surfaceNorm;
                float2 uv;
                VertexGrass(input.vertexID, input.instanceID, t, worldPos, normal, curvedNormal, surfaceNorm, uv);
                

                output.positionWS = worldPos;
                output.positionCS = TransformWorldToHClip(worldPos);
                output.normalWS = TransformWorldToViewDir(normal);
                output.viewDirWS = GetWorldSpaceViewDir(worldPos);
                output.uv = uv;
                output.curvedNorm = curvedNormal;
                output.originalNorm = normal;
                output.surfaceNorm = surfaceNorm;
                output.vertexColor = float4(t, 0, 0, 0);
                output.screenPos = ComputeScreenPos(output.positionCS);

                return output;
            }

            half4 frag(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                // Calculate normal
                float3 n = isFrontFace ? normalize(i.curvedNorm) : -reflect(-normalize(i.curvedNorm), normalize(i.originalNorm));

                float distToCam = distance(i.positionWS, _WorldSpaceCameraPos);
                float surfaceNormalBlendSmoothstep = smoothstep(_BlendSurfaceNormalDistLower, _BlendSurfaceNormalDistUpper, distToCam);
                n = normalize(lerp(n, normalize(i.surfaceNorm), surfaceNormalBlendSmoothstep));

                // Calculate lighting using DirectBRDF
                Light mainLight = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 v = normalize(i.viewDirWS);

                float3 grassAlbedo = saturate(_GrassAlbedo.Sample(sampler_GrassAlbedo, i.uv) + 0.4);

                float bottomColBrightness = lerp(1, _BottomColDistanceBrightness, surfaceNormalBlendSmoothstep);
                float4 grassCol = lerp(_BottomColor * bottomColBrightness, _TopColor, i.vertexColor.r);
                grassCol = lerp(grassCol, _TipCol, smoothstep(_TipColLowerDist, _TipColUpperDist, i.vertexColor.r));

                float3 albedo = grassCol.rgb * grassAlbedo; // Albedo is color * albedo texture

                float gloss = (1 - _GrassGloss.Sample(sampler_GrassGloss, i.uv)) * 0.2;

                half3 GI = SampleSH(n);

                BRDFData brdfData;
                half alpha = 1;
                InitializeBRDFData(albedo, 0, half3(1, 1, 1), gloss, alpha, brdfData);
                float3 directBRDF = DirectBRDF(brdfData, n, mainLight.direction, v) * mainLight.color;

                // Final color calculation
                float3 finalColor = GI * albedo + directBRDF * (mainLight.shadowAttenuation * mainLight.distanceAttenuation);

                float2 screenUV = i.screenPos.xy / i.screenPos.w;
                float ssao = SampleAmbientOcclusion(screenUV);

                float4 col;
                col = float4(finalColor, grassCol.a) * ssao; // Alpha from grassCol

                return half4(col);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags {"LightMode" = "DepthOnly"}

            ColorMask R  
            ZWrite On    // 启用深度写入
            ZTest LEqual

            HLSLPROGRAM
            #pragma prefer_hlslcc gles
            #pragma exclude_renderers d3d11_9x
            #pragma target 2.0

            #pragma multi_compile_instancing

            #pragma vertex vertDepth
            #pragma fragment fragDepth

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "GrassVertexHelper.hlsl"

            struct Attributes
            {
                uint vertexID : SV_VertexID;
                uint instanceID : SV_InstanceID;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vertDepth(Attributes input)
            {
                Varyings output = (Varyings)0;

                float3 worldPos;
                VertexGrassDepth(input.vertexID, input.instanceID, worldPos);

                output.positionCS = TransformWorldToHClip(worldPos);

                return output;
            }

            half4 fragDepth(Varyings i, bool isFrontFace : SV_IsFrontFace) : SV_Target
            {
                return 1;
            }
            ENDHLSL
        }
    }
}