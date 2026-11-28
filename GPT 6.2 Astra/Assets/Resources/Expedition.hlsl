#ifndef EXPEDITION_SURFACE_INCLUDED
#define EXPEDITION_SURFACE_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
TEXTURE2D(_ExpeditionGrain); SAMPLER(sampler_ExpeditionGrain);
TEXTURE2D(_ExpeditionBiome); SAMPLER(sampler_ExpeditionBiome);
TEXTURE2D(_WarFog); SAMPLER(sampler_WarFog);
float4 _ExpeditionLook, _ExpeditionWeather, _ExpeditionSurface;
float _WarMapSize,_WarReveal,_WarShadowRange;
float2 Twist(float2 p){return float2(.819*p.x+.574*p.y,-.574*p.x+.819*p.y);}
half4 Grain(float2 p){return SAMPLE_TEXTURE2D(_ExpeditionGrain,sampler_ExpeditionGrain,p);}
half3 LinearPaint(half3 c){
#if defined(UNITY_COLORSPACE_GAMMA)
return c;
#else
return SRGBToLinear(max(c,0));
#endif
}
half3 SkyColour(float3 direction){
    float horizon=pow(1-saturate(abs(direction.y)),3);
    return lerp(half3(.18,.37,.49),half3(.74,.79,.76),horizon);
}
half VisibilityAt(float2 p){
    if(_WarReveal>.5)return 1;
    float2 uv=p/_WarMapSize;
    float2 stepUV=(10.0/_WarMapSize)*_ExpeditionWeather.z;
    half v=SAMPLE_TEXTURE2D(_WarFog,sampler_WarFog,uv).r*.40;
    v+=SAMPLE_TEXTURE2D(_WarFog,sampler_WarFog,uv+stepUV*float2(.83,.36)).r*.15;
    v+=SAMPLE_TEXTURE2D(_WarFog,sampler_WarFog,uv-stepUV*float2(.83,.36)).r*.15;
    v+=SAMPLE_TEXTURE2D(_WarFog,sampler_WarFog,uv+stepUV*float2(-.36,.83)).r*.15;
    v+=SAMPLE_TEXTURE2D(_WarFog,sampler_WarFog,uv-stepUV*float2(-.36,.83)).r*.15;
    return v;
}
half3 AirAndFog(half3 lit,float3 p,half atmospheric){
    float aerial=saturate(_ExpeditionLook.w*.62+distance(p,_WorldSpaceCameraPos)*.000038);
    lit=lerp(lit,LinearPaint(half3(.48,.62,.68)),aerial*atmospheric*_ExpeditionWeather.w);
    if(_WarReveal>.5)return lit;
    half v=VisibilityAt(p.xz);if(v>.99)return lit;
    half cloud=Grain(p.xz*.0017+_ExpeditionLook.x*.0007).r;
    half3 night=LinearPaint(half3(.029,.049,.066)+cloud*.025);
    half3 memory=lerp(dot(lit,half3(.22,.64,.14)).xxx,lit,.18)*(.21+cloud*.18)+LinearPaint(half3(.069,.105,.128));
    return lerp(lerp(night,memory,smoothstep(.015,.30,v)),lit,smoothstep(.30,.985,v));
}
// Geographic value noise is continuous at lattice boundaries and never repeats across the theater.
float LandHash(int2 cell){
    uint v=asuint(cell.x)*0x9e3779b9u+asuint(cell.y)*0x85ebca6bu;
    v^=v>>16;v*=0x7feb352du;v^=v>>15;v*=0x846ca68bu;v^=v>>16;
    return (v>>8)*(1.0/16777216.0);
}
float Survey(float2 p){
    int2 i=(int2)floor(p);float2 f=frac(p);f=f*f*(3-2*f);
    return lerp(lerp(LandHash(i),LandHash(i+int2(1,0)),f.x),
                lerp(LandHash(i+int2(0,1)),LandHash(i+1),f.x),f.y);
}
half3 TidalWater(float2 xz,float depth,float detail,float3 view,Light sun){
    float time=_ExpeditionLook.x*_ExpeditionWeather.y;
    float bank=Survey(xz*.015),channel=Survey(Twist(xz)*.0027);
    float2 flow=Twist(xz);float2 drift=float2(.013,-.009)*time;
    half4 swell=Grain(flow*.010+drift*.21+bank*.24);
    half4 chop=Grain(xz*.091+drift+swell.ra*.27);
    float a=sin(flow.x*.40+bank*9+time*1.61),b=sin(flow.y*.34+flow.x*.19-time*1.09+7*swell.a);
    float strength=detail*(.65+.35*_ExpeditionLook.z);
    float3 n=normalize(float3((a*.075+b*.05+(chop.g-.55)*.24)*strength,1,(b*.076-a*.04+(chop.b-.5)*.21)*strength));
    half3 paint=lerp(half3(.18,.54,.50),half3(.043,.27,.335),smoothstep(.9,17,depth));
    paint=lerp(paint,half3(.038,.167,.247),smoothstep(14,51,depth)*.9);paint+=(channel-.5)*half3(.027,.043,.042);
    float fres=pow(saturate(1-dot(n,view)),3.2);
    half3 water=lerp(LinearPaint(paint),LinearPaint(SkyColour(reflect(-view,n))),.025+fres*.50);
    float highlight=pow(saturate(dot(n,normalize(sun.direction+view))),105)*(.24+.76*chop.g);
    water+=sun.color*highlight*.68+LinearPaint(half3(.10,.16,.16))*(chop.g-.55)*detail;
    float tide=depth+(swell.r-.5)*1.38+(bank-.5)*1.2;
    float crest=1-smoothstep(.07,.31,abs(tide-(.77+.34*sin(time*.83+bank*9))));
    float froth=(1-smoothstep(.01,.65,tide))*(.32+.68*chop.g)+crest*smoothstep(.34,.70,chop.r+bank*.22);
    return lerp(water,LinearPaint(half3(.78,.87,.81)),saturate(froth*_ExpeditionSurface.y)*(1-smoothstep(.2,_ExpeditionSurface.x,depth))*detail);
}
half3 Landscape(float3 p,float h,float3 rawNormal,float3 view,Light sun){
    float2 xz=p.xz;float3 n=normalize(rawNormal);
    float detail=(1-smoothstep(.38,3.6,max(fwidth(xz.x),fwidth(xz.y))))*(1-smoothstep(_ExpeditionSurface.z*.5,_ExpeditionSurface.z,_ExpeditionLook.y));
    half3 result=half3(0,0,0);
    if(h<.02){result=TidalWater(xz,max(0,-h),detail,view,sun);}
    else{
        float region=Survey(xz*.00071),valley=Survey(Twist(xz)*.0021+region*1.9);
        float meadowMask=Survey(xz*.0053+float2(valley,region)*2.3),earth=Survey(Twist(xz)*.014+valley);
        half2 cover=SAMPLE_TEXTURE2D(_ExpeditionBiome,sampler_ExpeditionBiome,xz/_WarMapSize).rg;
        float moisture=saturate(.40*region+.39*valley+.21*meadowMask-h*.00022);
        half3 meadow=lerp(half3(.47,.49,.30),half3(.22,.35,.25),smoothstep(.24,.72,moisture));
        float soil=smoothstep(.48,.77,earth+.27*(region-.5));meadow=lerp(meadow,half3(.44,.37,.275),soil*(.28+.37*detail));
        meadow=lerp(meadow,half3(.15,.26,.20),cover.g*(.43+.48*saturate(_ExpeditionLook.y*.00092)));
        float slope=1-n.y;float cliffs=saturate(smoothstep(.055,.27,slope+(region-.5)*.11)+cover.r*.32);
        half4 grain=Grain(xz*.18+earth*.63),rind=Grain(Twist(xz)*1.37+meadowMask*.79);
        float strata=.5+.5*sin(h*.94+earth*7+xz.x*.03);
        half3 stone=lerp(half3(.32,.34,.316),half3(.56,.54,.46),.45*earth+.25*region+.30*strata*detail);
        half3 albedo=lerp(meadow,stone,cliffs);
        float sand=1-smoothstep(1.0,7.2,h+(earth-.5)*3.7);
        half3 shore=lerp(half3(.395,.454,.392),half3(.73,.66,.50),smoothstep(.18,4.4,h));
        albedo=lerp(albedo,shore+(meadowMask-.5)*.10,sand);
        float variation=(earth-.5)*.052+(meadowMask-.5)*.076+(grain.r-.50)*.115+(rind.b-.50)*.12;
        albedo+=variation*detail+(valley-.5)*.048;
        albedo*=1-.10*smoothstep(.73,.96,grain.g)*detail;
        n=normalize(n+float3((grain.a-.5)*.19+(rind.b-.5)*.09,0,(grain.r-.5)*.20)*detail);
        float light=saturate(dot(sun.direction,n));
        result=LinearPaint(albedo)*(half3(.41,.52,.58)+sun.color*(.13+.86*light)*sun.shadowAttenuation);
    }
    return result;
}
#endif
