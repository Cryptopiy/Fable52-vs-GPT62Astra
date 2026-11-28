#ifndef WS_COMMON_INCLUDED
#define WS_COMMON_INCLUDED

// Shared by all War Strategy shaders: map-wide textures, the sky, the haze, cloud shadows, the fog of war and
// the lighting model. Art direction: a warm low sun against a cool sky fill ("miniatures in golden-hour light").
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

TEXTURE2D(_WSFogTex);      SAMPLER(sampler_WSFogTex);       // R = visible now, G = explored, both blurred (0..1)
TEXTURE2D(_WSFogPrevTex);  SAMPLER(sampler_WSFogPrevTex);   // previous update, blended for smooth transitions
TEXTURE2D(_WSHeightTex);   SAMPLER(sampler_WSHeightTex);    // R: terrain height in metres at nav-cell corners
TEXTURE2D(_WSNormalTex);   SAMPLER(sampler_WSNormalTex);    // RG: x and z of the terrain normal
TEXTURE2D(_WSLightTex);    SAMPLER(sampler_WSLightTex);     // R: baked sun visibility, G: ambient occlusion, B: forest density, A: forest shadow
TEXTURE2D(_WSNoiseTex);    SAMPLER(sampler_WSNoiseTex);     // tileable noise: R, G = fbm, B = cells, A = grain

float4 _WSMapParams;       // x = map size (m), y = 1 / map size, z = fog blend 0..1, w = fog strength (1 = on, 0 = revealed)
float4 _WSHeightParams;    // x = uv scale per metre, y = uv offset (half texel), z = texel size in uv, w = cell size (m)
float4 _WSAmbientSky, _WSAmbientHorizon, _WSAmbientGround;
float4 _WSSkyZenith, _WSSkyHorizon, _WSSkyGround;
float4 _WSHazeColor, _WSHazeSunColor;
float4 _WSHazeParams;      // x = density at sea level, y = 1 / scale height, z = sun scatter, w = maximum
float4 _WSCloudParams;     // x = uv per metre, y = drift (uv per second), z = coverage threshold, w = shadow strength
float4 _WSFogLook;         // x = explored light, y = explored desaturation, z = edge noise (m), w = unused
float4 _WSWind;            // xy = direction, z = strength
float4 _WSDecorFade;       // x, y = distance range in which drawn trees give way to the far forest shading
float4 _WSLightParams;     // x = strength of the baked forest shadow, y = wetness of the shore (height in m), z, w = unused
float _WSTime;

// Colours in code and meshes are authored as display (sRGB) colours; the project renders in linear space.
half3 WSToLinear(half3 c)
{
    return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878);
}

float WSHash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

// Cheap value noise for the few places that cannot use the noise texture.
float WSNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = WSHash(i), b = WSHash(i + float2(1, 0)), c = WSHash(i + float2(0, 1)), d = WSHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

half4 WSNoiseTex(float2 uv) { return SAMPLE_TEXTURE2D(_WSNoiseTex, sampler_WSNoiseTex, uv); }
half4 WSNoiseTexLod(float2 uv, float lod) { return SAMPLE_TEXTURE2D_LOD(_WSNoiseTex, sampler_WSNoiseTex, uv, lod); }

// Magnified lookups (one texel covers many metres): smooth interpolation between the texels instead of the
// linear one, which would show the texel grid as soon as a threshold is applied.
half4 WSNoiseSmooth(float2 uv)
{
    float2 t = uv * 256.0 - 0.5, i = floor(t), f = t - i;
    f = f * f * (3.0 - 2.0 * f);
    return SAMPLE_TEXTURE2D_LOD(_WSNoiseTex, sampler_WSNoiseTex, (i + f + 0.5) / 256.0, 0);
}

// ---------------------------------------------------------------------------------------------- terrain data

float2 WSHeightUV(float2 xz) { return xz * _WSHeightParams.x + _WSHeightParams.y; }

float WSHeightLod(float2 xz, float lod)
{
    return SAMPLE_TEXTURE2D_LOD(_WSHeightTex, sampler_WSHeightTex, WSHeightUV(xz), lod).r;
}

half3 WSTerrainNormal(float2 xz)
{
    half2 n = SAMPLE_TEXTURE2D(_WSNormalTex, sampler_WSNormalTex, WSHeightUV(xz)).rg * 2.0 - 1.0;
    return half3(n.x, sqrt(saturate(1.0 - dot(n, n))), n.y);
}

// Baked light of the map: x = sun visibility behind hills, y = ambient occlusion, z = forest density, w = forest shadow.
half4 WSLightMap(float2 xz)
{
    return SAMPLE_TEXTURE2D_LOD(_WSLightTex, sampler_WSLightTex, xz * _WSMapParams.y, 0);
}

// ---------------------------------------------------------------------------------------------- clouds and sky

