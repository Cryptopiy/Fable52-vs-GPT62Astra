using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarStrategy
{
    internal sealed class FieldIcons:IDisposable
    {
        readonly Texture2D[] cache=new Texture2D[C.Types+8];
        struct Face{public Vector3 A,B,C;public Color32 Paint;}
        public Texture2D Get(int index){
            if(index<0||index>=cache.Length)return null;
            if(!cache[index])cache[index]=index<C.Types?Portrait((Kind)index):OrderGlyph((Order)(index-C.Types));
            return cache[index];
        }
        static Texture2D AtlasTile(string name,Color32[] colors,int n){
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true){name=name,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            t.SetPixels32(colors);t.Apply(true,true);return t;
        }
        static Texture2D Portrait(Kind kind){
            const int n=112;var faces=new List<Face>();Vector3 eye=new Vector3(.77f,.68f,.98f).normalized,right=Vector3.Cross(Vector3.up,eye).normalized,up=Vector3.Cross(eye,right);
            var sun=new Vector3(-.48f,.86f,.44f).normalized;Vector2 low=Vector2.one*float.MaxValue,high=-low;
            void Part(Mesh mesh,Vector3 position){if(!mesh)return;var verts=mesh.vertices;var tris=mesh.triangles;var paints=mesh.colors32;
                for(int j=0;j<tris.Length;j+=3){Vector3 a=verts[tris[j]]+position,b=verts[tris[j+1]]+position,c=verts[tris[j+2]]+position;
                    Vector3 normal=Vector3.Cross(b-a,c-a).normalized;if(Vector3.Dot(normal,eye)<-.04f)continue;
                    Color32 id=paints[tris[j]];Color color=id.a<20?(Color)C.Visual.Blue:(Color)id;
                    float l=.62f+.53f*Mathf.Clamp01(Vector3.Dot(normal,sun))+.14f*normal.y;
                    if(id.a>=30&&id.a<80)l=1.42f;color=new Color(color.r*l,color.g*l,color.b*l,1);
                    Vector3 Project(Vector3 p)=>new Vector3(Vector3.Dot(p,right),Vector3.Dot(p,up),Vector3.Dot(p,eye));
                    a=Project(a);b=Project(b);c=Project(c);
                    low=Vector2.Min(low,Vector2.Min(a,Vector2.Min(b,c)));high=Vector2.Max(high,Vector2.Max(a,Vector2.Max(b,c)));faces.Add(new Face{A=a,B=b,C=c,Paint=color});}
                UnityEngine.Object.Destroy(mesh);}
            Part(Workshop.Body(kind),Vector3.zero);
            Vector3 mount=C.Building(kind)?Architecture.Mechanism(kind,C.S(kind).Radius):new Vector3(0,Workshop.MountY(kind),C.S(kind).Domain==Domain.Naval?C.S(kind).Radius*.9f:0);
            Part(Workshop.Mount(kind),mount);float scale=(n-8)/Mathf.Max(1,Mathf.Max(high.x-low.x,high.y-low.y));Vector2 center=(high+low)*.5f;
            var output=new Color32[n*n];var depth=new float[n*n];Array.Fill(depth,float.MinValue);
            Vector3 Map(Vector3 p)=>new Vector3((p.x-center.x)*scale+n*.5f,(p.y-center.y)*scale+n*.5f,p.z);
            float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
            foreach(var f in faces){Vector3 a=Map(f.A),b=Map(f.B),c=Map(f.C);Vector2 ab=b-a,ac=c-a;float area=Cross(ab,ac);if(Mathf.Abs(area)<.001f)continue;
                int x0=Mathf.Max(0,(int)Mathf.Min(a.x,Mathf.Min(b.x,c.x))),x1=Mathf.Min(n-1,Mathf.CeilToInt(Mathf.Max(a.x,Mathf.Max(b.x,c.x))));
                int y0=Mathf.Max(0,(int)Mathf.Min(a.y,Mathf.Min(b.y,c.y))),y1=Mathf.Min(n-1,Mathf.CeilToInt(Mathf.Max(a.y,Mathf.Max(b.y,c.y))));
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){Vector2 d=new Vector2(x+.5f-a.x,y+.5f-a.y);float u=Cross(d,ac)/area,v=Cross(ab,d)/area;
                    if(u<0||v<0||u+v>1)continue;float z=a.z+u*(b.z-a.z)+v*(c.z-a.z);int at=y*n+x;if(depth[at]>=z)continue;depth[at]=z;output[at]=f.Paint;}}
            return AtlasTile(C.S(kind).Name+" illustrated plate",output,n);
        }
        static Texture2D OrderGlyph(Order order){
            const int n=64;var pixels=new Color32[n*n];for(int y=0;y<n;y++)for(int x=0;x<n;x++){Vector2 p=new Vector2((x+.5f)/n*2-1,(y+.5f)/n*2-1);float d=2;
                void Line(float ax,float ay,float bx,float by){Vector2 a=new Vector2(ax,ay),v=new Vector2(bx-ax,by-ay);
                    d=Mathf.Min(d,(p-a-v*Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude)).magnitude);}
                void Ring(float radius){d=Mathf.Min(d,Mathf.Abs(p.magnitude-radius));}
                switch(order){
                    case Order.Move:Line(-.70f,-.47f,.58f,.48f);Line(.03f,.48f,.58f,.48f);Line(.58f,.48f,.50f,-.08f);break;
                    case Order.Attack:case Order.AttackMove:Ring(.44f);Line(-.79f,0,-.25f,0);Line(.25f,0,.79f,0);Line(0,.25f,0,.78f);Line(0,-.25f,0,-.78f);break;
                    case Order.Guard:Line(-.58f,.54f,.58f,.54f);Line(.58f,.54f,.48f,-.13f);Line(.48f,-.13f,0,-.66f);Line(0,-.66f,-.48f,-.13f);Line(-.48f,-.13f,-.58f,.54f);break;
                    case Order.Patrol:Ring(.52f);Line(-.62f,.02f,-.26f,.22f);Line(.60f,-.02f,.28f,-.20f);break;
                    case Order.Stop:for(int i=0;i<8;i++){float a=(i+.5f)*Mathf.PI/4,b=a+Mathf.PI/4;Line(.59f*Mathf.Cos(a),.59f*Mathf.Sin(a),.59f*Mathf.Cos(b),.59f*Mathf.Sin(b));}break;
                    default:Line(-.38f,-.61f,-.38f,.61f);Line(.38f,-.61f,.38f,.61f);Line(-.61f,-.61f,.61f,-.61f);break;}
                pixels[y*n+x]=new Color(.82f,.88f,.82f,Mathf.Clamp01((.078f-d)*28));}
            return AtlasTile(order+" field symbol",pixels,n);
        }
        public void Dispose(){foreach(var t in cache)if(t)UnityEngine.Object.Destroy(t);}
    }
}
