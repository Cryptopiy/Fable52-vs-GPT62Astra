// Ground scatter (V-07): grass tufts around the view centre, only at close zoom and only on the High preset.
// Nothing is stored per tuft: the vertex shader derives position, size, turn and colour of every instance from
// its number and a grid that is snapped to the ground under the camera, reads the terrain height, and removes
// tufts where no grass grows (beach, rock, steep slopes, water, outside the map). Blades bend in the wind.
Shader "WarStrategy/Scatter"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }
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
            #include "WSCommon.hlsl"

            float4 _ScatterGrid;        // xy = world position of cell (0, 0), z = cell size (m), w = cells per side
            float4 _ScatterFade;        // xy = view centre, z = radius (m), w = overall size factor (fades with the zoom)
            float4 _WSTerrainParams2;   // x = sand height, y = rock slope, z = snow height, w = dry height

            struct Attributes
            {
                float3 positionOS : POSITION;   // one tuft: blades around the origin, y up, about 1 m tall
                float2 uv : TEXCOORD0;          // x = blade number 0..1, y = 0 at the root .. 1 at the tip
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half4 color : TEXCOORD1;        // rgb = albedo, a = height along the blade
                half3 normalWS : TEXCOORD2;
            };

            Varyings vert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;
                float n = _ScatterGrid.w;
                float2 cell = float2(instanceID % (uint)n, instanceID / (uint)n);
                float2 id = floor(_ScatterGrid.xy / _ScatterGrid.z + 0.5) + cell;       // the same world cell keeps the same tuft
                float h1 = WSHash(id), h2 = WSHash(id + 17.3), h3 = WSHash(id * 1.7 + 4.1);
                float2 xz = (id + float2(h1, h2)) * _ScatterGrid.z;

                float ground = WSHeightLod(xz, 0);
                half2 nrm = SAMPLE_TEXTURE2D_LOD(_WSNormalTex, sampler_WSNormalTex, WSHeightUV(xz), 0).rg * 2.0 - 1.0;
                half slope = 1.0 - sqrt(saturate(1.0 - dot(nrm, nrm)));
                half4 nA = WSNoiseTexLod(xz * 0.00091, 0);
                half4 nR = WSNoiseSmooth(xz * 0.00021 + 0.13 + (nA.rg - 0.5) * 0.045);     // bent as in the terrain shader
                half4 nB = WSNoiseTexLod(xz * 0.0067 + 0.37, 0);
                half dry = saturate(smoothstep(-18.0, 18.0, ground - _WSTerrainParams2.w + (nA.g - 0.5) * 44.0) + smoothstep(0.50, 0.78, nA.r) * smoothstep(0.42, 0.66, nR.g) * 0.9);

                // where grass grows: above the beach, on gentle ground, inside the map, thinner on dry land
                float grows = step(_WSTerrainParams2.x + 1.2, ground) * step(slope, _WSTerrainParams2.y - 0.10);
                grows *= step(0.0, xz.x) * step(0.0, xz.y) * step(xz.x, _WSMapParams.x) * step(xz.y, _WSMapParams.x);
                grows *= step(h3, lerp(0.95, 0.5, dry) * saturate(0.35 + nB.g * 1.1));        // thicker in patches
                float fade = saturate((1.0 - distance(xz, _ScatterFade.xy) / _ScatterFade.z) * 3.0);
                float size = grows * fade * _ScatterFade.w * lerp(0.6, 1.5, h2 * h2) * lerp(1.0, 0.8, dry);

                float s, c;
                sincos(h1 * 6.2831853, s, c);
                float3 p = v.positionOS * float3(size, size * lerp(0.7, 1.25, h3), size);
                p.xz = float2(p.x * c - p.z * s, p.x * s + p.z * c);
                // wind: the tips lean and shiver
                float sway = sin(_WSTime * 1.7 + xz.x * 0.21 + xz.y * 0.17) * 0.5 + sin(_WSTime * 3.9 + xz.x * 0.73) * 0.2 + 0.3;
                p.xz += _WSWind.xy * (sway * v.uv.y * v.uv.y * 0.16 * _WSWind.z * size);
                o.positionWS = float3(xz.x, ground, xz.y) + p;
                o.positionCS = TransformWorldToHClip(o.positionWS);

                half3 lush = lerp(half3(0.085, 0.155, 0.040), half3(0.140, 0.230, 0.060), h2);
                half3 dryC = lerp(half3(0.150, 0.150, 0.045), half3(0.270, 0.250, 0.090), h2);
                half3 albedo = lerp(lush, dryC, dry) * (0.82 + 0.3 * nB.r);
                albedo *= lerp(half3(0.84, 0.88, 0.82), half3(1.14, 1.10, 1.02), nA.r);
                albedo *= lerp(0.55, 1.2, v.uv.y);                                      // dark at the root, light at the tip
                o.color = half4(albedo, v.uv.y);
                o.normalWS = normalize(half3(nrm.x + p.x * 0.6, 1.0, nrm.y + p.z * 0.6));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 baked = WSLightMap(i.positionWS.xz);
                half sunVis = WSSunVisibilityBaked(i.positionWS, baked, 1.0);
                half3 N = normalize(i.normalWS);
                half ndl = saturate(dot(N, _MainLightPosition.xyz)) * 0.75 + 0.25;       // soft: blades are thin and light passes through
                half3 col = i.color.rgb * (_MainLightColor.rgb * (ndl * sunVis) + WSAmbient(N) * baked.g * lerp(0.6, 1.0, i.color.a));
                col = WSApplyHaze(col, i.positionWS);
                col = WSApplyFogOfWar(col, i.positionWS.xz);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