half WSCloudCover(float2 xz)
{
    float2 uv = xz * _WSCloudParams.x + _WSTime * _WSCloudParams.y * _WSWind.xy;
    // a slow, large warp bends the lattice of the noise, so the cloud edges are never straight
    uv += (WSNoiseTexLod(uv * 0.31 + 0.5, 0).gr - 0.5) * 0.55;
    uv = float2(uv.x * 0.857 - uv.y * 0.515, uv.x * 0.515 + uv.y * 0.857);
    half a = WSNoiseTexLod(uv, 0).r;
    half b = WSNoiseTexLod(uv * 2.9 + 0.37, 0).g;
    return smoothstep(_WSCloudParams.z, _WSCloudParams.z + 0.24, a * 0.68 + b * 0.32);
}

// Drifting cloud shadows: 1 = full sun.
half WSCloudShadow(float2 xz)
{
    return 1.0 - WSCloudCover(xz) * _WSCloudParams.w;
}

// The procedural sky: gradient, warm glow around the sun, the sun disc and a layer of drifting clouds.
half3 WSSkyColor(float3 dir, half sunDisc)
{
    half up = dir.y;
    half3 col = up >= 0.0 ? lerp(_WSSkyHorizon.rgb, _WSSkyZenith.rgb, pow(saturate(up), 0.52))
                          : lerp(_WSSkyHorizon.rgb, _WSSkyGround.rgb, saturate(-up * 5.0));
    half s = saturate(dot(dir, _MainLightPosition.xyz));
    col += _WSHazeSunColor.rgb * (pow(s, 6.0) * 0.30 + pow(s, 48.0) * 0.45);
    col += _MainLightColor.rgb * sunDisc * (smoothstep(0.9993, 0.9997, s) * 5.0);
    if (up > 0.015)
    {
        float2 uv = dir.xz / (up + 0.10) * 0.085 + _WSTime * 0.0035 * _WSWind.xy;
        half d = WSNoiseTexLod(uv, 0).r * 0.62 + WSNoiseTexLod(uv * 3.1 + 0.19, 0).g * 0.38;
        half cover = smoothstep(0.50, 0.78, d) * saturate(up * 7.0);
        half lit = saturate(d * 1.6 - 0.62 + s * 0.35);
        half3 cloud = lerp(_WSSkyHorizon.rgb * 0.72, half3(1.0, 0.96, 0.90) * 1.25, lit);
        col = lerp(col, cloud, cover * 0.92);
    }
    return col;
}

// Aerial perspective: exponential haze that thins out with height (analytic integral along the view ray), so a
// camera high above the map looks down through a veil of air while a low camera sees distant ground fade.
half3 WSApplyHaze(half3 col, float3 positionWS)
{
    float3 v = positionWS - _WorldSpaceCameraPos;
    float d = length(v);
    float b = _WSHazeParams.y;
    float t = b * v.y;
    float integral = exp(-b * max(_WorldSpaceCameraPos.y, 0.0)) * (abs(t) > 0.001 ? (1.0 - exp(-t)) / t : 1.0);
    half amount = min(1.0 - exp(-_WSHazeParams.x * d * integral), _WSHazeParams.w);
    half s = pow(saturate(dot(v / max(d, 0.001), _MainLightPosition.xyz)), 5.0);
    half3 haze = lerp(_WSHazeColor.rgb, _WSHazeSunColor.rgb, s * _WSHazeParams.z);
    return lerp(col, haze, amount);
}

// ---------------------------------------------------------------------------------------------- fog of war

// x = visible now, y = explored (0..1, soft). The lookup is pushed around by drifting noise: wispy, moving edges.
half2 WSFogSample(float2 xz)
{
    float2 n = WSNoiseTexLod(xz * 0.0031 + _WSTime * float2(0.013, 0.008), 0).rg - 0.5;
    float2 uv = (xz + n * _WSFogLook.z) * _WSMapParams.y;
    half2 a = SAMPLE_TEXTURE2D_LOD(_WSFogPrevTex, sampler_WSFogPrevTex, uv, 0).rg;
    half2 b = SAMPLE_TEXTURE2D_LOD(_WSFogTex, sampler_WSFogTex, uv, 0).rg;
    half2 f = smoothstep(0.28, 0.72, lerp(a, b, _WSMapParams.z));
    return lerp(half2(1.0, 1.0), f, _WSMapParams.w);
}

// Light factor for objects (0 = unexplored, dim = explored, 1 = visible).
half WSFog(float2 xz)
{
    half2 f = WSFogSample(xz);
    return f.y * lerp(_WSFogLook.x, 1.0, f.x);
}

