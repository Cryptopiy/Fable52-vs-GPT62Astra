#ifndef WS_SURFACES_INCLUDED
#define WS_SURFACES_INCLUDED

// Procedural materials of the instanced models (V-07, V-09, V-10). The meshes are plain primitives; every face
// carries coordinates in metres, its size and a "surface kind" (see SurfaceKind in MeshBuilder.cs). From that the
// fragment shader makes bevelled, worn edges, panel lines, glass, track links, concrete, sheet metal, leaves,
// stone, lamps, warning stripes, window rows, grilles and glowing crystals. Noise is looked up in model space,
// so the detail stays on a unit while it drives.

struct WSDetail
{
    float3 positionWS;
    half3 normal;
    half3 albedo;
    half metallic, roughness, emission;
    int kind;
    float4 face;        // xy = position on the face (m), zw = size of the face
    float3 local;       // position in the model
    float travel;       // metres the unit has driven (track animation)
    half3 team;
    half panel, wear, damage, work, weld;
};

void WSShadeSurface(WSDetail d, out WSSurface s, out half3 extra)
{
    extra = 0.0;
    half3 albedo = d.albedo;
    half metallic = d.metallic, rough = d.roughness, occl = 1.0;
    half3 N = d.normal;
    half3 emission = 0.0;
    half3 V = normalize(_WorldSpaceCameraPos - d.positionWS);

    float2 uv = d.face.xy, size = d.face.zw;
    float2 e2 = min(uv, size - uv);                          // distance to the borders of the face along u and v
    float px = max(max(fwidth(uv.x), fwidth(uv.y)), 0.0001); // metres per pixel on this face
    half4 n1 = WSNoiseTex(d.local.xz * 0.19 + d.local.y * 0.13);
    half4 n2 = WSNoiseTex(d.local.xy * 0.71 + d.local.z * 0.37 + 0.5);
    // round blotches of about two metres (cell noise on turned axes): where soot and rust sit
    half spots = WSNoiseTex(float2(d.local.x * 0.80 - d.local.z * 0.60, d.local.x * 0.60 + d.local.z * 0.80) * 0.045 + d.local.y * 0.031).b;

    // ---- bevel: near the border of a face the normal leans outwards, so every edge catches a highlight
    half2 t = 0.0;
    half edgeMask = 0.0;
    float3 T = float3(1, 0, 0);
#ifndef WS_PERFORMANCE
    float3 dpx = ddx(d.positionWS), dpy = ddy(d.positionWS);
    float2 dux = ddx(uv), duy = ddy(uv);
    float det = dux.x * duy.y - dux.y * duy.x;
    float bw = max(0.05, px * 1.3);
    half bevel = saturate(0.2 / bw);
    t = saturate(1.0 - e2 / bw);
    if (abs(det) > 1e-12)
    {
        T = normalize((dpx * duy.y - dpy * dux.y) / det);
        float3 B = normalize((dpy * dux.x - dpx * duy.x) / det);
        half2 sgn = half2(uv.x * 2.0 < size.x ? -1.0 : 1.0, uv.y * 2.0 < size.y ? -1.0 : 1.0);
        N = normalize(N + (T * (sgn.x * t.x) + B * (sgn.y * t.y)) * (0.75 * bevel));
    }
    edgeMask = max(t.x, t.y) * bevel;
#endif

    if (d.kind == 0)
    {
        // painted metal: panel lines, patchy paint, dust near the ground, bright worn edges
        if (d.panel > 0.0)
        {
            float2 g = uv / d.panel;
            float2 f = abs(frac(g) - 0.5);
            float lw = 0.014 / d.panel, aa = px / d.panel;
            half lines = max(smoothstep(0.5 - lw - aa, 0.5 - lw, f.x), smoothstep(0.5 - lw - aa, 0.5 - lw, f.y)) * saturate(0.03 / px);
            albedo *= (0.93 + 0.14 * WSHash(floor(g) + floor(d.local.xz * 0.5))) * (1.0 - lines * 0.6);
            occl *= 1.0 - lines * 0.4;
        }
        half grime = saturate(1.0 - d.local.y * 0.7) * 0.4 * d.wear;
        albedo = lerp(albedo, half3(0.20, 0.16, 0.11) * (0.7 + 0.6 * n1.r), grime * (0.5 + 0.9 * n2.g));
        albedo *= 0.90 + 0.20 * n1.g;
        rough = saturate(rough + (n2.r - 0.5) * 0.25);
        half worn = edgeMask * d.wear * smoothstep(0.20, 0.70, n2.r + edgeMask * 0.4);
        albedo = lerp(albedo, half3(0.55, 0.53, 0.50), worn * 0.8);
        metallic = lerp(metallic, 0.9, worn);
        rough = lerp(rough, 0.32, worn);
    }
    else if (d.kind == 1)
    {
        // glass: dark and glossy, lit from inside when it has emission
        emission = d.albedo * d.emission * (0.8 + 0.4 * n1.r);
        albedo *= 0.55;
        metallic = 0.65;
        rough = 0.07;
    }
    else if (d.kind == 2)
    {
        // track links / tyre tread, scrolling with the distance travelled
        half gap = smoothstep(0.0, 0.22, abs(frac((d.local.z + d.travel) * 3.4) - 0.5) - 0.12);
        gap = lerp(0.75, gap, saturate(0.10 / px));
        albedo *= 0.50 + 0.50 * gap;
        albedo = lerp(albedo, half3(0.20, 0.16, 0.11), 0.30 * n1.r);
        occl *= 0.7 + 0.3 * gap;
        rough = 0.88;
        metallic = 0.3 * gap;
    }
    else if (d.kind == 3)
    {
        // concrete: blotches, casting joints, chipped edges
        albedo *= (0.80 + 0.40 * n1.r) * (0.93 + 0.14 * n2.a);
        if (d.panel > 0.0)
        {
            float2 f = abs(frac(uv / d.panel) - 0.5);
            float lw = 0.02 / d.panel, aa = px / d.panel;
            half lines = max(smoothstep(0.5 - lw - aa, 0.5 - lw, f.x), smoothstep(0.5 - lw - aa, 0.5 - lw, f.y)) * saturate(0.04 / px);
            albedo *= 1.0 - lines * 0.45;
        }
        albedo *= 1.0 + edgeMask * 0.22;
        rough = 0.9;
    }
    else if (d.kind == 4)
    {
        // corrugated sheet: ribs along the face
        float r = uv.x * 6.2831853 / max(d.panel, 0.2);
        half fade = saturate(0.12 * max(d.panel, 0.2) / px);
        N = normalize(N + T * (cos(r) * 0.42 * fade));
        albedo *= (0.90 + 0.10 * sin(r) * fade) * (0.90 + 0.20 * n1.g);
        albedo = lerp(albedo, half3(0.22, 0.11, 0.05), smoothstep(0.62, 0.9, n1.r) * 0.35 * d.wear);      // rust
        half worn = edgeMask * d.wear;
        albedo = lerp(albedo, half3(0.55, 0.53, 0.50), worn * 0.6);
    }
    else if (d.kind == 5)
    {
        // foliage: clusters of leaves, darker inside the crown, light shining through
        albedo *= 0.66 + 0.68 * n2.r;
        albedo = lerp(albedo, albedo * half3(1.20, 1.05, 0.55), n1.g * 0.35);
        occl *= lerp(0.50, 1.0, saturate((d.local.y - d.panel) / max(d.wear, 0.1)));
        extra = albedo * _MainLightColor.rgb * (saturate(dot(-N, _MainLightPosition.xyz) * 0.6 + 0.2) * 0.45);
        N = normalize(N + half3(0.0, 0.4, 0.0));
        rough = 0.85;
        metallic = 0.0;
    }
    else if (d.kind == 6)
    {
        // stone: layers, mottling, moss on the flat tops
        half strata = sin((d.local.y * 1.9 + n1.r * 0.9) * 6.2831853) * 0.5 + 0.5;
        albedo *= (0.72 + 0.36 * n1.r) * (0.88 + 0.20 * strata) * (0.90 + 0.20 * n2.g);
        half moss = smoothstep(0.55, 0.9, N.y) * smoothstep(0.35, 0.7, n1.g);
        albedo = lerp(albedo, half3(0.060, 0.085, 0.030) * (0.7 + 0.6 * n2.r), moss * 0.7);
        rough = 0.88;
        metallic = 0.0;
    }
    else if (d.kind == 7)
    {
        // lamp: steady, or blinking (panel > 0: always, panel < 0: only while the building works)
        half rate = abs(d.panel);
        half blink = step(0.5, frac(_WSTime * rate + d.local.x * 0.37 + d.local.z * 0.21));
        half on = rate > 0.0 ? (d.panel > 0.0 ? blink : lerp(0.2, blink, step(0.5, d.work))) : 1.0;
        emission = d.albedo * (d.emission * on);
        albedo *= 0.25;
        rough = 0.3;
    }
    else if (d.kind == 8)
    {
        // warning stripes
        float st = frac((uv.x + uv.y) * 1.4);
        half stripe = lerp(0.5, smoothstep(0.5 - px * 1.4, 0.5, st) * smoothstep(1.0, 1.0 - px * 1.4, st), saturate(0.2 / px));
        albedo = lerp(half3(0.02, 0.02, 0.02), half3(0.78, 0.50, 0.03), stripe) * (0.85 + 0.3 * n1.g);
        half worn = edgeMask * d.wear;
        albedo = lerp(albedo, half3(0.55, 0.53, 0.50), worn * 0.6);
    }
    else if (d.kind == 9)
    {
        // rows of windows, some of them lit
        float cell = max(d.panel, 0.5);
        float2 g = uv / cell, f = frac(g);
        half inside = step(0.18, f.x) * step(f.x, 0.82) * step(0.26, f.y) * step(f.y, 0.80) * saturate(cell * 0.25 / px);
        half lit = step(0.55, WSHash(floor(g) + 7.3));
        emission = half3(1.0, 0.70, 0.34) * (d.emission * lit * inside);
        albedo = lerp(albedo * (0.88 + 0.24 * n1.r), half3(0.015, 0.025, 0.04), inside);
        rough = lerp(rough, 0.08, inside);
        metallic = lerp(metallic, 0.65, inside);
    }
    else if (d.kind == 10)
    {
        // grille: dark slats
        half slat = lerp(0.6, step(0.45, frac(uv.y / 0.16)), saturate(0.05 / px));
        albedo *= lerp(0.18, 0.9, slat);
        occl *= lerp(0.5, 1.0, slat);
    }
    else if (d.kind == 11)
    {
        // crystal: glows from inside, brightest at the rim
        half pulse = 0.75 + 0.25 * sin(_WSTime * 2.2 + d.local.x * 1.7 + d.local.z * 1.3);
        half rim = 1.0 - saturate(dot(N, V));
        emission = d.albedo * (d.emission * pulse * (0.55 + 1.3 * rim * rim));
        rough = 0.16;
        metallic = 0.0;
    }
    else
    {
        // bark
        albedo *= (0.70 + 0.60 * n2.r) * (0.9 + 0.2 * n1.g);
        rough = 0.92;
        metallic = 0.0;
    }

    // ---- damage: soot spreads over the model as it loses hit points; lamps go out where it burnt
    half burn = saturate(((1.0 - spots) * 0.95 + n2.g * 0.35 - 1.62 + d.damage * 1.55) * 3.5);
    albedo = lerp(albedo, half3(0.012, 0.011, 0.010), burn * 0.85);
    rough = lerp(rough, 0.95, burn);
    metallic *= 1.0 - burn;
    emission *= 1.0 - burn;
    // construction: a glowing line where the building is being welded together
    emission += half3(1.0, 0.55, 0.15) * (d.weld * 3.0);

    s.albedo = albedo;
    s.normal = N;
    s.metallic = metallic;
    s.roughness = rough;
    s.occlusion = occl;
    s.emission = emission;
}

#endif
