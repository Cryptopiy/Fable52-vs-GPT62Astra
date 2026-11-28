// Procedural sky (V-04): gradient from the hazy horizon to the zenith, a warm glow and disc for the sun and a
// layer of drifting clouds. The same function (WSSkyColor) is mirrored in the water and in metal surfaces.
Shader "WarStrategy/Sky"
{
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "WSCommon.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 col = WSSkyColor(d, 1.0);
                // the horizon melts into the same haze that veils distant ground
                half s = pow(saturate(dot(d, _MainLightPosition.xyz)), 5.0);
                half3 haze = lerp(_WSHazeColor.rgb, _WSHazeSunColor.rgb, s * _WSHazeParams.z);
                col = lerp(col, haze, _WSHazeParams.w * smoothstep(0.16, -0.02, d.y));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
