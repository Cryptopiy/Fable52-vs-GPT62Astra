using System.Collections.Generic;
using UnityEngine;

namespace WarStrategy
{
    public sealed class MeshPen
    {
        readonly List<Vector3> v=new List<Vector3>(),norm=new List<Vector3>();readonly List<Color32> cols=new List<Color32>();readonly List<int> tris=new List<int>();
        public void Tri(Vector3 a,Vector3 b,Vector3 c,Color32 color){int j=v.Count;Vector3 n=Vector3.Cross(b-a,c-a).normalized;
            v.Add(a);v.Add(b);v.Add(c);for(int i=0;i<3;i++){cols.Add(color);norm.Add(n);tris.Add(j+i);}}
        public void Loft(float x,float z,float bottom,float top,Vector2[] shape,float taper,Color32 col,float shift=0){
            Vector3 p=new Vector3(x,bottom,z),q=new Vector3(x,top,z+shift);
            for(int i=0;i<shape.Length;i++){var a=shape[i];var b=shape[(i+1)%shape.Length];Vector3 va=new Vector3(a.x,0,a.y),vb=new Vector3(b.x,0,b.y);
                Tri(q,q+va*taper,q+vb*taper,col);Tri(p+va,p+vb,q+va*taper,col);Tri(q+va*taper,p+vb,q+vb*taper,col);}
        }
        public void Box(float x,float z,float y,float w,float l,float h,Color32 col,float taper=1){
            Loft(x,z,y,y+h,new[]{new Vector2(-w/2,-l/2),new Vector2(-w/2,l/2),new Vector2(w/2,l/2),new Vector2(w/2,-l/2)},taper,col);}
        public void Tube(float x,float z,float y,float r,float h,int sides,Color32 col,float taper=1){
            var shape=new Vector2[sides];for(int i=0;i<sides;i++){float a=-i*Mathf.PI*2/sides;shape[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r;}
            Loft(x,z,y,y+h,shape,taper,col);}
        public Mesh Finish(string name){Mesh m=new Mesh{name=name};m.SetVertices(v);m.SetNormals(norm);m.SetColors(cols);m.SetTriangles(tris,0);m.RecalculateBounds();return m;}
    }
    public static class Models
    {
        static readonly Color32 Hull=new Color32(246,246,246,0),Panel=new Color32(176,190,194,255),Dark=new Color32(49,65,72,255),
            Black=new Color32(29,42,49,255),Glass=new Color32(112,213,221,255),Lamp=new Color32(250,188,77,255),Tire=new Color32(42,49,49,255);
        public static Mesh Unit(Kind k){
            MeshPen b=new MeshPen();
            void Wheel(float x,float z,float r){b.Box(x,z,.2f,.95f,r*1.55f,r,Tire,.85f);b.Box(x*1.06f,z,.5f,1,r*.65f,r*.4f,Panel);}
            void Turret(float x,float z,float y,float r,float barrel){b.Tube(x,z,y,r,r*.68f,8,Hull,.78f);b.Box(x,z+barrel*.5f,y+r*.41f,r*.39f,barrel,r*.34f,Dark);}
            void Wing(float y,float span,float len,float back,Color32 c){var shape=new[]{new Vector2(0,len),new Vector2(span,back),new Vector2(span,back-1),
                    new Vector2(1,-len*.32f),new Vector2(-1,-len*.32f),new Vector2(-span,back-1),new Vector2(-span,back)};
                System.Array.Reverse(shape);b.Loft(0,0,y,y+.26f,shape,.93f,c);}
            switch(k){
                case Kind.Commander:case Kind.Infantry:{
                    float f=k==Kind.Commander?2.1f:.9f;
                    for(int j=-1;j<=1;j+=2){b.Box(j*.95f*f,0,0,1.25f*f,2.55f*f,.65f*f,Dark);b.Box(j*.93f*f,-.18f*f,.58f*f,.9f*f,1.2f*f,1.8f*f,Panel,.75f);
                        b.Box(j*2.02f*f,.16f*f,2.1f*f,1.05f*f,1.7f*f,1.9f*f,Hull,.8f);b.Box(j*2.02f*f,1.05f*f,2.3f*f,.65f*f,2*f,.66f*f,Black);}
                    b.Box(0,0,2*f,3.4f*f,2.2f*f,2.0f*f,Hull,.82f);b.Box(0,.32f*f,4*f,1.55f*f,1.4f*f,.9f*f,Panel,.85f);b.Box(0,1.03f*f,4.30f*f,1.25f*f,.16f*f,.23f*f,Glass);
                    if(k==Kind.Commander){b.Tube(-2,-1.4f,9,.16f,3.1f,5,Dark);b.Box(0,-1.8f,5,3.2f,1.2f,3.5f,Lamp);}break;}
                case Kind.Tank:case Kind.Artillery:case Kind.APC:case Kind.AA:case Kind.Scout:{
                    float w=k==Kind.Scout?3.4f:k==Kind.Artillery?6.2f:5.6f,l=k==Kind.Scout?5.5f:k==Kind.Artillery?10.5f:8;
                    b.Box(0,0,.65f,w,l,1.8f,Hull,.79f);
                    for(int side=-1;side<=1;side+=2){if(k==Kind.APC||k==Kind.Scout){for(int j=0;j<(k==Kind.APC?4:2);j++)Wheel(side*w*.45f,Mathf.Lerp(-l*.33f,l*.33f,j/(k==Kind.APC?3f:1f)),1.5f);}
                        else b.Box(side*w*.43f,0,.12f,1.3f,l,1.48f,Dark,.84f);}
                    if(k==Kind.Tank)Turret(0,.15f,2.15f,2,5.6f);
                    if(k==Kind.Artillery){b.Box(0,-1,2.1f,4.1f,3.8f,2.2f,Panel,.8f);b.Box(0,4,3.55f,.85f,11,.8f,Dark);b.Box(0,9.1f,3.43f,1.34f,1.6f,1.1f,Hull);}
                    if(k==Kind.APC){b.Box(0,-.5f,2.33f,3.8f,5.5f,1,Panel,.83f);Turret(0,.9f,3.2f,.95f,2);}
                    if(k==Kind.AA){b.Tube(0,0,2.25f,2.05f,1.4f,8,Dark);for(int side=-1;side<=1;side+=2){b.Box(side*1.45f,.3f,3.2f,1.35f,5.5f,1.3f,Hull);b.Box(side*1.45f,3.25f,3.5f,.65f,1.6f,.6f,Lamp);}}
                    if(k==Kind.Scout){b.Box(0,.5f,2.1f,2.6f,2.4f,.85f,Glass,.65f);b.Tube(-.85f,-1,2.2f,.12f,2.2f,4,Lamp);}break;}
                case Kind.Fighter:case Kind.Bomber:case Kind.Recon:{
                    float span=k==Kind.Bomber?8:k==Kind.Fighter?5.7f:4.5f,len=k==Kind.Bomber?8:k==Kind.Fighter?6.5f:4.3f;
                    Wing(1,span,len,k==Kind.Recon?-.3f:-len*.55f,Hull);b.Loft(0,0,.65f,2.05f,new[]{new Vector2(-1.05f,-len*.72f),new Vector2(-1,1),new Vector2(0,len),new Vector2(1,1),new Vector2(1.05f,-len*.72f)},.7f,Panel);
                    b.Box(0,len*.2f,2,1.05f,2.6f,.65f,Glass,.65f);
                    for(int j=-1;j<=1;j+=2){b.Box(j*(k==Kind.Bomber?3.3f:.85f),-len*.39f,1.1f,1.05f,len*.72f,.9f,Dark);
                        if(k!=Kind.Recon)b.Box(j*1.1f,-len*.6f,1.3f,.34f,2.6f,1.85f,Hull,.7f);}break;}
                case Kind.Cruiser:case Kind.Destroyer:case Kind.Battleship:{
                    float w=k==Kind.Battleship?4.7f:k==Kind.Cruiser?3.8f:3.05f,l=k==Kind.Battleship?17:k==Kind.Cruiser?13:10;
                    var hull=new[]{new Vector2(-w*.7f,-l),new Vector2(-w,-l*.45f),new Vector2(-w,l*.44f),new Vector2(0,l),new Vector2(w,l*.44f),new Vector2(w,-l*.45f),new Vector2(w*.7f,-l)};
                    b.Loft(0,0,-1,1.25f,hull,1.04f,Dark);b.Loft(0,0,1.25f,1.72f,hull,.96f,Hull);b.Box(0,-.5f,1.7f,w*1.38f,l*.72f,2.4f,Panel,.72f);
                    b.Box(0,1,4.1f,w*.96f,2.6f,1.15f,Glass,.85f);b.Tube(0,-2,3.6f,.45f,4.7f,5,Dark,.65f);
                    Turret(0,l*.54f,1.7f,w*.45f,3.1f);if(k==Kind.Battleship){Turret(0,l*.26f,2.8f,1.7f,3.5f);Turret(0,-l*.69f,1.7f,1.8f,3.5f);}
                    if(k==Kind.Cruiser)for(int j=-1;j<=1;j+=2)b.Box(j*w*.55f,-l*.48f,1.7f,1.25f,4,1.75f,Lamp);break;}
                default:{
                    float r=C.S(k).Radius;b.Box(0,0,0,r*1.85f,r*1.7f,1.3f,Dark);
                    if(k==Kind.Extractor){b.Tube(0,0,1.2f,r*.7f,3,8,Hull);b.Tube(0,0,4,r*.55f,10,4,Panel,.2f);b.Tube(0,0,14,r*.15f,3,6,Lamp);}
                    else if(k==Kind.Storage){for(int i=-1;i<=1;i+=2){b.Tube(i*r*.4f,0,1.3f,r*.4f,7.2f,12,Hull);b.Tube(i*r*.4f,0,8.5f,r*.41f,.7f,10,Panel,.8f);}}
                    else if(k==Kind.Shipyard){for(int j=-1;j<=1;j+=2){b.Box(j*r*.68f,0,1.3f,r*.42f,r*1.65f,4,Hull);b.Box(j*r*.65f,-3,4,r*.2f,r*.2f,12,Panel);}b.Box(0,-3,15,r*1.55f,2.5f,2.3f,Lamp);}
                    else {b.Box(0,-2,1.25f,r*1.55f,r*1.26f,6.5f,Hull,.90f);b.Box(0,1,7.7f,r*1.15f,r*.75f,2.7f,Panel,.8f);
                        b.Box(0,r*.52f,1.45f,r*.83f,1,4.7f,Black);for(int j=-1;j<=1;j+=2)b.Box(j*r*.46f,r*.55f,1.6f,1,1.2f,5,Lamp);
                        if(k==Kind.AirFactory){b.Tube(-r*.55f,-r*.45f,5.8f,2.4f,7,6,Dark);b.Tube(-r*.55f,-r*.45f,12.8f,3,2,6,Glass);}
                        else for(int j=0;j<3;j++)b.Tube(r*.5f,-r*.52f+j*3,5.8f,.95f,6.5f,6,Dark);}
                    break;}
            }return b.Finish(C.S(k).Name);
        }
        public static Mesh Prop(int shape){var b=new MeshPen();Color32 pine=new Color32(55,99,81,255),leaf=new Color32(91,124,88,255),stone=new Color32(126,132,121,255);
            if(shape<2){b.Tube(0,0,0,.65f,5,5,Dark,.72f);if(shape==0){b.Tube(0,0,2.2f,4.1f,7.8f,7,pine,.08f);b.Tube(0,0,5.7f,3,6,7,leaf,.02f);}
                else {b.Tube(0,0,4.1f,3.65f,2.4f,7,leaf,1.35f);b.Tube(0,0,6.5f,4.95f,3.8f,7,leaf,.26f);}}
            else {b.Tube(0,0,-.2f,shape==2?4.6f:3.6f,shape==2?4:7.7f,shape==2?7:5,stone,.49f);b.Tube(2.8f,2,-.15f,2.9f,2.9f,5,Panel,.51f);}
            return b.Finish("Terrain prop "+shape);}
        public static Mesh Marker(bool ring){
            var b=new MeshPen();if(ring){for(int i=0;i<40;i++){float a=i*Mathf.PI/20,beta=(i+1)*Mathf.PI/20;
                Vector3 p=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),q=new Vector3(Mathf.Cos(beta),0,Mathf.Sin(beta));
                b.Tri(p,q,p*.89f,Hull);b.Tri(q,q*.89f,p*.89f,Hull);}}
            else b.Loft(0,0,0,.10f,new[]{new Vector2(-.77f,-.62f),new Vector2(0,1),new Vector2(.77f,-.62f),new Vector2(0,-.38f)},1,Hull);
            return b.Finish(ring?"Range ring":"Command chevron");}
    }
}
