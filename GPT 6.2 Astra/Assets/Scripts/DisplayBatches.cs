using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    // One instancing bucket per mesh/material pair, shared by every visible entity.
    internal sealed class DisplayBatches:IDisposable
    {
        readonly Mesh[] mesh;readonly Matrix4x4[][] matrices;readonly RenderParams[] render;readonly int[] used;
        public int Draws;public DisplayBatches(int size){mesh=new Mesh[size];matrices=new Matrix4x4[size][];render=new RenderParams[size];used=new int[size];}
        public void Bind(int key,Mesh shape,Material material,Camera cam,Bounds bounds){
            if(!shape)return;mesh[key]=shape;matrices[key]=new Matrix4x4[511];render[key]=new RenderParams(material){
                camera=cam,worldBounds=bounds,lightProbeUsage=LightProbeUsage.Off,receiveShadows=true,shadowCastingMode=ShadowCastingMode.Off};}
        public void Shadows(bool active){var mode=active?ShadowCastingMode.On:ShadowCastingMode.Off;for(int i=0;i<render.Length;i++)render[i].shadowCastingMode=mode;}
        public void Add(int key,Vector3 p,Quaternion q,Vector3 s){
            if(!mesh[key])return;matrices[key][used[key]++]=Matrix4x4.TRS(p,q,s);if(used[key]==matrices[key].Length)Flush(key);}
        void Flush(int key){if(used[key]==0)return;Graphics.RenderMeshInstanced(render[key],mesh[key],0,matrices[key],used[key]);used[key]=0;Draws++;}
        public int Finish(){for(int i=0;i<mesh.Length;i++)Flush(i);int n=Draws;Draws=0;return n;}
        public void Dispose(){Array.Clear(mesh,0,mesh.Length);}
    }
    internal enum Optic {Contact,Smoke,Spark,Flash,Tracer,Fire,Shock,Wake,Scorch,Select,Blue,Red,Gold,Move,Attack,Guard,Patrol,Flag,Dust,Splash,Exhaust}
    internal sealed class OpticalPool:IDisposable
    {
        readonly DisplayBatches batches;readonly Material[] materials;readonly Mesh quad,patch;
        readonly CameraRig rig;int cosmetics,fx;public int Peak{get;private set;}
        static readonly float[] shapes={0,1,2,2,3,4,5,6,9,7,7,7,7,8,11,12,13,10,1,1,1};
        static readonly Color32[] colors={new Color32(25,32,33,120),new Color32(92,99,101,153),new Color32(255,196,113,248),new Color32(255,222,155,255),new Color32(255,194,105,252),
            new Color32(252,110,39,241),new Color32(213,177,111,146),new Color32(168,214,209,144),new Color32(54,45,41,132),
            new Color32(203,248,173,246),new Color32(65,206,246,235),new Color32(254,104,83,240),new Color32(240,184,89,230),new Color32(130,227,214,233),
            new Color32(255,112,78,244),new Color32(118,186,251,236),new Color32(221,193,109,242),new Color32(154,220,230,249),new Color32(175,157,121,152),new Color32(208,235,227,204),new Color32(157,188,204,124)};
        static Mesh Grid(int n){
            var verts=new Vector3[(n+1)*(n+1)];var uv=new Vector2[verts.Length];var idx=new int[n*n*6];int k=0;
            for(int y=0;y<=n;y++)for(int x=0;x<=n;x++){int a=y*(n+1)+x;uv[a]=new Vector2((float)x/n,(float)y/n);verts[a]=new Vector3(uv[a].x*2-1,uv[a].y*2-1,0);
                if(x<n&&y<n){idx[k++]=a;idx[k++]=a+n+1;idx[k++]=a+1;idx[k++]=a+1;idx[k++]=a+n+1;idx[k++]=a+n+2;}}
            var m=new Mesh{name="Optical stamp "+n};m.vertices=verts;m.uv=uv;m.triangles=idx;m.RecalculateBounds();return m;}
        public OpticalPool(CameraRig camera,Bounds bounds){rig=camera;quad=Grid(1);patch=Grid(5);batches=new DisplayBatches(shapes.Length);materials=new Material[shapes.Length];
            Shader shader=Resources.Load<Shader>("FieldEffects");for(int i=0;i<shapes.Length;i++){var type=(Optic)i;
                bool projected=type==Optic.Contact||type==Optic.Scorch||type==Optic.Shock||type==Optic.Wake||type>=Optic.Select&&type<=Optic.Patrol;
                var m=new Material(shader){enableInstancing=true,name=type.ToString()};m.SetColor("_Tint",colors[i]);m.SetFloat("_Shape",shapes[i]);m.SetFloat("_Project",projected?type==Optic.Contact?1:2:0);
                m.renderQueue=type==Optic.Contact||type==Optic.Scorch?2980:projected?2990:3000+i;materials[i]=m;batches.Bind(i,projected?patch:quad,m,rig.Cam,bounds);}}
        public void Begin(){fx=cosmetics=0;}
        internal int ProbeBudget(){Begin();int n=0;while(Space(false))n++;Begin();return n;}
        bool Space(bool decoration){int cap=ExpeditionLook.FxLimit;if(fx>=cap||decoration&&cosmetics>=cap/3)return false;if(decoration)cosmetics++;fx++;Peak=Math.Max(Peak,fx);return true;}
        public void Ground(Optic type,Vector3 p,float heading,float width,float length,bool feedback=false){
            if(!feedback&&!Space(type==Optic.Contact||type==Optic.Wake))return;
            batches.Add((int)type,p,Quaternion.Euler(90,heading,0),new Vector3(width,length,1));}
        public void Puff(Optic type,Vector3 p,float size,float tall=1,bool decoration=false){
            if(!Space(decoration))return;batches.Add((int)type,p,rig.Cam.transform.rotation,new Vector3(size,size*tall,1));}
        public void Trail(Optic type,Vector3 from,Vector3 to,float width){
            if(!Space(false))return;Vector3 dir=to-from;if(dir.sqrMagnitude<.003f)return;
            Vector3 right=Vector3.Cross(rig.Cam.transform.forward,dir.normalized);if(right.sqrMagnitude<.001f)right=rig.Cam.transform.right;
            var q=Quaternion.LookRotation(Vector3.Cross(right,dir).normalized,dir.normalized);batches.Add((int)type,(from+to)*.5f,q,new Vector3(width,dir.magnitude*.5f,1));}
        public int Finish()=>batches.Finish();
        public void Dispose(){batches.Dispose();foreach(var m in materials)UnityEngine.Object.Destroy(m);UnityEngine.Object.Destroy(quad);UnityEngine.Object.Destroy(patch);}
    }
}
