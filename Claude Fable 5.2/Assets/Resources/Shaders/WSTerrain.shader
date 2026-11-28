// Terrain: one flat grid mesh is drawn once per CDLOD node (instanced) and displaced by the height texture.
// Material (V-05): seven procedural ground textures (lush grass, dry grass, earth, sand, rock, snow, forest floor)
// blended by height, slope, noise and the forest map, with height-based transitions between them. Two texture
// scales hide the tiling, detail normals fade with the distance, far away only the macro colours remain.
// Light: sun with realtime shadows near the camera, the baked light map everywhere, cloud shadows, haze, fog of war.
Shader "WarStrategy/Terrain"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "WSCommon.hlsl"

        StructuredBuffer<float4> _Nodes;     // xy = world origin, z = size, w = lod level

        struct Attributes
        {
            float3 positionOS : POSITION;    // xz in 0..1, y = -1 marks a skirt vertex
        };

        float3 NodeVertex(Attributes v, uint instanceID)
        {
            float4 node = _Nodes[instanceID];
            float2 xz = node.xy + v.positionOS.xz * node.z;
            float h = WSHeightLod(xz, 0);
            // Skirts hang below the surface and hide cracks between neighbouring nodes of different detail.
            if (v.positionOS.y < -0.5) h -= node.z * 0.05 + 1.5;
            return float3(xz.x, h, xz.y);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ WS_PERFORMANCE

            #define WS_LAYERS 7
            TEXTURE2D_ARRAY(_WSTerrainAlbedo);  SAMPLER(sampler_WSTerrainAlbedo);    // rgb = colour, a = height
            TEXTURE2D_ARRAY(_WSTerrainNormal);  SAMPLER(sampler_WSTerrainNormal);    // rg = normal, b = roughness, a = occlusion
            float4 _WSTerrainParams;     // x = 1 / near tile (m), y = 1 / far tile, z = detail normal fade distance, w = near texture fade distance
            float4 _WSTerrainParams2;    // x = sand height, y = rock slope, z = snow height, w = dry height

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;
                o.positionWS = NodeVertex(v, instanceID);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 P = i.positionWS;
                float2 xz = P.xz;
                float h = P.y;
                half3 nMacro = WSTerrainNormal(xz);
                half slope = 1.0 - nMacro.y;
                float dist = distance(_WorldSpaceCameraPos, P);
                half4 baked = WSLightMap(xz);

                // noise at three scales: fields of 270 m, patches of 37 m, clumps of 6 m
                half4 nA = WSNoiseTex(xz * 0.00091);
                // regions of 1.2 km: drier or lusher land. The lookup is bent by the finer noise, otherwise the
                // border of a region follows the straight lattice of the noise for hundreds of metres
                half4 nR = WSNoiseSmooth(xz * 0.00021 + 0.13 + (nA.rg - 0.5) * 0.045);
                half4 nB = WSNoiseTex(xz * 0.0067 + 0.37);
                half4 nC = WSNoiseTex(xz * 0.043 + 0.71);

                // ---- where each material lies
                half dry = saturate(smoothstep(-18.0, 18.0, h - _WSTerrainParams2.w + (nA.g - 0.5) * 44.0)
                              + smoothstep(0.50, 0.78, nA.r) * smoothstep(0.42, 0.66, nR.g) * 0.9);
                dry = saturate(dry + (nB.r - 0.5) * dry * (1.0 - dry) * 3.0);
                half forest = smoothstep(0.10, 0.85, baked.b + (nB.g - 0.5) * 0.30) * 0.72;
                half scree = smoothstep(-0.11, -0.02, slope - _WSTerrainParams2.y + (nB.r - 0.5) * 0.10);
                half bare = smoothstep(0.80, 0.94, nB.g * 0.55 + nC.r * 0.45) * smoothstep(0.35, 0.6, nA.g);
                half earth = saturate(scree * 0.85 + bare * 0.55);
                half sand = 1.0 - smoothstep(-1.1, 0.7, h - _WSTerrainParams2.x + (nB.r - 0.5) * 2.4 + (nC.g - 0.5) * 0.6);
                half rock = smoothstep(-0.07, 0.06, slope - _WSTerrainParams2.y + (nB.g - 0.5) * 0.12 + (nC.g - 0.5) * 0.05);
                half snow = smoothstep(-8.0, 9.0, h - _WSTerrainParams2.z + (nA.r - 0.5) * 26.0 + (nB.r - 0.5) * 9.0) * (1.0 - smoothstep(0.30, 0.52, slope));

                // the higher material covers the ones below it: snow, rock, sand, earth, forest floor, dry grass, lush grass
                half w[WS_LAYERS];
                half rest = 1.0;
                w[5] = snow;            rest *= 1.0 - snow;
                w[4] = rock * rest;     rest *= 1.0 - rock;
                w[3] = sand * rest;     rest *= 1.0 - sand;
                w[2] = earth * rest;    rest *= 1.0 - earth;
                w[6] = forest * rest;   rest *= 1.0 - forest;
                w[1] = dry * rest;      rest *= 1.0 - dry;
                w[0] = rest;

                // ---- two texture scales; explicit gradients because the layers are sampled inside branches
                float2 uvN = xz * _WSTerrainParams.x;
                float2 uvF = float2(xz.x * 0.829 - xz.y * 0.559, xz.x * 0.559 + xz.y * 0.829) * _WSTerrainParams.y;
                float2 dxN = ddx(uvN), dyN = ddy(uvN), dxF = ddx(uvF), dyF = ddy(uvF);
                // the far scale is sampled blurred: soft clumps instead of metre-long blades, and from far away
                // only its average colour, so the repetition of the tile cannot show as a grid
                float farBlur = lerp(3.0, 90.0, smoothstep(260.0, 900.0, dist));
                dxF *= farBlur; dyF *= farBlur;
                // The far scale keeps only its fine structure. Whatever is coarser than an eighth of the tile (5 m)
                // would be all that is left of it at mid zoom and repeat as a faint plaid over every meadow, so it
                // is taken out (lowS = how much wider the second, blurred sample of the same texture is) and
                // replaced by the average colour of the material; tones of that size come from the noise below
                float lowS = max(1.0, 0.125 / max(sqrt(max(dot(dxF, dxF), dot(dyF, dyF))), 0.000001));
                half nearW = smoothstep(0.0, 1.0, saturate(1.0 - dist / _WSTerrainParams.w));
                half detailW = saturate(1.0 - dist / _WSTerrainParams.z);
            #ifdef WS_PERFORMANCE
                nearW = 0.0;        // one texture scale only
            #else
                // steep rock is textured from the side, so the pattern does not stretch down the cliff
                half side = saturate((slope - 0.20) * 3.5);
                float2 uvX = P.zy * _WSTerrainParams.x, uvZ = P.xy * _WSTerrainParams.x;
                float2 dxX = ddx(uvX), dyX = ddy(uvX), dxZ = ddx(uvZ), dyZ = ddy(uvZ);
                half sideX = nMacro.x * nMacro.x / max(nMacro.x * nMacro.x + nMacro.z * nMacro.z, 0.0001);
            #endif

                half4 c[WS_LAYERS];
                half top = 0.0;
                int k;
                for (k = 0; k < WS_LAYERS; k++)
                {
                    c[k] = 0.0;
                    if (w[k] > 0.004)
                    {
                        half4 f = SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvF, k, dxF, dyF);
                        half3 fAvg = SAMPLE_TEXTURE2D_ARRAY_LOD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvF, k, 9.0).rgb;
                        if (lowS > 1.0)
                        {
                            half3 fLow = SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvF, k, dxF * lowS, dyF * lowS).rgb;
                            f.rgb = max(f.rgb - fLow + fAvg, 0.0);
                        }
                        else f.rgb = fAvg;
                        half4 col = f;
                    #ifndef WS_PERFORMANCE
                        if (nearW > 0.0)
                        {
                            half4 n = SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvN, k, dxN, dyN);
                            if (k == 4 && side > 0.0)
                            {
                                half4 sx = SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvX, k, dxX, dyX);
                                half4 sz = SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainAlbedo, sampler_WSTerrainAlbedo, uvZ, k, dxZ, dyZ);
                                n = lerp(n, lerp(sz, sx, sideX), side);
                            }
                            // patches of noise keep tinting the close-up texture, so its repetition never shows
                            n.rgb *= 0.76 + 0.48 * (nC.g * 0.6 + nB.r * 0.4);
                            col = lerp(f, n, nearW);
                        }
                    #endif
                        c[k] = col;
                        top = max(top, col.a * saturate(w[k] * 4.0) * 0.6 + w[k]);
                    }
                }
                // height blend: where two materials meet, the one whose surface is higher at this texel wins
                top -= 0.26;
                half3 albedo = 0.0;
                half4 detail = 0.0;
                half total = 0.0;
                for (k = 0; k < WS_LAYERS; k++)
                {
                    half b = w[k] > 0.004 ? max(c[k].a * saturate(w[k] * 4.0) * 0.6 + w[k] - top, 0.0) : 0.0;
                    if (b > 0.0)
                    {
                        albedo += c[k].rgb * b;
                        detail += SAMPLE_TEXTURE2D_ARRAY_GRAD(_WSTerrainNormal, sampler_WSTerrainNormal, uvN, k, dxN, dyN) * b;
                        total += b;
                    }
                }
                total = max(total, 0.0001);
                albedo /= total;
                detail /= total;

                // ---- macro colour: large fields differ a little in brightness and hue (what remains at far zoom)
                albedo *= lerp(half3(0.84, 0.88, 0.82), half3(1.14, 1.10, 1.02), nA.r);
                albedo *= lerp(half3(1.07, 1.00, 0.90), half3(0.94, 1.00, 1.07), nA.g);
                albedo *= 0.93 + 0.14 * nB.r;
                // mottling of 15 m and finer, turned against the lookups above so that no two of them line up
                albedo *= 0.91 + 0.18 * WSNoiseTex(float2(xz.x * 0.342 + xz.y * 0.940, xz.y * 0.342 - xz.x * 0.940) * 0.0113 + 0.21).g;
                // far away single trees are no longer drawn: the forest stays as a dark, soft mass
                half canopy = saturate(baked.b * 1.35) * smoothstep(_WSDecorFade.x, _WSDecorFade.y, dist);
                albedo = lerp(albedo, half3(0.050, 0.098, 0.037) * (0.75 + 0.5 * nC.r), canopy * 0.9);

                half rough = detail.b;
                half occlusion = lerp(1.0, detail.a, detailW);
                half2 dn = (detail.rg * 2.0 - 1.0) * detailW;
                half3 N = normalize(half3(nMacro.x + dn.x * 0.95, nMacro.y, nMacro.z + dn.y * 0.95));

                // ---- shore: damp, dark, glossy sand at the water line; under water the light turns blue-green
                half wet = 1.0 - smoothstep(0.05, _WSLightParams.y, h);
                albedo *= lerp(1.0, 0.56, wet);
                rough = lerp(rough, 0.26, wet * 0.9);
                half under = saturate(-h * 0.45);
                albedo = lerp(albedo, albedo * half3(0.52, 0.80, 0.78), under);
            #ifndef WS_PERFORMANCE
                if (h < 0.4)
                {
                    // caustics: two drifting cell patterns, bright where they meet
                    float2 cu = xz * 0.052;
                    half c1 = WSNoiseTex(cu + _WSTime * float2(0.021, 0.013)).b;
                    half c2 = WSNoiseTex(cu * 1.37 - _WSTime * float2(0.017, 0.019) + 0.4).b;
                    half caustic = pow(saturate(1.0 - abs(c1 - c2) * 2.2), 3.0);
                    albedo *= 1.0 + caustic * 0.55 * saturate(0.4 - h) * exp(h * 0.45);
                }
            #endif

                WSSurface s;
                s.albedo = albedo;
                s.normal = N;
                s.metallic = 0.0;
                s.roughness = rough;
                s.occlusion = baked.g * occlusion;
                s.emission = 0.0;
                half3 col = WSLit(s, P, WSSunVisibilityBaked(P, baked, 1.0));
                col = WSApplyHaze(col, P);
                col = WSApplyFogOfWar(col, xz);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(Attributes v, uint instanceID : SV_InstanceID) : SV_POSITION
            {
                return TransformWorldToHClip(NodeVertex(v, instanceID));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
