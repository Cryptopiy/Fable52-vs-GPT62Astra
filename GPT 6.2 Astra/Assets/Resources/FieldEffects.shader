Shader "WarStrategy/Optical effects" {
 Properties { _Tint("Pigment",Color)=(1,1,1,1) _Shape("Shape",Float)=0 _Project("Ground projection",Float)=0 }
 SubShader { Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent"} Pass {
  Tags {"LightMode"="SRPDefaultUnlit"} Cull Off ZWrite Off Blend One OneMinusSrcAlpha Offset -1,-1
  HLSLPROGRAM
  #pragma target 3.5
  #pragma vertex Vert
  #pragma fragment Frag
  #pragma multi_compile_instancing
  #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
  #include "Expedition.hlsl"
  TEXTURE2D(_ExpeditionElevation);SAMPLER(sampler_ExpeditionElevation); float _ElevationSize;
  CBUFFER_START(UnityPerMaterial)
  half4 _Tint;float _Shape,_Project;
  CBUFFER_END
  struct A{float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID };
  struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;float salt:TEXCOORD1;};
  V Vert(A a){UNITY_SETUP_INSTANCE_ID(a);V o;float3 p=TransformObjectToWorld(a.p.xyz);
    if(_Project>.5){float2 uv=(p.xz/_WarMapSize*(_ElevationSize-1)+.5)/_ElevationSize;
      p.y=max(0,SAMPLE_TEXTURE2D_LOD(_ExpeditionElevation,sampler_ExpeditionElevation,uv,0).r)+.20+_Project*.055;}
    o.p=TransformWorldToHClip(p);o.uv=a.uv;o.salt=frac(dot(TransformObjectToWorld(float3(0,0,0)).xz,float2(.071,.094)));return o;}
  half4 Frag(V i):SV_Target{
    float2 p=i.uv*2-1;float d=length(p),width=max(.013,fwidth(d));half alpha=0;half3 col=_Tint.rgb;
    if(_Shape<.5){alpha=pow(saturate(1-dot(p,p)),2.2);}
    else if(_Shape<1.5){float noise=Grain(i.uv*.92+i.salt+_ExpeditionLook.x*.014).r;alpha=(1-smoothstep(.22,1.07,d+(noise-.48)*.95))*(.5+noise*.5);col*=.68+noise*.7;}
    else if(_Shape<2.5){float ray=pow(saturate(1-abs(p.x)*6),3)*saturate(1-abs(p.y))+pow(saturate(1-abs(p.y)*8),3)*saturate(1-abs(p.x));
       alpha=saturate((1-smoothstep(0,.72,d))*.9+ray*.78);col*=1.0+3.3*saturate(1-d*2.3);}
    else if(_Shape<3.5){alpha=saturate(1-abs(p.x))*(1-smoothstep(.74,1,abs(p.y)));col*=1.45+2.2*pow(saturate(1-abs(p.x)*3),2);}
    else if(_Shape<4.5){float ang=atan2(p.y,p.x);float grain=Grain(i.uv*.80+i.salt+_ExpeditionLook.x*.023).r;
        float teeth=.67+.53*(grain-.45)+.068*sin(ang*5+i.salt*15)+.044*sin(ang*9);
        alpha=1-smoothstep(teeth-.19,teeth+.095,d);
        col=lerp(col*.78,half3(3.4,1.6,.41),saturate(1-d*1.53+(grain-.5)*.71));}
    else if(_Shape<5.5){alpha=1-smoothstep(.026,.052+width,abs(d-.83));}
    else if(_Shape<6.5){float a=abs(p.x);float edge=abs(a-(.10+.68*i.uv.y));half foam=Grain(float2(a,p.y)*2.8+i.salt+_ExpeditionLook.x*.032).g;
        alpha=(1-smoothstep(.025,.16,edge))*(1-smoothstep(.55,1,i.uv.y))*foam+.28*pow(saturate(1-d),2);}
    else if(_Shape<7.5){float a=atan2(p.y,p.x);float ring=1-smoothstep(.017,.039+width,abs(d-.87));float ticks=step(.78,cos(a*4))*(1-smoothstep(.028,.055+width,abs(d-.97)));
        alpha=saturate(ring+ticks);}
    else if(_Shape<8.5){float form=abs(abs(p.x)+abs(p.y)-.58);alpha=(1-smoothstep(.045,.078+width,form))*(.78+.22*sin(_ExpeditionLook.x*3));
        alpha+=.46*(1-smoothstep(.015,.037+width,abs(d-.91)))*step(.1,cos(atan2(p.y,p.x)*4));}
    else if(_Shape<9.5){half f=Grain(i.uv*1.24+i.salt).g;alpha=(1-smoothstep(.23,.93,d+(f-.60)*.64))*(.65+.35*f);}
    else if(_Shape<10.5){float stem=1-smoothstep(.045,.074,abs(p.x+.34));float flag=step(-.29,p.x)*step(p.x,.73)*step(.0,p.y)*step(p.y,.67-.30*p.x);alpha=max(stem*step(abs(p.y),.84),flag);}
    else if(_Shape<11.5){float r=abs(d-.54);float crosshair=min(abs(p.x),abs(p.y));alpha=max(1-smoothstep(.025,.055+width,r),(1-smoothstep(.031,.065+width,crosshair))*smoothstep(.38,.55,d)*(1-smoothstep(.80,.91,d)));}
    else if(_Shape<12.5){float flank=abs(p.x)-(.58-.30*max(0.,-.02-p.y));float cap=max(abs(p.y-.11)-.52,flank);
        float tipEdge=max(abs(p.x)*.81-p.y-.74,p.y-.63);alpha=1-smoothstep(.026,.065+width,abs(max(cap,tipEdge)));}
    else{float arrow=abs(abs(p.x)-(.50-abs(p.y*.61)));alpha=(1-smoothstep(.03,.073+width,arrow))*step(abs(p.y),.67);
        alpha=max(alpha,(1-smoothstep(.025,.05+width,abs(d-.84)))*step(.3,cos(atan2(p.y,p.x)*2+_ExpeditionLook.x)));}
    alpha=saturate(alpha*_Tint.a);clip(alpha-.003);return half4(col*alpha,alpha);
  }
  ENDHLSL }}}
