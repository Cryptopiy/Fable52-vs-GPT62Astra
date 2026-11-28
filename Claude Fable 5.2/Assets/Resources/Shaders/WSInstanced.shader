// Lit, GPU-instanced meshes: units, buildings, wrecks, trees and rocks (V-07, V-09, V-10). Per-instance data comes
// from a StructuredBuffer (Graphics.RenderMeshPrimitives), optionally through a list of visible indices (decor).
// The vertex stage animates parts of a model (turrets, wheels, propellers, legs, trees in the wind); the fragment
// stage turns plain faces into materials: bevelled worn edges, panel lines, glass, tracks, concrete, foliage ...
// Vertex colour = base colour, vertex alpha = share of the team colour.
Shader "WarStrategy/Instanced"
{
    Properties
    {
        _FogTint ("Fog of war tint (decor, remembered buildings)", Float) = 0
        _RollIsProgress ("Roll field is construction progress (buildings)", Float) = 0
        _TeamTint ("Instance colour is a team colour (0 = a tint, decor)", Float) = 1
        _ModelHeight ("Model height in metres (construction)", Float) = 12
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "WSCommon.hlsl"

        struct Inst
        {
            float3 pos;
            float yaw;       // radians in the XZ plane, 0 = +X (simulation convention)
            float pitch;     // nose up
            float roll;      // bank, or construction progress for buildings
            float scale;
            uint color;      // RGB = team colour (tint for decor), A = brightness (128 = normal)
            float turret;    // turret yaw relative to the hull; buildings: seconds of work so far
            float move;      // 0..1 walking; decor: random number
            float recoil;    // 0..1 right after a shot; buildings: 1 while producing
            float damage;    // 0 = intact .. 1 = almost destroyed
            float travel;    // metres driven so far (wheels, tracks, legs)
        };

        StructuredBuffer<Inst> _Instances;
        StructuredBuffer<uint> _Visible;
        int _InstanceBase;
        float _FogTint, _RollIsProgress, _TeamTint, _ModelHeight;
        float3 _LightDirection;

        struct Attributes
        {
            float3 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 color : COLOR;
            float4 uv0 : TEXCOORD0;      // face coordinates in metres (xy) and face size (zw)
            float4 uv1 : TEXCOORD1;      // metallic, roughness, emission, animation kind
            float4 uv2 : TEXCOORD2;      // pivot (xyz), animation parameter
            float4 uv3 : TEXCOORD3;      // surface kind, panel size, wear, second animation parameter
        };

        Inst GetInstance(uint id)
        {
        #ifdef WS_INDEXED
            return _Instances[_Visible[_InstanceBase + id]];
        #else
            return _Instances[_InstanceBase + id];
        #endif
        }

        // Mesh space: x = right, y = up, z = forward.
        float3 RotateLocal(float3 v, float pitch, float roll)
        {
            float sr, cr, sp, cp;
            sincos(roll, sr, cr);
            sincos(pitch, sp, cp);
            float3 a = float3(v.x * cr - v.y * sr, v.x * sr + v.y * cr, v.z);
            return float3(a.x, a.y * cp + a.z * sp, -a.y * sp + a.z * cp);
        }

        float3 TurnY(float3 v, float a) { float s, c; sincos(a, s, c); return float3(v.x * c - v.z * s, v.y, v.x * s + v.z * c); }
        float3 TurnX(float3 v, float a) { float s, c; sincos(a, s, c); return float3(v.x, v.y * c - v.z * s, v.y * s + v.z * c); }
        float3 TurnZ(float3 v, float a) { float s, c; sincos(a, s, c); return float3(v.x * c - v.y * s, v.x * s + v.y * c, v.z); }

        // Moves the vertices of animated parts in mesh space (see AnimKind in MeshBuilder.cs).
        void Animate(inout float3 p, inout float3 n, Attributes v, Inst d, float travel)
        {
            int kind = (int)(v.uv1.w + 0.5);
            if (kind == 0) return;
            float3 pivot = v.uv2.xyz;
            float param = v.uv2.w, param2 = v.uv3.w;
            if (kind == 1)
            {
                // turret: the barrel kicks back along its rest direction, then everything turns towards the target
                float s0, c0;
                sincos(param, s0, c0);
                p -= float3(-s0, 0.0, c0) * (d.recoil * param2);
                float a = d.turret - param;
                a -= round(a / 6.2831853) * 6.2831853;
                if (abs(param) > 0.01) a = clamp(a, -2.45, 2.45);      // rear turrets cannot shoot through the bridge
                p = TurnY(p - pivot, a) + pivot;
                n = TurnY(n, a);
            }
            else if (kind == 2)
            {
                float a = travel / max(param, 0.05);
                p = TurnX(p - pivot, a) + pivot;
                n = TurnX(n, a);
            }
            else if (kind == 3)
            {
                float a = _WSTime * param + d.pos.x;
                p = TurnZ(p - pivot, a) + pivot;
                n = TurnZ(n, a);
            }
            else if (kind == 4)
            {
                float a = (param2 > 0.5 ? d.turret : _WSTime) * param;
                p = TurnY(p - pivot, a) + pivot;
                n = TurnY(n, a);
            }
            else if (kind == 6)
            {
                float a = sin(travel / max(floor(param2) * 0.01, 0.05) + param) * frac(param2) * d.move;
                p = TurnX(p - pivot, a) + pivot;
                n = TurnX(n, a);
            }
            else if (kind == 7)
            {
                p.x += sin(d.turret * 0.55) * param;
            }
        }

        void Place(Attributes v, Inst d, out float3 positionWS, out float3 normalWS)
        {
            float s, c;
            sincos(d.yaw, s, c);
            float3 fwd = float3(c, 0, s), right = float3(s, 0, -c);
            float3 p = v.positionOS, n = v.normalOS;
            Animate(p, n, v, d, d.travel);
            float pitch = d.pitch, roll = d.roll;
            if (_RollIsProgress > 0.5) { pitch = 0; roll = 0; }
            float3 lp = RotateLocal(p * d.scale, pitch, roll);
            float3 ln = RotateLocal(n, pitch, roll);
            positionWS = d.pos + right * lp.x + float3(0, lp.y, 0) + fwd * lp.z;
            normalWS = right * ln.x + float3(0, ln.y, 0) + fwd * ln.z;
            if ((int)(v.uv1.w + 0.5) == 5)
            {
                // trees: the whole crown leans with slow gusts, the outer leaves flutter
                float w = v.uv2.w * _WSWind.z * d.scale;
                float phase = d.pos.x * 0.043 + d.pos.z * 0.057;
                float gust = sin(_WSTime * 0.9 + phase) * 0.55 + sin(_WSTime * 2.1 + phase * 2.3) * 0.25 + 0.35;
                float flutter = sin(_WSTime * 5.3 + v.positionOS.x * 3.1 + v.positionOS.z * 2.7 + phase * 9.0) * 0.06;
                positionWS.xz += _WSWind.xy * (gust * w * 0.34) + float2(flutter, -flutter) * w;
            }
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ WS_INDEXED
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ WS_PERFORMANCE
            #include "WSSurfaces.hlsl"

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 albedo : TEXCOORD2;       // rgb = base colour (linear), a = brightness (hit flash)
                float4 face : TEXCOORD3;        // face coordinates and size
                half4 mat : TEXCOORD4;          // metallic, roughness, emission, surface kind
                float4 local : TEXCOORD5;       // position in the model (xyz), distance travelled (w)
                half4 team : TEXCOORD6;         // rgb = team colour (linear), a = panel size
                half4 misc : TEXCOORD7;         // wear, construction progress, damage, work / random
                half2 fog : TEXCOORD8;          // fog of war: visible, explored
            };

            Varyings vert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;
                Inst d = GetInstance(instanceID);
                Place(v, d, o.positionWS, o.normalWS);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                half4 team = half4(d.color & 255, (d.color >> 8) & 255, (d.color >> 16) & 255, d.color >> 24) / 255.0;
                half3 base = v.color.rgb;
                half share = v.color.a;
                if (_TeamTint > 0.5)
                {
                    // W-32: far away the whole hull takes on the team colour, close up it is an accent (V-09)
                    half far = smoothstep(110.0, 420.0, distance(_WorldSpaceCameraPos, d.pos));
                    share = max(share, far * 0.62 * step(v.uv3.x, 0.5));
                    half lum = dot(base, half3(0.3, 0.59, 0.11));
                    base = lerp(base, team.rgb * (0.45 + 0.75 * lum), share);
                    o.team.rgb = WSToLinear(team.rgb);
                }
                else
                {
                    base *= team.rgb * 2.0;          // decor: the instance colour is a tint around 0.5
                    o.team.rgb = half3(1.0, 1.0, 1.0);
                }
                o.albedo = half4(WSToLinear(base), team.a * 2.0);
                o.face = v.uv0;
                o.mat = half4(v.uv1.xyz, v.uv3.x);
                o.local = float4(v.positionOS, d.travel);
                o.team.a = v.uv3.y;
                o.misc = half4(v.uv3.z, _RollIsProgress > 0.5 ? d.roll : 2.0, d.damage, _RollIsProgress > 0.5 ? d.recoil : d.move);
                o.fog = _FogTint > 0.5 ? WSFogSample(d.pos.xz) : half2(1.0, 1.0);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                clip(i.fog.y - 0.03);             // unexplored: nothing is drawn, the black terrain shows through
                WSDetail det;
                det.positionWS = i.positionWS;
                det.normal = normalize(i.normalWS);
                det.albedo = i.albedo.rgb;
                det.metallic = i.mat.x;
                det.roughness = i.mat.y;
                det.emission = i.mat.z;
                det.kind = (int)(i.mat.w + 0.5);
                det.face = i.face;
                det.local = i.local.xyz;
                det.travel = i.local.w;
                det.team = i.team.rgb;
                det.panel = i.team.a;
                det.wear = i.misc.x;
                det.damage = i.misc.z;
                det.work = i.misc.w;
                det.weld = 0.0;

                // buildings under construction: finished below the rising line, a hologram of scan lines above it
                // (no early return: the material code below uses screen-space derivatives)
                bool site = i.misc.y < 1.5;
                float cut = i.misc.y * _ModelHeight;
                bool hologram = site && i.local.y > cut;
                if (hologram) clip(0.22 - frac(i.local.y * 1.7 - _WSTime * 0.55));
                if (site && !hologram) det.weld = saturate(1.0 - (cut - i.local.y) * 3.0) * step(0.001, i.misc.y) * step(i.misc.y, 0.999);

                WSSurface s;
                half3 extra;
                WSShadeSurface(det, s, extra);
                half4 baked = i.positionWS.y > 3000.0 ? half4(1.0, 1.0, 0.0, 0.0) : WSLightMap(i.positionWS.xz);
                s.occlusion *= lerp(1.0, baked.g, 0.7);
                half sunVis = WSSunVisibilityBaked(i.positionWS, baked, det.kind == 5 ? 0.25 : 1.0);
                half3 lit = WSLit(s, i.positionWS, sunVis) + extra * sunVis;
                half rim = 1.0 - saturate(dot(det.normal, normalize(_WorldSpaceCameraPos - i.positionWS)));
                if (hologram) lit = i.team.rgb * (0.55 + 1.5 * rim * rim);
                lit *= i.albedo.a;
                lit = WSApplyHaze(lit, i.positionWS);
                lit = WSFogOfWarColor(lit, i.fog);
                return half4(lit, 1);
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
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ WS_INDEXED

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 cut : TEXCOORD0;         // height in the model, height of the construction line
            };

            Varyings vert(Attributes v, uint instanceID : SV_InstanceID)
            {
                Varyings o;
                Inst d = GetInstance(instanceID);
                float3 positionWS, normalWS;
                Place(v, d, positionWS, normalWS);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, _LightDirection));
                o.positionCS = ApplyShadowClamping(positionCS);
                o.cut = float2(v.positionOS.y, _RollIsProgress > 0.5 ? d.roll * _ModelHeight : 100000.0);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                clip(i.cut.y - i.cut.x);          // the part that is not built yet casts no shadow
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
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ WS_INDEXED

            float4 vert(Attributes v, uint instanceID : SV_InstanceID) : SV_POSITION
            {
                Inst d = GetInstance(instanceID);
                float3 positionWS, normalWS;
                Place(v, d, positionWS, normalWS);
                return TransformWorldToHClip(positionWS);
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
