using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    public sealed class BattleRenderer:IDisposable
    {
        const int BlueDot=36,RedDot=37,Tree=38,CheapTree=50,Grass=54,Ore=55,Memory=56,GoodGhost=57,BadGhost=58,DeadUnit=59,Total=DeadUnit+C.Types;
        readonly World w;readonly CameraRig rig;readonly Selection selection;readonly Economy economy;readonly TerrainView terrain;readonly RouteOverlay routes;
        readonly Mesh[] meshes=new Mesh[Total],units=new Mesh[C.Types];readonly Material[] mats=new Material[12];readonly Material ground,sky,oldSky;
        readonly Texture2D fog,biome,elevation;readonly DisplayBatches batches;readonly HangarDisplay hangar;readonly OpticalPool optics;readonly BattleOptics combat;
        readonly Vector2[] remembered=new Vector2[2*C.BuildingCap];readonly int[] memoryKey=new int[2*C.BuildingCap];readonly Kind[] memoryKind=new Kind[2*C.BuildingCap];int memories;
        readonly HashSet<(int,int,Order)> marked=new HashSet<(int,int,Order)>();
        float upload,clip,iconScale;Vector2 view;readonly Bounds bounds;
        static readonly int MapId=Shader.PropertyToID("_WarMapSize"),FogId=Shader.PropertyToID("_WarFog"),RevealId=Shader.PropertyToID("_WarReveal");
        public int PeakEffects=>optics.Peak;
        internal int ProbeEffectBudget()=>optics.ProbeBudget();
        public BattleRenderer(World world,CameraRig camera,Selection select,Economy econ){
            w=world;rig=camera;selection=select;economy=econ;terrain=new TerrainView(w.Map);bounds=new Bounds(new Vector3(w.Map.Size*.5f,160,w.Map.Size*.5f),new Vector3(w.Map.Size+1600,1800,w.Map.Size+1600));
            routes=new RouteOverlay(w,select,rig.Cam);batches=new DisplayBatches(Total);
            var shader=Resources.Load<Shader>("WarSurface");Color[] palette={C.Visual.Blue,C.Visual.Red,new Color(.22f,.78f,1),new Color(1,.35f,.23f),Color.white,
                Color.white,new Color(.39f,.47f,.49f),new Color(.22f,1,.6f),new Color(1,.18f,.10f),new Color(.22f,.19f,.16f),Color.white,Color.white};
            for(int i=0;i<mats.Length;i++){mats[i]=new Material(shader){enableInstancing=true};mats[i].SetColor("_TeamColor",palette[i]);
                mats[i].SetFloat("_Mode",i==2||i==3?2:i==4?3:i==7||i==8?5:i==6||i==9?4:0);}
            ground=new Material(shader){name="North Channel terrain and shelf"};ground.SetFloat("_Mode",1);
            oldSky=RenderSettings.skybox;sky=new Material(Resources.Load<Shader>("FieldSky"));RenderSettings.skybox=sky;rig.Cam.clearFlags=CameraClearFlags.Skybox;
            void Bind(int i,Mesh m,int material){meshes[i]=m;batches.Bind(i,m,mats[material],rig.Cam,bounds);}
            for(int k=0;k<C.Types;k++){units[k]=Models.Unit((Kind)k);for(int t=0;t<2;t++)Bind(k+t*C.Types,units[k],t);Bind(DeadUnit+k,units[k],9);}
            var dot=Models.Marker(false);Bind(BlueDot,dot,2);Bind(RedDot,dot,3);
            for(int shape=0;shape<4;shape++){for(int v=0;v<3;v++)Bind(Tree+shape*3+v,CoastalFlora.Prop(shape,v),4);Bind(CheapTree+shape,Models.Prop(shape),4);}
            Bind(Grass,CoastalFlora.Scatter(),4);Bind(Ore,CoastalFlora.Ore(),10);
            optics=new OpticalPool(rig,bounds);hangar=new HangarDisplay(w,econ,rig,optics,mats,bounds);combat=new BattleOptics(w,rig,optics);
            fog=new Texture2D(w.Fog.N,w.Fog.N,TextureFormat.R8,false,true){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            biome=SurfaceAtlas.Biome(w.Map);int n=w.Map.N+1;elevation=new Texture2D(n,n,TextureFormat.RFloat,false,true){filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            elevation.SetPixelData(w.Map.Heights,0);elevation.Apply(false,true);Shader.SetGlobalTexture("_ExpeditionElevation",elevation);Shader.SetGlobalFloat("_ElevationSize",n);
            Shader.SetGlobalTexture("_ExpeditionBiome",biome);Shader.SetGlobalTexture(FogId,fog);Shader.SetGlobalFloat(MapId,w.Map.Size);
        }
        static Vector3 Point(Vector2 p,float y)=>new Vector3(p.x,y,p.y);
        bool InView(Vector2 p,float extra=0)=>Mathf.Abs(p.x-view.x)<=clip+extra&&Mathf.Abs(p.y-view.y)<=clip+extra;
        void Put(int key,Vector2 p,float y,float angle,float scale)=>batches.Add(key,Point(p,y),Quaternion.Euler(0,angle,0),Vector3.one*scale);
        public void UpdateFogTexture(){if(Time.unscaledTime<upload)return;fog.SetPixelData(w.Fog.Pixels[0],0);fog.Apply(false,false);upload=Time.unscaledTime+C.FogUpload;}
        public int Draw(float interpolation,bool clean,float time=-1){
            if(time<0)time=Time.time;float height=rig.Height,dt=Mathf.Min(Time.unscaledDeltaTime,.08f);int draws=0;
            view=rig.Focus;clip=rig.Cam.orthographicSize*Mathf.Sqrt(1+rig.Cam.aspect*rig.Cam.aspect)/Mathf.Max(.13f,Mathf.Sin(rig.Cam.transform.eulerAngles.x*Mathf.Deg2Rad))+90;
            iconScale=rig.Cam.orthographicSize*C.FarDots/Mathf.Max(1,Screen.height);Shader.SetGlobalFloat(RevealId,w.Fog.Reveal?1:0);
            bool shadows=height<C.Visual.ShadowHorizon;batches.Shadows(shadows);hangar.Shadows(shadows);optics.Begin();
            var parms=new RenderParams(ground){worldBounds=bounds,camera=rig.Cam,receiveShadows=true,lightProbeUsage=LightProbeUsage.Off};
            if(height>w.Map.Size*C.Art.Overview){Graphics.RenderMesh(parms,terrain.Overview,0,Matrix4x4.identity);draws++;}
            else foreach(var tile in terrain.Tiles){if(!InView(tile.Centre,C.NavChunk*C.NavCell*.75f))continue;
                Graphics.RenderMesh(parms,tile.Near,0,Matrix4x4.identity);draws++;if(height>(ExpeditionLook.High?C.Visual.HighProps:C.Visual.FastProps))continue;
                for(int j=0;j<tile.Props.Count;j++){int id=tile.Props[j];ref Prop p=ref w.Map.Props[id];if(!InView(p.P)||!w.Fog.Reveal&&!w.Fog.Explored(0,p.P))continue;
                    int key=height<(ExpeditionLook.High?C.Visual.HighRichProps:C.Visual.FastRichProps)?Tree+p.Shape*3+id%3:CheapTree+p.Shape;
                    Put(key,p.P,w.Map.Height(p.P),p.Angle,p.Scale);}}
            if(height<C.Visual.ScatterZoom)Scatter();
            float pixel=Screen.height/(2*rig.Cam.orthographicSize);int inspected=selection.Inspected;
            for(int i=0;i<w.S.Alive;i++){int id=w.S.Live[i];ref Entity e=ref w.S.E[id];if(!InView(e.P)||e.Team==1&&!w.Fog.Display(e.P))continue;
                Vector2 p=Vector2.Lerp(e.Previous,e.P,interpolation);ref readonly Spec spec=ref C.S(e.Kind);float floor=Mathf.Max(0,w.Map.Height(p)),y=floor;
                if(spec.Domain==Domain.Air)y+=C.Cruise;float pixels=spec.Radius*pixel;Vector3 pos=Point(p,y);
                if(spec.Radius<iconScale*.95f){Put(e.Team==0?BlueDot:RedDot,p,y+spec.Radius*.30f,e.Heading,iconScale*C.Visual.IconBoost);}
                else if(ExpeditionLook.RichModel(pixels)){hangar.Unit(id,e,pos,time,dt,pixels);}
                else{float scale=e.Complete||econSite(id)==null?1:.33f+.67f*econSite(id).Progress;Put((int)e.Kind+e.Team*C.Types,p,y,e.Heading,scale);}
                if(height<C.Visual.ShadowHorizon&&pixels>3){
                    Vector3 at=pos;if(spec.Domain==Domain.Air){at.x+=C.Cruise*.37f;at.z-=C.Cruise*.32f;}
                    optics.Ground(Optic.Contact,at,e.Heading,spec.Radius*1.19f,spec.Radius*(spec.Domain==Domain.Naval?1.8f:1.25f));
                    if(spec.Domain==Domain.Naval&&e.Moving){Vector3 stern=pos-Quaternion.Euler(0,e.Heading,0)*Vector3.forward*spec.Radius*2.5f;
                        optics.Ground(Optic.Wake,stern,e.Heading+180,spec.Radius*1.56f,spec.Radius*2.44f);}}
                if(!clean&&(selection.Chosen[id]||id==inspected)){float r=Mathf.Max(spec.Radius*1.44f,iconScale*1.36f);
                    optics.Ground(id==inspected?Optic.Red:Optic.Select,pos,0,r,r,true);}
            }
            draws+=Structures();Fields(clean,height);
            combat.Draw(clip);
            for(int j=0;j<w.Guns.BurstCount;j++){ref Burst b=ref w.Guns.Bursts[j];if(!b.Wreck||!InView(b.P)||!w.Fog.Display(b.P)||height>C.Visual.CloseFX)continue;
                float f=b.Age/b.Life,y=Mathf.Max(0,w.Map.Height(b.P));Domain d=C.S(b.Kind).Domain;if(d==Domain.Air)y+=C.Cruise*(1-Mathf.Clamp01(f*3));if(d==Domain.Naval)y-=f*10;
                batches.Add(DeadUnit+(int)b.Kind,Point(b.P,y),Quaternion.Euler(d==Domain.Air?f*53:0,b.Heading+f*12,d==Domain.Naval?f*17:0),Vector3.one*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.68f,1,f))));}
            if(!clean){if(selection.Build>=0){Kind k=(Kind)selection.Build;bool ok=economy.CanPlace(k,0,rig.Ground(selection.Pointer),false,out var snapped,out _);
                    draws+=Single(units[(int)k],mats[ok?7:8],snapped,0);}
                draws+=routes.Draw();Orders();}
            return draws+batches.Finish()+hangar.Submit()+optics.Finish();
        }
        Site econSite(int id)=>economy.Sites[id];
        int Single(Mesh mesh,Material material,Vector2 p,float angle){
            var rp=new RenderParams(material){worldBounds=bounds,camera=rig.Cam,lightProbeUsage=LightProbeUsage.Off};
            Graphics.RenderMesh(rp,mesh,0,Matrix4x4.TRS(Point(p,Mathf.Max(0,w.Map.Height(p))),Quaternion.Euler(0,angle,0),Vector3.one));return 1;}
        int Structures(){
            int draws=0;for(int j=memories-1;j>=0;j--){if(w.Fog.Display(remembered[j])){if(w.S.Resolve(memoryKey[j])<0){int last=--memories;remembered[j]=remembered[last];memoryKind[j]=memoryKind[last];memoryKey[j]=memoryKey[last];}continue;}
                if(InView(remembered[j]))draws+=Single(units[(int)memoryKind[j]],mats[6],remembered[j],0);}
            for(int j=0;j<w.S.BuildingCount;j++){int id=w.S.Buildings[j];ref Entity e=ref w.S.E[id];if(e.Team==0||!w.Fog.Visible(0,e.P))continue;int key=w.S.Key(id);bool known=false;
                for(int k=0;k<memories;k++)if(memoryKey[k]==key){known=true;break;}if(!known&&memories<memoryKey.Length){memoryKey[memories]=key;remembered[memories]=e.P;memoryKind[memories++]=e.Kind;}}
            return draws;
        }
        void Fields(bool clean,float h){
            for(int i=0;i<w.Map.Fields.Length;i++){ref Deposit f=ref w.Map.Fields[i];if(!InView(f.P)||!w.Fog.Reveal&&!w.Fog.Explored(0,f.P))continue;
                Vector3 pos=Point(f.P,Mathf.Max(0,w.Map.Height(f.P)));if(f.Extractor<0&&h<C.Visual.OreRange)Put(Ore,f.P,pos.y,i*39,1);
                if(clean)continue;float r=Mathf.Max(13,iconScale*1.70f);Optic owner=f.Owner<0||!w.Fog.Display(f.P)?Optic.Gold:f.Owner==0?Optic.Blue:Optic.Red;
                optics.Ground(owner,pos,0,r,r,true);
                if(f.Progress>0&&w.Fog.Display(f.P)){int ticks=Mathf.CeilToInt(f.Progress/C.CaptureTime*16);for(int j=0;j<ticks;j++){
                    float a=j*Mathf.PI/8;Vector3 q=pos+new Vector3(Mathf.Sin(a)*r,0,Mathf.Cos(a)*r);optics.Ground(f.Claimant==0?Optic.Blue:Optic.Red,q,0,r*.11f,r*.11f,true);}}}
        }
        void Orders(){marked.Clear();for(int i=0;i<Math.Min(48,selection.Count);i++){int id=selection.Ids[i];ref Entity e=ref w.S.E[id];
            if(C.Factory(e.Kind)&&economy.Sites[id]!=null){Vector2 r=economy.Sites[id].Rally;float z=Mathf.Max(2.4f,iconScale*1.65f);optics.Puff(Optic.Flag,Point(r,Mathf.Max(0,w.Map.Height(r))+z),z,1.4f);continue;}
            for(int j=-1;j<e.QCount;j++){var order=j<0?e.Job:w.S.Queued(id,j);if(order.Mode==Order.Idle||order.Mode==Order.Stop||order.Mode==Order.Hold)continue;
                Vector2 p=order.Point;if(!marked.Add((Mathf.RoundToInt(p.x),Mathf.RoundToInt(p.y),order.Mode)))continue;
                float z=Mathf.Max(3.6f,iconScale*2.15f);var type=order.Mode==Order.Patrol?Optic.Patrol:order.Mode==Order.Guard?Optic.Guard:order.Mode==Order.Move?Optic.Move:Optic.Attack;
                optics.Ground(type,Point(p,0),Time.time*19,z,z,true);}}}
        void Scatter(){
            int n=ExpeditionLook.High?C.Visual.HighScatter:C.Visual.FastScatter,row=Mathf.FloorToInt(Mathf.Sqrt(n));
            float step=C.Visual.ScatterSpacing;int startX=Mathf.FloorToInt(view.x/step)-row/2,startZ=Mathf.FloorToInt(view.y/step)-row/2;
            for(int z=0;z<row;z++)for(int x=0;x<row;x++){int a=startX+x,b=startZ+z;uint h=unchecked((uint)a*2654435761u+(uint)b*2246822519u);h^=h>>16;h=unchecked(h*2146121005u);h^=h>>15;
                if((h>>16)/65535f>C.Visual.ScatterCoverage)continue;float rx=(h&255)/255f,rz=(h>>8&255)/255f;
                Vector2 p=new Vector2((a+rx)*step,(b+rz)*step);if(p.x<0||p.y<0||p.x>w.Map.Size||p.y>w.Map.Size||!w.Fog.Reveal&&!w.Fog.Explored(0,p))continue;
                float y=w.Map.Height(p);if(y<C.Visual.ScatterMinimumHeight||w.Map.Blocks[w.Map.Cell(p)]!=0)continue;Put(Grass,p,y-.03f,rx*360,.39f+rz*.90f);}}
        public void Dispose(){routes.Dispose();terrain.Dispose();combat.Dispose();optics.Dispose();hangar.Dispose();batches.Dispose();foreach(var m in units)UnityEngine.Object.Destroy(m);
            for(int i=Tree;i<=Ore;i++)UnityEngine.Object.Destroy(meshes[i]);UnityEngine.Object.Destroy(meshes[BlueDot]);foreach(var m in mats)UnityEngine.Object.Destroy(m);
            UnityEngine.Object.Destroy(ground);UnityEngine.Object.Destroy(fog);UnityEngine.Object.Destroy(biome);UnityEngine.Object.Destroy(elevation);
            RenderSettings.skybox=oldSky;UnityEngine.Object.Destroy(sky);}
    }
}
