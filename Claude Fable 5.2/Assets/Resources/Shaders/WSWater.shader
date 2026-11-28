// Water (V-06): one plane at the global water level. The depth comes from the terrain height texture, so there
// is no dependency on the depth buffer: shallow water is clear and turquoise, deep water dark blue. Three layers
// of scrolling wave normals, a fresnel reflection of the procedural sky, sun glitter, foam lines that roll onto
// the beach, shadows of clouds, hills and ships. Wakes behind ships are drawn by the effect system on top.
Shader "WarStrategy/Water"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ WS_PERFORMANCE
            #include "WSCommon.hlsl"

            TEXTURE2D(_WSWaterNormalTex);  SAMPLER(sampler_WSWaterNormalTex);
            float4 _WSWaterShallow, _WSWaterDeep;
            float4 _WSWaterParams;      // x = clarity (m), y = foam depth (m), z = wave speed, w = unused

            struct Attributes { float3 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half2 Wave(float2 uv) { return SAMPLE_TEXTURE2D(_WSWaterNormalTex, sampler_WSWaterNormalTex, uv).rg * 2.0 - 1.0; }

            half4 frag(Varyings i) : SV_Target
            {
                float3 P = i.positionWS;
                float2 xz = P.xz;
                float size = _WSMapParams.x;
                // Outside the map there is only open, deep sea.
                float2 inside = clamp(xz, 0.0, size);
                float outside = distance(xz, inside);
                float depth = outside > 0.0 ? 40.0 : -SAMPLE_TEXTURE2D(_WSHeightTex, sampler_WSHeightTex, WSHeightUV(xz)).r;
                clip(depth + 0.12);

                float t = _WSTime * _WSWaterParams.z;
                float dist = distance(_WorldSpaceCameraPos, P);
                float3 V = (_WorldSpaceCameraPos - P) / max(dist, 0.001);

                // ---- waves: ripples, chop and a long swell moving in different directions; calmer in the shallows
                half calm = lerp(0.35, 1.0, saturate(depth * 0.35));
                half2 w1 = Wave(xz * 0.071 + t * float2(0.031, 0.017));
                half2 w2 = Wave(xz * 0.027 + t * float2(-0.014, 0.021) + 0.37);
                half2 w3 = Wave(xz * 0.0093 + t * float2(0.006, -0.008) + 0.11);
                half2 slopeXZ = (w1 * 0.50 + w2 * 0.85 + w3 * 1.0) * calm;
                // far away one pixel covers many waves: flatten them, or the highlights would only flicker
                half flatten = 1.0 / (1.0 + dist * 0.0009);
                half3 N = normalize(half3(slopeXZ.x * 0.42 * flatten, 1.0, slopeXZ.y * 0.42 * flatten));
                half crest = saturate(dot(slopeXZ, half2(0.6, 0.4)) * 0.5 + 0.5);

                // ---- body colour: light is absorbed with the depth, red first
                half k = 1.0 - exp(-depth / _WSWaterParams.x);
                half3 body = lerp(_WSWaterShallow.rgb, _WSWaterDeep.rgb, saturate(k * k * 1.15));
                body *= 0.86 + 0.28 * crest;

                half4 baked = outside > 0.0 ? half4(1.0, 1.0, 0.0, 0.0) : WSLightMap(xz);
                half sunVis = WSSunVisibilityBaked(P, baked, 0.0);
                half3 L = _MainLightPosition.xyz;
                half ndl = saturate(dot(N, L));
                half3 col = body * (_MainLightColor.rgb * (ndl * sunVis * 0.55) + WSAmbient(N) * 1.1);

                // ---- reflection of the sky and the sun
                half ndv = saturate(dot(N, V));
                half fresnel = 0.02 + 0.98 * pow(1.0 - ndv, 5.0);
                half3 R = reflect(-V, N);
                R.y = abs(R.y);
            #ifdef WS_PERFORMANCE
                half3 sky = lerp(_WSSkyHorizon.rgb, _WSSkyZenith.rgb, pow(saturate(R.y), 0.52));
            #else
                half3 sky = WSSkyColor(R, 0.0);
            #endif
                col = lerp(col, sky, fresnel * 0.9);
                half3 H = normalize(L + V);
                half ndh = saturate(dot(N, H));
                half rough = 0.085 + 0.22 * (1.0 - flatten);
                half a2 = rough * rough * rough * rough;
                half dTerm = ndh * ndh * (a2 - 1.0) + 1.0;
                half spec = min(a2 / (dTerm * dTerm) * 0.016, 4.5);
                col += _MainLightColor.rgb * (spec * sunVis * ndl);

                // ---- foam: a line at the water's edge and bands that roll towards the beach
                half foamZone = saturate(1.0 - depth / _WSWaterParams.y);
                half2 fn = WSNoiseTex(xz * 0.021 + t * float2(0.004, 0.003)).rg;
                half bands = sin(depth * 5.2 + t * 1.25 + fn.x * 7.0) * 0.5 + 0.5;
                half lace = WSNoiseTex(xz * 0.13 + fn * 0.25 + t * float2(0.011, -0.007)).b;
                half foam = smoothstep(0.58, 0.95, bands * (0.55 + 0.75 * lace)) * foamZone * foamZone;
                foam = saturate(foam + smoothstep(0.22, 0.0, depth) * (0.55 + 0.45 * lace));
                foam *= 0.88;
                half3 foamCol = half3(0.86, 0.90, 0.92) * (_MainLightColor.rgb * (sunVis * 0.55) + WSAmbient(half3(0.0, 1.0, 0.0)) * 1.3);
                col = lerp(col, foamCol, foam);

                // clear at the shore, opaque in the deep; reflections and foam are always visible
                half alpha = saturate(max(k * 1.25 + 0.10, max(fresnel, foam)));
                alpha *= saturate((depth + 0.12) * 9.0);

                // The map edge is a visible limit: beyond it the sea is darker, with a thin bright line on the border.
                half beyond = step(0.001, outside);
                col = lerp(col, col * 0.50, saturate(outside * 0.004 + beyond * 0.30));
                col = lerp(col, half3(0.62, 0.78, 0.95), smoothstep(10.0, 0.0, abs(outside - 4.0)) * beyond * 0.22);

                col = WSApplyHaze(col, P);
                if (outside <= 0.0) col = WSApplyFogOfWar(col, xz);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
