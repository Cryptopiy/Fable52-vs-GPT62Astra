Shader "WarStrategy/Atmosphere" {
 SubShader {Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"} Cull Off ZWrite Off
 Pass { HLSLPROGRAM
 #pragma vertex Vert
 #pragma fragment Frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 #include "Expedition.hlsl"
 struct V {float4 pos:SV_POSITION;float3 ray:TEXCOORD0;};
 V Vert(float4 p:POSITION){V o;o.pos=TransformObjectToHClip(p.xyz);o.ray=p.xyz;return o;}
 half4 Frag(V i):SV_Target{
    float3 d=normalize(i.ray);Light sun=GetMainLight();float h=saturate(d.y);
    half3 sky=lerp(half3(.70,.75,.72),half3(.24,.45,.60),smoothstep(-.1,.77,d.y));
    sky=lerp(half3(.14,.225,.267),sky,smoothstep(-.9,-.08,d.y));
    float2 uv=d.xz/max(.13,d.y+.24);float2 wind=_ExpeditionLook.x*float2(.00045,.00018);
    half noise=Grain(uv*.18+wind).r*.71+Grain(Twist(uv)*.43+wind).a*.29;
    float cloud=smoothstep(.48,.72,noise)*smoothstep(-.07,.17,d.y);
    sky=lerp(sky,half3(.90,.86,.75),cloud*.68);
    float facing=saturate(dot(d,sun.direction));half3 light=LinearPaint(sky)+half3(.80,.50,.24)*(pow(facing,30)*.20+pow(facing,650)*.88+smoothstep(.99955,.99994,facing)*1.8);
    return half4(light,1);}
 ENDHLSL }} }
