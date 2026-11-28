using UnityEngine;

namespace WarStrategy
{
    // Vertex alpha identifies finish (marking, emitter, glass, rubber, exposed metal or enamel).
    internal static class Finish
    {
        public static readonly Color32 Mark=new Color32(248,248,248,0), Light=new Color32(137,237,245,48), Amber=new Color32(255,174,61,48),
            Glass=new Color32(48,100,111,94),Tire=new Color32(43,49,45,145),Steel=new Color32(99,111,112,185),Iron=new Color32(59,69,70,186),
            Pale=new Color32(179,184,163,250),Hull=new Color32(113,132,126,251),Deck=new Color32(136,142,126,252),Dark=new Color32(65,79,79,248),
            Stripe=new Color32(218,174,92,248),White=new Color32(215,219,200,255),Soot=new Color32(45,49,46,252);
    }
    internal static class Fabrication
    {
        public static void Panel(this MeshPen b,float x,float z,float y,float w,float l,float h,Color32 paint,float chamfer=.19f,float cap=.89f){
            float a=w*.5f,d=l*.5f,e=Mathf.Min(a,d)*chamfer;var shape=new[]{new Vector2(-a+e,-d),new Vector2(-a,-d+e),new Vector2(-a,d-e),new Vector2(-a+e,d),
                new Vector2(a-e,d),new Vector2(a,d-e),new Vector2(a,-d+e),new Vector2(a-e,-d)};
            float lip=Mathf.Min(h*.31f,e*.72f);b.Loft(x,z,y,y+h-lip,shape,1,paint);b.Loft(x,z,y+h-lip,y+h,shape,cap,paint);
        }
        public static void Rod(this MeshPen b,Vector3 a,Vector3 end,float ra,float rb,int sides,Color32 c){
            Vector3 axis=(end-a).normalized;if(axis.sqrMagnitude<.1f)return;
            Vector3 u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.91f?Vector3.right:Vector3.up).normalized,v=Vector3.Cross(axis,u);
            for(int i=0;i<sides;i++){float ang=i*2*Mathf.PI/sides,next=(i+1)*2*Mathf.PI/sides;Vector3 r=u*Mathf.Cos(ang)+v*Mathf.Sin(ang),s=u*Mathf.Cos(next)+v*Mathf.Sin(next);
                Vector3 p=a+r*ra,q=a+s*ra,t=end+r*rb,f=end+s*rb;b.Tri(p,q,t,c);b.Tri(q,f,t,c);b.Tri(end,t,f,c);b.Tri(a,q,p,c);}
        }
        public static void Pipe(this MeshPen b,float x,float z,float y,float r,float length,Color32 c){b.Rod(new Vector3(x,y,z),new Vector3(x,y,z+length),r,r,8,c);}
        public static void Rib(this MeshPen b,float x,float z,float y,float w,float l,int n){
            b.Panel(x,z,y,w,l,.14f,Finish.Iron);for(int i=0;i<n;i++)b.Box(x,z+(i+.5f-n*.5f)*l/n,y+.15f,w*.88f,l/n*.39f,.14f,Finish.Steel);
        }
        public static void Beacon(this MeshPen b,float x,float z,float y,float size){
            b.Tube(x,z,y,size*.56f,size*.36f,8,Finish.Iron);b.Tube(x,z,y+size*.34f,size*.37f,size*.63f,8,Finish.Amber,.77f);
        }
    }
    internal static class Workshop
    {
        public static bool IsWheeled(Kind k)=>k==Kind.Tank||k==Kind.APC||k==Kind.Scout||k==Kind.Artillery||k==Kind.AA;
        public static int Axles(Kind k)=>k==Kind.Scout?2:k==Kind.APC?4:5;
        public static float Width(Kind k)=>k==Kind.Scout?3.8f:k==Kind.Artillery?6.3f:k==Kind.AA?5.7f:5.8f;
        public static float Length(Kind k)=>k==Kind.Scout?5.8f:k==Kind.Artillery?10.8f:k==Kind.APC?8.8f:8.4f;
        public static Mesh Wheel(){
            var b=new MeshPen();Vector3 side=Vector3.right;
            b.Rod(-side*.44f,side*.44f,1,1,12,Finish.Tire);b.Rod(-side*.47f,side*.47f,.64f,.64f,10,Finish.Steel);
            b.Rod(-side*.50f,side*.50f,.24f,.24f,8,Finish.Dark);
            for(int j=0;j<4;j++){float a=j*Mathf.PI/2;for(int s=-1;s<=1;s+=2){
                Vector3 p=new Vector3(s*.48f,Mathf.Cos(a)*.29f,Mathf.Sin(a)*.29f);
                b.Rod(p,p+new Vector3(0,.20f*Mathf.Cos(a),.20f*Mathf.Sin(a)),.075f,.075f,4,Finish.Stripe);}}
            return b.Finish("Road wheel with keyed hub");
        }
        public static Mesh Body(Kind k){
            var b=new MeshPen();if(C.Building(k))Architecture.Build(b,k);
            else if(k==Kind.Commander||k==Kind.Infantry)Walker(b,k==Kind.Commander);
            else if(IsWheeled(k))Vehicle(b,k);
            else if(C.S(k).Domain==Domain.Air)Aircraft(b,k);
            else Ship(b,k);
            return b.Finish(C.S(k).Name+" assembly");
        }
        static void Vehicle(MeshPen b,Kind k){
            float w=Width(k),l=Length(k);bool wheels=k==Kind.APC||k==Kind.Scout;
            b.Panel(0,-.12f,.81f,w*.83f,l*.94f,1.44f,Finish.Dark,.33f);
            b.Panel(0,.05f,1.40f,w,l,1.13f,Finish.Hull,.43f,.85f);
            b.Panel(0,.12f,2.41f,w*.82f,l*.77f,.34f,Finish.Pale,.42f);
            for(int s=-1;s<=1;s+=2){float x=s*w*.46f;
                if(!wheels)b.Panel(x,0,.55f,1.23f,l,1.09f,Finish.Tire,.46f,.95f);
                for(int j=0;j<4;j++){float z=(j-1.5f)*l*.215f;
                    b.Panel(x,z,1.65f,1.23f,l*.206f,.60f,j==2||j==3?Finish.Mark:Finish.Hull,.27f);
                    b.Box(x,z+.08f,2.26f,.77f,.12f,.06f,Finish.Steel);}
                b.Panel(s*w*.31f,l*.37f,2.32f,1.02f,1.48f,.28f,Finish.Mark);
                for(int bar=0;bar<2;bar++)b.Box(s*w*.31f,l*(.33f+.041f*bar),2.61f,.70f,.095f,.035f,Finish.White);
                b.Box(s*w*.31f,l*.458f,1.91f,.64f,.13f,.22f,Finish.Light);
                b.Box(s*w*.34f,-l*.464f,1.72f,.45f,.17f,.19f,Finish.Amber);
                b.Rib(s*w*.24f,-l*.29f,2.78f,w*.20f,l*.22f,6);}
            if(k==Kind.APC||k==Kind.Scout){b.Panel(0,.14f,2.67f,w*.70f,l*.53f,.86f,Finish.Pale,.46f,.74f);b.Panel(0,l*.19f,3.27f,w*.53f,.77f,.32f,Finish.Glass);
                b.Tube(-w*.19f,-l*.09f,3.42f,.51f,.18f,10,Finish.Dark);b.Box(0,-l*.48f,1.2f,w*.52f,.19f,.91f,Finish.Steel);}
            b.Rod(new Vector3(-w*.29f,2.58f,-l*.32f),new Vector3(-w*.35f,5.1f,-l*.41f),.086f,.025f,5,Finish.Steel);
        }
        public static float MountY(Kind k)=>k==Kind.Scout||k==Kind.APC?3.57f:k==Kind.Commander?7.5f:k==Kind.Infantry?3.25f:
            C.S(k).Domain==Domain.Naval?1.85f:2.77f;
        public static Mesh Mount(Kind k){
            var b=new MeshPen();if(C.Building(k)){Architecture.Machinery(b,k);return b.Finish("Working machinery "+k);}
            if(C.S(k).Domain==Domain.Air)return null;
            if(k==Kind.Commander||k==Kind.Infantry){float s=k==Kind.Commander?1.55f:.68f;
                b.Panel(0,.06f*s,0,2.1f*s,1.63f*s,1.18f*s,Finish.Pale,.48f);b.Box(0,.77f*s,.47f*s,1.65f*s,.19f*s,.36f*s,Finish.Glass);
                b.Box(-.3f*s,.90f*s,.54f*s,.69f*s,.10f*s,.15f*s,Finish.Light);return b.Finish("Optical head");}
            if(C.S(k).Domain==Domain.Naval){float size=k==Kind.Battleship?1.62f:1.14f;b.Panel(0,0,0,size*2.4f,size*2.64f,size,Finish.Pale,.38f);
                for(int j=-1;j<=1;j+=2)b.Pipe(j*.43f*size,.62f*size,.70f*size,.23f*size,3.37f*size,Finish.Steel);}
            else if(k==Kind.AA){b.Tube(0,0,0,1.55f,.56f,10,Finish.Iron);for(int j=-1;j<=1;j+=2){b.Panel(j*1.31f,0,.43f,1.84f,4.1f,1.48f,Finish.Hull);
                    for(int a=-1;a<=1;a+=2)for(int h=0;h<2;h++)b.Pipe(j*1.31f+a*.38f,1.72f,.85f+h*.53f,.21f,.52f,Finish.Iron);}
                b.Rod(new Vector3(0,.5f,0),new Vector3(0,2.85f,0),.13f,.10f,6,Finish.Steel);b.Panel(0,0,2.6f,2.2f,.36f,.68f,Finish.Mark);}
            else {float r=k==Kind.Scout?.55f:k==Kind.APC?.85f:k==Kind.Artillery?1.89f:1.76f;float length=k==Kind.Artillery?9.8f:k==Kind.Tank?6.1f:2.6f;
                b.Tube(0,-.20f,0,r*.88f,.39f,12,Finish.Iron);b.Panel(0,-.22f,.31f,r*2.24f,r*2.23f,r*.86f,Finish.Pale,.58f,.74f);
                b.Tube(-r*.35f,-r*.37f,.34f+r*.86f,r*.34f,.15f,10,Finish.Hull);
                b.Panel(r*.53f,r*.14f,.38f+r*.81f,r*.64f,r*.65f,.34f,Finish.Mark);
                b.Pipe(0,r*.36f,r*.74f,r*.30f,length*.42f,Finish.Hull);b.Pipe(0,r*.36f+length*.39f,r*.74f,r*.163f,length*.61f,Finish.Iron);
                b.Pipe(0,r*.36f+length*.88f,r*.74f,r*.235f,length*.17f,Finish.Steel);b.Box(-r*.72f,r*.62f,r*.60f,r*.42f,.13f,.17f,Finish.Light);}
            return b.Finish("Bearing turret "+k);
        }
        static void Walker(MeshPen b,bool commander){
            float f=commander?1.91f:.83f;
            for(int s=-1;s<=1;s+=2){float x=s*f;
                b.Panel(x*1.20f,.20f*f,.03f,1.68f*f,2.56f*f,.62f*f,Finish.Dark,.40f);
                b.Rod(new Vector3(x*1.23f,.53f*f,.35f*f),new Vector3(x*1.07f,2.34f*f,-.39f*f),.55f*f,.39f*f,7,Finish.Steel);
                b.Panel(x*1.20f,.16f*f,.67f*f,1.05f*f,1.23f*f,1.25f*f,Finish.Hull,.36f);
                b.Rod(new Vector3(x*1.07f,2.25f*f,-.37f*f),new Vector3(x*.79f,3.03f*f,.06f*f),.48f*f,.65f*f,7,Finish.Iron);
                b.Panel(x*2.12f,.04f*f,2.65f*f,1.53f*f,1.94f*f,1.42f*f,Finish.Pale,.48f);
                b.Panel(x*2.18f,.04f*f,3.90f*f,1.27f*f,1.41f*f,.28f*f,Finish.Mark);
                b.Pipe(x*2.19f,.13f*f,2.68f*f,.35f*f,2.05f*f,Finish.Iron);
                b.Pipe(x*2.19f,1.85f*f,2.68f*f,.43f*f,.46f*f,Finish.Steel);}
            b.Panel(0,-.1f*f,2.43f*f,3.8f*f,2.41f*f,1.59f*f,Finish.Hull,.47f,.84f);
            b.Panel(0,.97f*f,2.78f*f,2.22f*f,.60f*f,.67f*f,Finish.Mark,.35f);
            for(int j=-1;j<=1;j+=2){b.Rib(j*.95f*f,-1.15f*f,3.64f*f,1.12f*f,1.23f*f,5);
                if(commander){b.Rod(new Vector3(j*1.35f*f,3.8f*f,-.9f*f),new Vector3(j*1.52f*f,5.63f*f,-1.28f*f),.13f*f,.035f*f,5,Finish.Steel);}}
        }
        static void Aircraft(MeshPen b,Kind k){
            float len=k==Kind.Bomber?8.6f:k==Kind.Fighter?6.9f:4.9f,span=k==Kind.Bomber?9.1f:k==Kind.Fighter?6.3f:5.0f;
            var wing=new[]{new Vector2(-span,-len*.33f),new Vector2(-span*.91f,-len*.15f),new Vector2(-1,len*.48f),new Vector2(0,len*.77f),new Vector2(1,len*.48f),new Vector2(span*.91f,-len*.15f),new Vector2(span,-len*.33f),new Vector2(1,-len*.22f),new Vector2(0,-len*.59f),new Vector2(-1,-len*.22f)};
            b.Loft(0,0,1,1.52f,wing,.96f,Finish.Hull);
            var spine=new[]{new Vector2(-.88f,-len*.76f),new Vector2(-1.28f,-len*.14f),new Vector2(-.86f,len*.58f),new Vector2(0,len),new Vector2(.86f,len*.58f),new Vector2(1.28f,-len*.14f),new Vector2(.88f,-len*.76f)};
            b.Loft(0,0,.7f,2.14f,spine,.72f,Finish.Pale);b.Panel(0,len*.24f,2.03f,1.55f,len*.48f,.64f,Finish.Glass,.78f,.55f);
            for(int s=-1;s<=1;s+=2){float x=s*(k==Kind.Bomber?3.15f:1.22f);
                b.Pipe(x,-len*.84f,1.12f,.70f,len*.92f,Finish.Steel);b.Pipe(x,-len*.86f,1.12f,.55f,.17f,Finish.Light);
                b.Loft(s*span*.67f,-len*.18f,1.53f,1.62f,new[]{new Vector2(-.75f,-.52f),new Vector2(-.65f,.56f),new Vector2(.65f,.63f),new Vector2(.75f,-.46f)},1,Finish.Mark);
                if(k!=Kind.Recon){b.Rod(new Vector3(s*1.01f,1.3f,-len*.57f),new Vector3(s*1.81f,3.7f,-len*.71f),.62f,.19f,4,Finish.Mark);
                    if(k==Kind.Bomber)b.Pipe(s*4.7f,-1.12f,.61f,.43f,3.65f,Finish.Dark);}
                else b.Tube(s*span*.73f,-.45f,1.12f,1.31f,.39f,12,Finish.Dark);}
        }
        static void Ship(MeshPen b,Kind k){
            float w=k==Kind.Battleship?4.9f:k==Kind.Cruiser?4:3.25f,l=k==Kind.Battleship?17.5f:k==Kind.Cruiser?13.7f:11.1f;
            var shape=new[]{new Vector2(-w*.68f,-l),new Vector2(-w,-l*.68f),new Vector2(-w,l*.47f),new Vector2(-w*.63f,l*.78f),new Vector2(0,l),new Vector2(w*.63f,l*.78f),new Vector2(w,l*.47f),new Vector2(w,-l*.68f),new Vector2(w*.68f,-l)};
            b.Loft(0,0,-1.4f,1.15f,shape,1.0f,Finish.Iron);b.Loft(0,0,1.15f,1.72f,shape,.96f,Finish.Deck);
            b.Panel(0,-l*.06f,1.68f,w*1.53f,l*.78f,2.32f,Finish.Hull,.38f,.8f);
            b.Panel(0,l*.14f,3.87f,w*1.15f,l*.25f,1.12f,Finish.Glass,.46f,.95f);
            b.Panel(0,l*.14f,4.96f,w*1.22f,l*.26f,.35f,Finish.Pale);
            for(int s=-1;s<=1;s+=2){
                b.Box(s*w*.78f,-l*.25f,1.74f,.36f,l*.76f,.13f,Finish.Mark);
                for(int j=0;j<7;j++)b.Tube(s*w*.83f,-l*.66f+j*l*.17f,1.71f,.069f,.84f,4,Finish.Steel);
                b.Rod(new Vector3(s*w*.83f,2.45f,-l*.65f),new Vector3(s*w*.83f,2.45f,l*.39f),.065f,.065f,5,Finish.Steel);
                if(k==Kind.Cruiser)for(int j=0;j<3;j++)b.Pipe(s*w*.42f+(j-1)*.56f,-l*.53f,2.46f,.28f,3.7f,Finish.Mark);}
            b.Tube(0,-l*.13f,4,1.06f,2.4f,7,Finish.Dark,.80f);b.Tube(0,-l*.13f,6.39f,.81f,.22f,7,Finish.Iron);
            b.Rod(new Vector3(0,4.1f,l*.05f),new Vector3(0,9,l*.02f),.32f,.13f,6,Finish.Steel);
            b.Box(0,l*.02f,8.18f,3.68f,.34f,.42f,Finish.Dark);b.Beacon(0,l*.02f,9,.49f);
            if(k==Kind.Battleship){b.Panel(0,-l*.68f,1.73f,3.81f,3.9f,1.1f,Finish.Pale);for(int j=-1;j<=1;j+=2)b.Pipe(j*.51f,-l*.90f,2.58f,.27f,3.9f,Finish.Steel);}
        }
    }
}
