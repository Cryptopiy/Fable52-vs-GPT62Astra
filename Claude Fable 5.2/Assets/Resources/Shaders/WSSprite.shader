// Instanced procedural quads: unit icons, selection rings, health bars, capture rings, order markers, contact
// shadows, tracers, explosions, fire, smoke, scorch marks, ship wakes and waypoint lines (V-12, V-13, V-16).
// Every shape is computed in the fragment shader. Ground sprites are draped over the terrain.
Shader "WarStrategy/Sprite"
{
    Properties
    {
        _SrcBlend ("Src blend", Float) = 5
        _DstBlend ("Dst blend", Float) = 10
        _ZTest ("Z test", Float) = 4
        _Offset ("Depth offset", Float) = 0
        _Lit ("Lit by sun and sky (smoke, dust)", Float) = 0
        _FogHide ("Hidden by the fog of war (effects)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "Sprite"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            Offset [_Offset], [_Offset]
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "WSCommon.hlsl"

            struct Sprite
            {
                float3 pos;
                float sx;
                float3 b;        // second point of a beam
                float sy;
                float4 color;
                float4 misc;     // x = shape, y = shape parameter, z = mode, w = rotation (radians)
            };
            StructuredBuffer<Sprite> _Sprites;
            int _SpriteBase;
            float _Lit, _FogHide;

            struct Attributes { float3 positionOS : POSITION; };   // quad corners, xy in -0.5 .. 0.5
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : TEXCOORD1;
                float4 shape : TEXCOORD2;       // x = shape, y = parameter, z = width / height, w = length in pixels (lines)
            };

            float2 Rotate(float2 p, float a)
            {
                float s, c;
                sincos(a, s, c);
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            Varyings vert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;
                Sprite sp = _Sprites[_SpriteBase + instanceID];
                float2 q = v.positionOS.xy;
                int mode = (int)sp.misc.z;
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                float3 positionWS = sp.pos;
                float lengthPx = 0.0;
                if (mode == 0)
                {
                    // camera-facing billboard, size in metres
                    float2 r = Rotate(q * float2(sp.sx, sp.sy), sp.misc.w);
                    positionWS = sp.pos + right * r.x + up * r.y;
                    o.positionCS = TransformWorldToHClip(positionWS);
                }
                else if (mode == 1)
                {
                    // camera-facing billboard, size in pixels (icons, bars): stays readable at any zoom
                    float2 r = Rotate(q * float2(sp.sx, sp.sy), sp.misc.w);
                    float4 c = TransformWorldToHClip(sp.pos);
                    c.xy += r * 2.0 / _ScreenParams.xy * c.w * float2(1.0, _ProjectionParams.x);
                    o.positionCS = c;
                }
                else if (mode == 2)
                {
                    // draped over the terrain (or lying on the water): rings, decals, contact shadows
                    float2 r = Rotate(q * float2(sp.sx, sp.sy), sp.misc.w);
                    float2 xz = sp.pos.xz + r;
                    float lift = 0.14 + distance(_WorldSpaceCameraPos, sp.pos) * 0.0022;
                    positionWS = float3(xz.x, max(WSHeightLod(xz, 0), 0.0) + lift, xz.y);
                    o.positionCS = TransformWorldToHClip(positionWS);
                }
                else if (mode == 3)
                {
                    // beam from pos to b, width in metres, turned towards the camera
                    float3 along = sp.b - sp.pos;
                    positionWS = sp.pos + along * (q.x + 0.5);
                    float3 side = normalize(cross(along, _WorldSpaceCameraPos - positionWS) + float3(1e-5, 0, 0));
                    positionWS += side * (q.y * sp.sx);
                    o.positionCS = TransformWorldToHClip(positionWS);
                }
                else
                {
                    // line from pos to b, width in pixels
                    float4 a = TransformWorldToHClip(sp.pos), b = TransformWorldToHClip(sp.b);
                    float4 c = lerp(a, b, q.x + 0.5);
                    float2 dir = (b.xy / max(b.w, 1e-4) - a.xy / max(a.w, 1e-4)) * _ScreenParams.xy;
                    lengthPx = length(dir) * 0.5;
                    dir = normalize(dir + float2(1e-5, 0));
                    float2 n = float2(-dir.y, dir.x);
                    c.xy += n * (q.y * sp.sx) * 2.0 / _ScreenParams.xy * c.w;
                    o.positionCS = c;
                    positionWS = lerp(sp.pos, sp.b, q.x + 0.5);
                }
                o.uv = q * 2.0;
                half3 col = WSToLinear(sp.color.rgb);
                half alpha = sp.color.a;
                int shape = (int)(sp.misc.x + 0.5);
                if (_Lit > 0.5 || shape == 18)
                {
                    // smoke, dust and scorch marks take the light of the place they are in
                    half4 baked = WSLightMap(positionWS.xz);
                    col *= _MainLightColor.rgb * (baked.r * WSCloudShadow(positionWS.xz) * 0.55) + _WSAmbientSky.rgb * 1.15;
                }
                if (_FogHide > 0.5) alpha *= smoothstep(0.15, 0.6, WSFogSample(positionWS.xz).x);
                o.color = float4(col, alpha);
                o.shape = float4(sp.misc.xy, sp.sx / max(sp.sy, 0.0001), lengthPx);
                return o;
            }

            float Box(float2 p, float2 half, float radius)
            {
                float2 d = abs(p) - half + radius;
                return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - radius;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv;
                float r = length(uv);
                int shape = (int)(i.shape.x + 0.5);
                float p = i.shape.y;
                half3 col = i.color.rgb;
                float a = 1.0;
                float fw = max(fwidth(uv.x), fwidth(uv.y));
                half4 n = WSNoiseTex(uv * 0.31 + p * 0.173);
                if (shape == 0) { a = saturate(1.0 - r); a *= a; }                                   // glow
                else if (shape == 1) a = smoothstep(1.0, 1.0 - fw * 1.5, r);                          // disc
                else if (shape == 2) a = smoothstep(1.0, 1.0 - fw * 1.5, r) * smoothstep(1.0 - p - fw * 1.5, 1.0 - p, r);   // ring
                else if (shape == 3)                                                                  // ring arc (progress)
                {
                    float ang = frac(atan2(uv.x, uv.y) / 6.2831853 + 1.0);
                    float ring = smoothstep(1.0, 1.0 - fw * 1.5, r) * smoothstep(0.78 - fw * 1.5, 0.78, r);
                    a = ring * (ang <= p ? 1.0 : 0.18);
                    col *= ang <= p ? 1.6 : 1.0;
                }
                else if (shape == 4)                                                                  // health bar
                {
                    float aspect = max(i.shape.z, 1.0);
                    float2 q = float2(uv.x * aspect, uv.y);
                    float outer = Box(q, float2(aspect, 1.0), 0.45);
                    float inner = Box(q, float2(aspect - 0.32, 0.56), 0.2);
                    float x01 = (q.x / (aspect - 0.32)) * 0.5 + 0.5;
                    half fill = step(x01, p);
                    half3 bar = col * (0.72 + 0.5 * saturate(0.5 - uv.y * 0.9));                       // lighter towards the top
                    bar = lerp(half3(0.035, 0.04, 0.05), bar, fill);
                    float tick = abs(frac(x01 * 4.0 + 0.5) - 0.5) * 2.0 * (aspect - 0.32) * 0.25;      // every quarter
                    bar *= lerp(0.45, 1.0, smoothstep(0.03, 0.09, tick));
                    col = lerp(half3(0.0, 0.0, 0.0), bar, smoothstep(0.06, -0.06, inner));
                    a = smoothstep(0.05, -0.05, outer) * lerp(0.8, 1.0, smoothstep(0.06, -0.06, inner));
                }
                else if (shape == 5) a = pow(saturate(1.0 - abs(uv.y)), 1.6) * smoothstep(1.0, 0.72, abs(uv.x));     // beam
                else if (shape == 6)                                                                  // smoke puff
                {
                    a = saturate(1.0 - r);
                    a = a * a * (0.40 + 1.7 * n.r * n.g);
                    col *= 0.72 + 0.56 * n.g;
                }
                else if (shape == 14)                                                                 // solid rectangle with a bright rim
                {
                    float e = max(abs(uv.x), abs(uv.y));
                    float lines = frac(uv.y * 9.0 - _WSTime * 0.8);
                    col = lerp(col, col * 1.9, step(0.94, e));
                    a = lerp(0.20 + 0.25 * step(lines, 0.3), 1.0, step(0.94, e));                      // hologram scan lines inside
                }
                else if (shape == 15)                                                                 // soft rectangle (contact shadow of buildings)
                {
                    float2 d = abs(uv);
                    a = (1.0 - smoothstep(0.70, 1.0, d.x)) * (1.0 - smoothstep(0.70, 1.0, d.y));
                }
                else if (shape == 16)                                                                 // selection ring: four arcs with gaps
                {
                    float ang = frac(atan2(uv.x, uv.y) / 6.2831853 + 1.0);
                    float gap = smoothstep(0.035, 0.06, abs(frac(ang * 4.0) - 0.5));
                    float ring = smoothstep(1.0, 1.0 - fw * 1.5, r) * smoothstep(0.90 - fw * 1.5, 0.90, r);
                    float thin = smoothstep(0.85, 0.85 - fw * 1.5, r) * smoothstep(0.82 - fw * 1.5, 0.82, r);
                    a = max(ring * gap, thin * 0.35) + saturate(1.0 - r) * 0.10;
                    col *= 1.5;
                }
                else if (shape == 17)                                                                 // selection brackets (buildings)
                {
                    float2 d = abs(uv);
                    float e = max(d.x, d.y);
                    float band = smoothstep(1.0, 1.0 - fw * 1.5, e) * smoothstep(0.94 - fw * 1.5, 0.94, e);
                    a = band * step(0.62, min(d.x, d.y));
                    col *= 1.5;
                }
                else if (shape == 18)                                                                 // scorch mark
                {
                    float k = saturate(1.0 - r);
                    a = saturate(k * 1.8 * (0.35 + 1.1 * n.r) - 0.12);
                }
                else if (shape == 19)                                                                 // ship wake: foam widening astern
                {
                    float along = uv.y * 0.5 + 0.5;                                                   // 1 at the ship, 0 far astern
                    float width = lerp(1.0, 0.16, along);
                    float x = abs(uv.x) / width;
                    half2 foam = WSNoiseTexLod(float2(uv.x * 1.3, uv.y * 3.0 + _WSTime * 0.22) + p, 0).rb;
                    float edge = smoothstep(1.0, 0.72, x) * smoothstep(0.35, 0.8, x);
                    float core = smoothstep(0.55, 0.0, x) * along;
                    a = saturate((edge * 0.9 + core * 0.8) * (0.3 + 1.3 * foam.x)) * smoothstep(0.0, 0.25, along) * smoothstep(1.0, 0.9, along);
                }
                else if (shape == 21)                                                                 // flame
                {
                    // a soft cone of heat, torn by two layers of rising noise; the colour follows the heat
                    half2 f1 = WSNoiseTexLod(float2(uv.x * 0.22 + p * 0.37, uv.y * 0.22 - _WSTime * 0.7 + p), 0).rg;
                    half2 f2 = WSNoiseTexLod(float2(uv.x * 0.5 + p * 0.11, uv.y * 0.5 - _WSTime * 1.3 + p * 2.0), 0).rg;
                    float h = uv.y * 0.5 + 0.5;
                    float d = abs(uv.x + (f1.y - 0.5) * 0.6 * h) / lerp(0.85, 0.3, h);
                    float heat = saturate((1.0 - d) * (1.0 - h * h) * 1.7 + (f1.x * 0.65 + f2.y * 0.35 - 0.55) * 1.3) * smoothstep(-1.0, -0.55, uv.y);
                    a = smoothstep(0.08, 0.6, heat);
                    half3 ramp = lerp(half3(1.0, 0.10, 0.01), half3(1.0, 0.36, 0.04), smoothstep(0.2, 0.55, heat));
                    ramp = lerp(ramp, half3(1.0, 0.85, 0.5), smoothstep(0.6, 0.95, heat));
                    col = ramp * (0.9 + 1.7 * heat);
                }
                else if (shape == 22)                                                                 // shock ring
                {
                    a = smoothstep(1.0, 0.88, r) * smoothstep(1.0 - p * 2.2, 0.88, r) * (0.35 + 0.4 * n.g);
                }
                else if (shape == 23)                                                                 // chevron (order markers)
                {
                    float d = abs(uv.y + abs(uv.x) * 0.9 - 0.35);
                    a = smoothstep(0.30, 0.30 - fw * 2.0, d) * step(abs(uv.x), 0.95);
                    col *= 1.4;
                }
                else if (shape == 24)                                                                 // flag on a pole (rally point)
                {
                    float pole = step(abs(uv.x + 0.72), 0.06) * step(abs(uv.y), 1.0);
                    float wave = sin(uv.x * 4.0 - _WSTime * 5.0) * 0.07 * (uv.x + 0.7);
                    float fy = uv.y - 0.5 - wave;
                    float flag = step(-0.66, uv.x) * step(uv.x, 0.9) * step(abs(fy), 0.42 * (1.0 - (uv.x + 0.66) / 1.6));
                    a = max(pole, flag);
                    col = lerp(half3(0.85, 0.85, 0.85), col * (0.85 + 0.3 * sin(uv.x * 4.0 - _WSTime * 5.0)), flag);
                }
                else if (shape == 26)                                                                 // dashed line that runs towards its end
                {
                    float dash = frac(uv.x * i.shape.w / 22.0 - _WSTime * 1.4);
                    a = step(dash, 0.6) * smoothstep(1.0, 0.4, abs(uv.y));
                }
                else
                {
                    // unit icons: signed distance shapes with a dark outline
                    float d;
                    if (shape == 7) d = max(abs(uv.x), abs(uv.y)) - 0.78;                             // square (vehicles)
                    else if (shape == 8) d = max(abs(uv.x) * 1.15 + uv.y * 0.62, -uv.y - 0.5) - 0.42;  // triangle (aircraft)
                    else if (shape == 9) d = abs(uv.x) + abs(uv.y) - 0.92;                            // diamond
                    else if (shape == 10) d = abs(uv.x) * 2.1 + abs(uv.y) - 0.95;                     // long diamond (ships)
                    else if (shape == 11) d = min(max(abs(uv.x), abs(uv.y) * 2.6), max(abs(uv.x) * 2.6, abs(uv.y))) - 0.9;   // cross (Main Robot)
                    else if (shape == 12) d = max(max(abs(uv.x), abs(uv.y)) - 0.9, 0.42 - max(abs(uv.x), abs(uv.y)));          // hollow square (buildings)
                    else d = r - 0.7;                                                                 // dot (infantry, scouts)
                    a = smoothstep(0.06, -0.06, d);
                    col = lerp(col, col * 0.18, smoothstep(-0.30, -0.16, d));
                }
                a *= i.color.a;
                clip(a - 0.004);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
