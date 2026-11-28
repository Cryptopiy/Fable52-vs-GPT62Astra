using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    public sealed class RouteOverlay:IDisposable
    {
        sealed class Buffer
        {
            public readonly List<Mesh> Meshes=new List<Mesh>();public int Used;
            public void Dispose(){foreach(Mesh m in Meshes)UnityEngine.Object.Destroy(m);}
        }
        Buffer front=new Buffer(),back=new Buffer();
        readonly Vector3[] vertices=new Vector3[C.RouteChunk*2];readonly int[] indices=new int[C.RouteChunk*2];
        readonly HashSet<(Vector2,Vector2)> edges=new HashSet<(Vector2,Vector2)>();
        readonly World w;readonly Selection selection;readonly Material material;RenderParams render;
        int cursor,used,selectionVersion=-1;float next;bool building;
        public RouteOverlay(World world,Selection select,Camera camera){
            w=world;selection=select;material=new Material(Resources.Load<Shader>("OrderLines"));
            render=new RenderParams(material){camera=camera,shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false,lightProbeUsage=LightProbeUsage.Off};
            for(int i=0;i<indices.Length;i++)indices[i]=i;
        }
        void Flush(){
            if(used==0)return;
            if(back.Used==back.Meshes.Count){var created=new Mesh{name="Selected order lines"};created.MarkDynamic();back.Meshes.Add(created);}
            var mesh=back.Meshes[back.Used++];mesh.Clear(false);mesh.SetVertices(vertices,0,used);
            mesh.SetIndices(indices,0,used,MeshTopology.Lines,0,true);used=0;
        }
        void Edge(Vector2 a,Vector2 b){
            // Group members share most waypoints. Identical world-space edges need a single line.
            if(a==b||!edges.Add((a,b)))return;
            vertices[used++]=new Vector3(a.x,Mathf.Max(0,w.Map.Height(a))+1,a.y);
            vertices[used++]=new Vector3(b.x,Mathf.Max(0,w.Map.Height(b))+1,b.y);if(used==vertices.Length)Flush();
        }
        public int Draw(){
            if(selection.Count==0){front.Used=0;building=false;return 0;}
            if(selectionVersion!=selection.Version){front.Used=0;building=false;next=0;selectionVersion=selection.Version;}
            if(!building&&Time.unscaledTime>=next){building=true;cursor=used=back.Used=0;edges.Clear();}
            if(building){long start=Timer.Now;
                while(cursor<selection.Count){int id=selection.Ids[cursor++];ref Entity u=ref w.S.E[id];
                    if(u.QCount>0){Vector2 a=u.P,b=u.Job.Point;Edge(a,b);
                        for(int j=0;j<u.QCount;j++){a=b;b=w.S.Queued(id,j).Point;Edge(a,b);}}
                    if((cursor&15)==0&&Timer.Since(start)>=C.RouteBudgetMs)break;}
                if(cursor>=selection.Count){Flush();var swap=front;front=back;back=swap;building=false;next=Time.unscaledTime+C.RouteRefresh;}}
            for(int i=0;i<front.Used;i++){var m=front.Meshes[i];render.worldBounds=m.bounds;Graphics.RenderMesh(render,m,0,Matrix4x4.identity);}
            return front.Used;
        }
        public void Dispose(){front.Dispose();back.Dispose();UnityEngine.Object.Destroy(material);}
    }
}
