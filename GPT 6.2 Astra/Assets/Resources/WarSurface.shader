Shader "WarStrategy/Field"
{
    Properties { _TeamColor("Identification",Color)=(0.14,0.62,0.85,1) _Mode("Surface",Float)=0 }
    SubShader {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Expedition.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _TeamColor;float _Mode;
        CBUFFER_END
        struct A {float4 pos:POSITION;float3 n:NORMAL;float4 c:COLOR;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID };
        float3 Wind(float3 p,float4 c){
            if(_Mode<2.9||_Mode>3.1)return p;
            float3 origin=TransformObjectToWorld(float3(0,0,0));
            float wave=sin(_ExpeditionLook.x*_ExpeditionWeather.x+origin.x*.081+origin.z*.045)+.34*sin(_ExpeditionLook.x*1.63+p.y*.47+origin.z);
            p.xz+=float2(.021,.009)*p.y*wave*saturate((p.y-2)*.29);return p;
        }
        ENDHLSL
        Pass {
            Name "Field" Tags { "LightMode"="UniversalForward" } Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            struct V{float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;half4 c:COLOR;float2 uv:TEXCOORD2;float3 local:TEXCOORD3;float salt:TEXCOORD4;};
            V Vert(A a){UNITY_SETUP_INSTANCE_ID(a);V o;o.local=a.pos.xyz;o.world=TransformObjectToWorld(Wind(a.pos.xyz,a.c));o.pos=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(a.n);o.c=a.c;o.uv=a.uv;o.salt=frac(dot(TransformObjectToWorld(float3(0,0,0)).xz,float2(.3157,.2761)));return o;}
            half4 Frag(V i):SV_Target{
                float3 n=normalize(i.normal);float3 view=unity_OrthoParams.w>.5?normalize(UNITY_MATRIX_V[2].xyz):normalize(_WorldSpaceCameraPos-i.world);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));half3 col;
                if(_Mode>.5&&_Mode<1.5)col=Landscape(i.world,i.uv.x,n,view,sun);
                else if(_Mode>1.5&&_Mode<2.5){col=_TeamColor.rgb*1.37;}
                else if(_Mode>4.5){float scan=frac(i.world.y*.9-_ExpeditionLook.x*.72);
                    col=_TeamColor.rgb*(.35+.95*pow(1-abs(dot(n,view)),2)+.85*smoothstep(.90,.98,scan));}
                else {
                    half code=i.c.a;half tag=1-smoothstep(.0,.10,code);
                    half3 base=lerp(LinearPaint(i.c.rgb),_TeamColor.rgb*max(.65,i.c.r),tag);
                    float nv=saturate(dot(n,view)),nl=saturate(dot(n,sun.direction));float3 halfV=normalize(view+sun.direction);
                    half foliage=step(2.6,_Mode)*(1-step(3.5,_Mode)),glass=step(.31,code)*(1-step(.46,code)),emitter=step(.12,code)*(1-step(.30,code));
                    half metal=(1-foliage)*(glass*.38+step(.64,code)*(1-step(.80,code))*.72+.16);
                    half4 patina=Grain(i.local.xz*.21+i.local.y*.11+i.salt*.17);half grit=patina.b-.5;
                    float wear=smoothstep(.67,.91,patina.g)*smoothstep(.52,.84,patina.b);
                    base=lerp(base,LinearPaint(half3(.52,.54,.49)),wear*.17*(1-foliage)*(1-emitter));
                    base*=1+grit*(foliage>.5?.19:.073);if(foliage>.5)base*=.83+.31*i.salt;
                    half hemi=saturate(n.y*.5+.5);half3 fill=lerp(half3(.18,.20,.16),half3(.51,.63,.74),hemi);
                    float ao=lerp(.78,1,saturate(i.local.y*.31));half shade=sun.shadowAttenuation;
                    col=base*(fill*ao+sun.color*(nl*.89+.10)*shade);
                    float smooth=lerp(17,85,metal+glass*.38);float sp=pow(saturate(dot(n,halfV)),smooth);
                    col+=sun.color*sp*(.028*(1-foliage)+.006*foliage+metal*.62+glass*.32)*shade;
                    col+=LinearPaint(SkyColour(reflect(-view,n)))*pow(1-nv,3)*(.012+metal*.28+glass*.42);
                    col+=base*emitter*(2.85+.22*sin(_ExpeditionLook.x*3+i.salt*12));
                    if(foliage>.5)col+=base*max(0,dot(-sun.direction,n))*.12; if(_Mode>3.5){half ash=dot(col,half3(.24,.61,.15));col=lerp(half3(.044,.051,.049),half3(.21,.18,.146),saturate(ash*1.7+grit*.19))*lerp(.66,1.22,nl);}
                    if(_Mode>3.5&&_TeamColor.g>_TeamColor.r)col=lerp(half3(.10,.16,.18),col,.52);
                }
                return half4(AirAndFog(col,i.world,1),1);
            }
            ENDHLSL
        }
        Pass {
            Name "ShadowCaster" Tags {"LightMode"="ShadowCaster"} ColorMask 0 ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex VShadow
            #pragma fragment FShadow
            #pragma multi_compile_instancing
            float3 _LightDirection;
            float4 VShadow(A a):SV_POSITION{UNITY_SETUP_INSTANCE_ID(a);float3 world=TransformObjectToWorld(Wind(a.pos.xyz,a.c));
                return TransformWorldToHClip(ApplyShadowBias(world,TransformObjectToWorldNormal(a.n),_LightDirection));}
            half4 FShadow():SV_Target{return 0;}
            ENDHLSL
        }
    }
}
