Shader "WarStrategy/OrderLines"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 Vert(float4 v:POSITION):SV_POSITION{return TransformObjectToHClip(v.xyz);}
            half4 Frag():SV_Target{return half4(.26,.73,.69,.75);}
            ENDHLSL
        }
    }
}