// Fog-of-war look for surfaces: visible = full colour; explored = dimmed, desaturated and slightly cool;
// unexplored = black with a barely visible slow cloud structure.
half3 WSApplyFogOfWar(half3 col, float2 xz)
{
    half2 f = WSFogSample(xz);
    half grey = dot(col, half3(0.30, 0.59, 0.11));
    half3 explored = lerp(col, half3(grey, grey, grey) * half3(0.86, 0.96, 1.12), _WSFogLook.y) * _WSFogLook.x;
    half mist = WSNoiseTexLod(xz * 0.0011 + _WSTime * float2(0.006, -0.004), 0).r;
    half3 unexplored = half3(0.0022, 0.0030, 0.0050) * (0.35 + 1.3 * mist) * _WSMapParams.w;
    explored += unexplored * 2.0;
    return lerp(unexplored, lerp(explored, col, f.x), f.y);
}

// The same look for objects, from fog values sampled once per object (x = visible, y = explored).
half3 WSFogOfWarColor(half3 col, half2 f)
{
    half grey = dot(col, half3(0.30, 0.59, 0.11));
    half3 explored = lerp(col, half3(grey, grey, grey) * half3(0.86, 0.96, 1.12), _WSFogLook.y) * _WSFogLook.x;
    return lerp(explored, col, f.x) * f.y;
}

// ---------------------------------------------------------------------------------------------- lighting

struct WSSurface
{
    half3 albedo;
    half3 normal;
    half metallic;
    half roughness;
    half occlusion;
    half3 emission;
};

half3 WSAmbient(half3 n)
{
    return n.y >= 0.0 ? lerp(_WSAmbientHorizon.rgb, _WSAmbientSky.rgb, n.y) : lerp(_WSAmbientHorizon.rgb, _WSAmbientGround.rgb, -n.y);
}

// Sun visibility at a point: realtime shadows near the camera, the baked terrain light everywhere, cloud shadows.
// The baked forest shadow takes over where the realtime shadows of the trees end (`forest` scales it: 0 for the
// trees themselves, 1 for the ground and everything standing on it).
half WSSunVisibilityBaked(float3 positionWS, half4 baked, half forest)
{
#if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE)
    half fade = GetMainLightShadowFade(positionWS);
    half shadow = lerp(MainLightRealtimeShadow(TransformWorldToShadowCoord(positionWS)), half(1.0), fade);
#else
    half fade = 1.0, shadow = 1.0;
#endif
    half forestShadow = 1.0 - baked.a * lerp(0.4, 1.0, fade) * _WSLightParams.x * forest;
    half clouds = positionWS.y > 3000.0 ? 1.0 : WSCloudShadow(positionWS.xz);       // the portrait studio is above the clouds
    return shadow * baked.r * forestShadow * clouds;
}

half WSSunVisibility(float3 positionWS, out half bakedOcclusion)
{
    half4 baked = WSLightMap(positionWS.xz);
    bakedOcclusion = baked.g;
    return WSSunVisibilityBaked(positionWS, baked, 1.0);
}

// Physically based shading with one sun, a three-colour ambient and the procedural sky as reflection.
half3 WSLit(WSSurface s, float3 positionWS, half sunVisibility)
{
    half3 N = s.normal;
    half3 V = normalize(_WorldSpaceCameraPos - positionWS);
    half3 L = _MainLightPosition.xyz;
    half3 H = normalize(L + V);
    half ndl = saturate(dot(N, L)), ndv = saturate(dot(N, V)) + 0.0001, ndh = saturate(dot(N, H)), vdh = saturate(dot(V, H));
    half rough = clamp(s.roughness, 0.06, 1.0);
    half a = rough * rough, a2 = a * a;
    half dTerm = ndh * ndh * (a2 - 1.0) + 1.0;
    half D = a2 / (dTerm * dTerm);
    half k = (rough + 1.0) * (rough + 1.0) * 0.125;
    half G = (ndl / (ndl * (1.0 - k) + k)) * (ndv / (ndv * (1.0 - k) + k));
    half3 F0 = lerp(half3(0.04, 0.04, 0.04), s.albedo, s.metallic);
    half3 F = F0 + (1.0 - F0) * pow(1.0 - vdh, 5.0);
    half3 specular = min(D * G * F / (4.0 * ndl * ndv + 0.001), half3(12.0, 12.0, 12.0));
    half3 diffuse = s.albedo * (1.0 - s.metallic);
    half3 sun = _MainLightColor.rgb * (ndl * sunVisibility);
    half3 col = (diffuse + specular) * sun;

    // ambient: sky above, warm ground bounce below, and the sky mirrored in smooth or metallic surfaces
    col += diffuse * WSAmbient(N) * s.occlusion;
    half3 R = reflect(-V, N);
    half3 env = WSAmbient(R);
#ifndef WS_PERFORMANCE
    if (rough < 0.7) env = lerp(WSSkyColor(R, 0.0), env, rough * 1.4286);     // only smooth surfaces show the clouds
#endif
    half3 Fenv = F0 + (max(half3(1.0, 1.0, 1.0) * (1.0 - rough), F0) - F0) * pow(1.0 - ndv, 5.0);
    col += env * Fenv * s.occlusion;
    return col + s.emission;
}

#endif
