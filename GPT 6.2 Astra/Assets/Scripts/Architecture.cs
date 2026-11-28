using UnityEngine;

namespace WarStrategy
{
    internal static class Architecture
    {
        public static void Build(MeshPen b,Kind k){
            float r=C.S(k).Radius;float w=r*1.78f,l=r*1.61f;
            b.Panel(0,0,-.08f,w*1.12f,l*1.16f,1.09f,Finish.Dark,.31f,.99f);
            b.Panel(0,0,1.01f,w*1.04f,l*1.10f,.34f,Finish.Deck,.31f);
            if(k==Kind.Shipyard){Gantry(b,r);return;}
            if(k==Kind.Storage){Tanks(b,r);return;}
            if(k==Kind.Extractor){Derrick(b,r);return;}
            bool air=k==Kind.AirFactory;float height=air?6.4f:7.8f;
            b.Panel(0,-l*.09f,1.33f,w,l*.82f,height,Finish.Hull,.24f,.94f);
            b.Panel(0,-l*.10f,height+1.30f,w*.91f,l*.76f,.78f,Finish.Pale,.32f);
            b.Panel(-w*.13f,-l*.11f,height+2,w*.52f,l*.50f,.47f,Finish.Deck);
            float doorWidth=air?w*.72f:w*.48f,front=l*.32f;
            b.Panel(0,front,1.44f,doorWidth,1.15f,height*.75f,Finish.Iron);
            for(int i=0;i<8;i++)b.Box(0,front+.62f,1.62f+i*height*.081f,doorWidth*.94f,.13f,.12f,Finish.Steel);
            b.Box(0,front+.77f,height*.87f,doorWidth,.32f,.24f,Finish.Light);
            for(int s=-1;s<=1;s+=2){b.Panel(s*(doorWidth*.5f+.68f),front,1.35f,1.24f,2.2f,height*.85f,Finish.Pale);
                for(int i=0;i<4;i++){float z=l*(-.40f+i*.206f);
                    b.Panel(s*w*.476f,z,1.34f,1.22f,l*.17f,height*.8f,i==2?Finish.Mark:Finish.Dark);
                    b.Box(s*w*.506f,z,4.66f,.22f,l*.126f,.64f,Finish.Glass);}
                for(int i=0;i<3;i++){float z=l*(.35f+i*.066f);b.Box(s*(doorWidth*.47f),z,1.37f,1.2f,l*.032f,.09f,Finish.Stripe);}
                b.Beacon(s*w*.4f,front,height+1.5f,.86f);}
            if(air){b.Panel(-2,-2,height+2.46f,10.5f,9.3f,.18f,Finish.Dark,.52f);
                for(int s=-1;s<=1;s+=2)b.Box(-2+s*2.1f,-2,height+2.68f,.46f,4.7f,.07f,Finish.White);
                b.Box(-2,-2,height+2.68f,4.6f,.5f,.07f,Finish.White);
                b.Panel(w*.37f,-l*.27f,height+1.78f,4.2f,5.1f,4.0f,Finish.Hull);
                b.Panel(w*.37f,-l*.27f,height+5.72f,4.9f,5.8f,1.47f,Finish.Glass);
                b.Panel(w*.37f,-l*.27f,height+7.19f,5.1f,6,.41f,Finish.Pale);}
            else {for(int j=0;j<2;j++){float x=-w*.28f+j*4.1f;b.Tube(x,-l*.32f,height+1.8f,1.29f,5.4f+j*1.2f,10,Finish.Steel,.82f);
                    b.Tube(x,-l*.32f,height+6.5f+j*1.2f,1.15f,.46f,10,Finish.Stripe);b.Tube(x,-l*.32f,height+7.21f+j*1.2f,.82f,.16f,10,Finish.Soot);}
                b.Rib(w*.21f,-l*.10f,height+2.14f,w*.23f,l*.41f,9);}
            for(int j=0;j<3;j++)b.Box(w*.29f+j*.76f,l*.07f,height+2.13f,.37f,2.6f,.10f,Finish.Mark);
        }
        static void Tanks(MeshPen b,float r){
            for(int s=-1;s<=1;s+=2){float x=s*r*.43f;b.Tube(x,0,1.38f,r*.42f,6.6f,16,Finish.Pale,.96f);
                for(int j=0;j<3;j++)b.Tube(x,0,2+j*2.03f,r*.426f,.25f,16,j==2?Finish.Mark:Finish.Iron);
                b.Tube(x,0,7.9f,r*.40f,1.6f,16,Finish.Steel,.16f);b.Beacon(x,0,9.39f,.7f);
                b.Pipe(x,r*.27f,2.1f,.38f,r*.54f,Finish.Steel);}
            b.Panel(0,r*.51f,1.42f,3.5f,4.3f,3.1f,Finish.Hull);b.Rib(0,r*.51f,4.52f,2.7f,3,5);
        }
        static void Derrick(MeshPen b,float r){
            b.Tube(0,0,1.3f,r*.83f,2.75f,8,Finish.Hull,.9f);b.Tube(0,0,4.05f,r*.61f,.44f,10,Finish.Mark);
            for(int a=-1;a<=1;a+=2)for(int c=-1;c<=1;c+=2){Vector3 foot=new Vector3(a*r*.43f,4.2f,c*r*.38f);
                b.Rod(foot,new Vector3(a*1.3f,14,c*1.25f),.55f,.40f,5,Finish.Steel);
                b.Rod(foot+Vector3.up*.6f,new Vector3(-a*2.8f,9,c*2.2f),.24f,.24f,4,Finish.Stripe);}
            b.Panel(0,0,13.65f,4.5f,4.1f,1.25f,Finish.Pale);b.Rod(new Vector3(0,4.3f,0),new Vector3(0,14.9f,0),.71f,.69f,8,Finish.Iron);
            b.Pipe(r*.55f,-r*.6f,2,.44f,r*1.13f,Finish.Stripe);
        }
        static void Gantry(MeshPen b,float r){
            for(int s=-1;s<=1;s+=2){float x=s*r*.68f;b.Panel(x,0,.9f,r*.42f,r*1.69f,3.01f,Finish.Hull);
                for(int j=0;j<7;j++)b.Box(x,(j-3)*r*.20f,3.97f,r*.29f,.67f,.13f,j%2==0?Finish.Stripe:Finish.Iron);
                for(int z=-1;z<=1;z+=2){b.Rod(new Vector3(x,3.8f,z*r*.38f),new Vector3(x*.9f,15,z*r*.17f),.72f,.55f,4,Finish.Steel);
                    b.Rod(new Vector3(x,4,z*r*.36f),new Vector3(x*.9f,12,-z*r*.19f),.23f,.23f,4,Finish.Stripe);}}
            b.Panel(0,-r*.12f,14.65f,r*1.5f,2.74f,1.6f,Finish.Stripe);
            b.Panel(r*.53f,-r*.12f,14.5f,3.5f,3.8f,2.7f,Finish.Mark);b.Box(r*.53f,r*-.04f,15.3f,2.6f,.28f,.81f,Finish.Glass);
        }
        public static void Machinery(MeshPen b,Kind k){
            if(k==Kind.Shipyard){b.Pipe(0,-1,0,.62f,2.1f,Finish.Iron);b.Rod(Vector3.zero,Vector3.down*4,.12f,.12f,4,Finish.Steel);b.Panel(0,0,-4.4f,1.9f,1.2f,.5f,Finish.Stripe);return;}
            b.Tube(0,0,0,k==Kind.Extractor?1.55f:1.32f,.30f,12,Finish.Iron);
            for(int j=-1;j<=1;j+=2){b.Panel(j*.88f,0,.29f,1.52f,.45f,.21f,Finish.Steel);b.Box(j*1.52f,0,.49f,.31f,.43f,.13f,Finish.Mark);}
        }
        public static Vector3 Mechanism(Kind k,float r)=>k==Kind.Shipyard?new Vector3(0,14.6f,-r*.12f):k==Kind.Extractor?new Vector3(0,15,0):
            k==Kind.AirFactory?new Vector3(r*.66f,16.05f,-r*.44f):k==Kind.Storage?new Vector3(0,4.7f,r*.51f):new Vector3(r*.35f,10.1f,0);
    }
}
