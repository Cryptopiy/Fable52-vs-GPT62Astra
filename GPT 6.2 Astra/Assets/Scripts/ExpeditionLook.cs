using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    public sealed class ExpeditionLook:IDisposable
    {
        public static bool High{get;private set;}=true;
        public static string Preset=>High?"High":"Performance";
        public static float DetailPixels=>High?C.Visual.HighDetailPixels:C.Visual.FastDetailPixels;
        public static bool RichModel(float pixels)=>pixels>=DetailPixels;
        public bool HasProfile(bool high){
            var data=cam.GetUniversalAdditionalCameraData();
            return High==high&&data.renderPostProcessing&&volume.sharedProfile==profile&&grade.active&&bloom.active==high&&vignette.active==high&&
                data.antialiasing==(high?AntialiasingMode.SubpixelMorphologicalAntiAliasing:AntialiasingMode.FastApproximateAntialiasing)&&
                urp.shadowCascadeCount==(high?C.Visual.HighCascades:C.Visual.FastCascades);
        }
        public static int FxLimit=>High?C.Visual.HighFX:C.Visual.FastFX;
        public static float ShadowReach(float height)=>Mathf.Lerp(High?C.Visual.HighShadowNear:C.Visual.FastShadowNear,
            High?C.Visual.HighShadowFar:C.Visual.FastShadowFar,Mathf.InverseLerp(C.Closest,C.Visual.ShadowHorizon,height));
        static readonly int LookId=Shader.PropertyToID("_ExpeditionLook");
        readonly Camera cam;readonly Volume volume;readonly VolumeProfile original,profile;
        readonly UniversalRenderPipelineAsset urp;readonly Light sun;
        readonly Bloom bloom;readonly Vignette vignette;readonly ColorAdjustments grade;readonly Texture2D grain;
        public ExpeditionLook(Camera camera,string requested){
            cam=camera;urp=GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            sun=UnityEngine.Object.FindAnyObjectByType<Light>();volume=UnityEngine.Object.FindAnyObjectByType<Volume>();
            if(volume==null)volume=camera.gameObject.AddComponent<Volume>();
            original=volume.sharedProfile;profile=ScriptableObject.CreateInstance<VolumeProfile>();profile.name="North Channel optics";
            var tone=profile.Add<Tonemapping>(true);tone.mode.Override(TonemappingMode.ACES);
            grade=profile.Add<ColorAdjustments>(true);bloom=profile.Add<Bloom>(true);vignette=profile.Add<Vignette>(true);
            volume.isGlobal=true;volume.priority=100;volume.sharedProfile=profile;volume.weight=1;
            grain=SurfaceAtlas.Create();Shader.SetGlobalTexture("_ExpeditionGrain",grain);
            Configure(!string.Equals(requested,"performance",StringComparison.OrdinalIgnoreCase));
        }
        public void Configure(bool high){
            High=high;var data=cam.GetUniversalAdditionalCameraData();cam.allowHDR=true;data.renderPostProcessing=true;
            data.antialiasing=high?AntialiasingMode.SubpixelMorphologicalAntiAliasing:AntialiasingMode.FastApproximateAntialiasing;
            data.antialiasingQuality=AntialiasingQuality.High;
            bloom.active=high;bloom.intensity.Override(C.Visual.Bloom);bloom.threshold.Override(C.Visual.BloomThreshold);bloom.scatter.Override(C.Visual.BloomScatter);
            grade.postExposure.Override(C.Visual.Exposure);grade.contrast.Override(C.Visual.Contrast);grade.saturation.Override(C.Visual.Saturation);
            vignette.active=high;vignette.intensity.Override(C.Visual.Vignette);vignette.smoothness.Override(.68f);
            if(urp!=null){urp.shadowCascadeCount=high?C.Visual.HighCascades:C.Visual.FastCascades;urp.cascade4Split=C.Visual.CascadeSplits;urp.cascade2Split=C.Visual.CascadeSplits.y;
                urp.mainLightShadowmapResolution=high?C.Visual.HighShadowPx:C.Visual.FastShadowPx;urp.shadowDistance=ShadowReach(C.HomeHeight);}
            if(sun){sun.transform.rotation=Quaternion.Euler(C.Visual.SunPitch,C.Visual.SunYaw,0);sun.intensity=C.Visual.SunPower;sun.color=C.Visual.Sun;
                sun.shadows=high?LightShadows.Soft:LightShadows.Hard;sun.shadowStrength=C.Visual.SunShadow;RenderSettings.sun=sun;}
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=C.Visual.Sky;RenderSettings.ambientEquatorColor=C.Visual.Equator;RenderSettings.ambientGroundColor=C.Visual.Ground;
            Shader.SetGlobalVector("_ExpeditionSurface",new Vector4(C.Visual.ShoreFoamDepth,C.Visual.SurfPower,C.Visual.GrainReach,0));
            Shader.SetGlobalVector("_ExpeditionWeather",new Vector4(C.Visual.Wind,C.Visual.Wave,C.Visual.FogSoftCells,C.Visual.Haze));
        }
        public void Frame(float height,float clock){
            if(urp!=null)urp.shadowDistance=ShadowReach(height);
            Shader.SetGlobalVector(LookId,new Vector4(clock,height,High?1:0,Mathf.InverseLerp(160,8500,height)));
        }
        public void Dispose(){if(volume)volume.sharedProfile=original;foreach(var part in profile.components)UnityEngine.Object.Destroy(part);
            UnityEngine.Object.Destroy(profile);UnityEngine.Object.Destroy(grain);}
    }
    public static class SurfaceAtlas
    {
        static float Hash(int x,int y){unchecked{uint q=(uint)(x*374761393+y*668265263);q=(q^(q>>13))*1274126177u;return (q^(q>>16))*(1f/4294967295f);}}
        static float Periodic(float u,float v,int freq){
            float a=u*freq,b=v*freq;int x=Mathf.FloorToInt(a),y=Mathf.FloorToInt(b);a-=x;b-=y;a=a*a*(3-2*a);b=b*b*(3-2*b);
            int i=x%freq,j=y%freq,k=(i+1)%freq,l=(j+1)%freq;
            return Mathf.Lerp(Mathf.Lerp(Hash(i,j),Hash(k,j),a),Mathf.Lerp(Hash(i,l),Hash(k,l),a),b);
        }
        public static Texture2D Create(){
            int n=C.Visual.GrainSize;var t=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="Procedural wind, strata and grain",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};
            var pixels=new Color32[n*n];for(int z=0;z<n;z++)for(int x=0;x<n;x++){float u=(x+.5f)/n,v=(z+.5f)/n;
                float f=Periodic(u,v,4)*.54f+Periodic(u,v,9)*.26f+Periodic(u,v,22)*.14f+Periodic(u,v,49)*.06f;
                float crag=1-Mathf.Abs(2*Periodic(u,v,13)-1),small=Periodic(u,v,43)*.55f+Hash(x,z)*.45f;
                pixels[z*n+x]=new Color(f,crag,small,Periodic(u,v,7));}
            t.SetPixels32(pixels);t.Apply(true,true);return t;
        }
        public static Texture2D Biome(BattleMap m){
            int n=Math.Min(C.Visual.ControlMax,m.N);var pixels=new Color32[n*n];
            foreach(var prop in m.Props){int x=(int)(prop.P.x*n/m.Size),z=(int)(prop.P.y*n/m.Size);
                for(int dz=-2;dz<=2;dz++)for(int dx=-2;dx<=2;dx++){int a=x+dx,b=z+dz;if((uint)a>=n||(uint)b>=n)continue;
                    int add=Mathf.Max(0,86-19*(dx*dx+dz*dz));ref Color32 pixel=ref pixels[b*n+a];
                    if(prop.Shape<2)pixel.g=(byte)Math.Min(255,pixel.g+add);else pixel.r=(byte)Math.Min(255,pixel.r+add);}}
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true,true){name="Surveyed canopy and outcrop density",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            t.SetPixels32(pixels);t.Apply(true,true);return t;
        }
    }
}
