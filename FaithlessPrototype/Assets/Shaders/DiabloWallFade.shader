Shader "Faithless/DiabloWallFade"
{
    Properties
    {
        [MainTexture] _BaseMap("Base Map (Texture)", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (0.30, 0.33, 0.38, 1)

        [Header(Diablo Soft Fade)]
        _FadeCenter("Fade Center (World Space)", Vector) = (0, 0, 0, 0)
        _InnerRadius("Fully Transparent Radius", Range(0, 12)) = 3.4
        _OuterRadius("Fully Solid Radius", Range(0.5, 16)) = 7.0
        _VerticalScale("Vertical Stretch (0 = Clean Full-Height Fade)", Range(0.0, 3.0)) = 0.0
        _MinAlpha("Center Min Alpha (0 = Invisible)", Range(0, 0.5)) = 0.0

        [Header(Shading)]
        _AmbientStrength("Ambient Strength", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ForwardFade"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4  _BaseColor;
                float4 _FadeCenter;
                float  _InnerRadius;
                float  _OuterRadius;
                float  _VerticalScale;
                float  _MinAlpha;
                float  _AmbientStrength;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(input.normalOS);

                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = normInputs.normalWS;
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // Sample texture (supports any future wall texture) and tint
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = tex.rgb * _BaseColor.rgb;

                // Soft URP main directional light + ambient fill so faded edges match opaque walls
                Light mainLight = GetMainLight();
                float3 n = normalize(input.normalWS);
                float ndl = saturate(dot(n, mainLight.direction));
                half3 litColor = albedo * (mainLight.color * ndl + _AmbientStrength);

                // --- Diablo-style smooth radial fade around the camera -> center sightline ---
                float3 center = _FadeCenter.xyz;
                float3 toCam = _WorldSpaceCameraPos - center;
                float camDist = max(length(toCam), 0.0001);
                float3 rayDir = toCam / camDist;

                float3 toFrag = input.positionWS - center;
                float along = dot(toFrag, rayDir);

                // Compute pure horizontal (XZ) distance from the front camera axis so bottom, middle,
                // and top of the wall all fade together cleanly with zero leftover lower strip.
                float2 toCamXZ = normalize(toCam.xz + float2(0.00001, 0.00001));
                float2 toFragXZ = toFrag.xz;
                float alongXZ = dot(toFragXZ, toCamXZ);
                float2 perpXZ = toFragXZ - toCamXZ * alongXZ;
                float vertOffset = toFrag.y * _VerticalScale;
                float radialDist = sqrt(dot(perpXZ, perpXZ) + vertOffset * vertOffset);

                // Smoothly ramp from _MinAlpha at the center to 1.0 at the edges
                float fadeOuter = max(_OuterRadius, _InnerRadius + 0.01);
                float radialMask = smoothstep(_InnerRadius, fadeOuter, radialDist);

                // Smoothly dissolve/solidify as the camera rotates past the wall (zero popping!).
                float sideMask = smoothstep(-0.5, 3.4, alongXZ);
                float finalAlpha = lerp(1.0, lerp(_MinAlpha, 1.0, radialMask), sideMask) * _BaseColor.a * tex.a;

                return half4(litColor, finalAlpha);
            }
            ENDHLSL
        }
    }

    FallBack Off
}

