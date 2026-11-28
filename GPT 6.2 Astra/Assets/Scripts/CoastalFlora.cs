using System;
using UnityEngine;

namespace WarStrategy
{
    internal static class CoastalFlora
    {
        static readonly Color32 Bark=new Color32(88,76,55,255),Birch=new Color32(156,150,125,255);
        static Color32 Tone(Color32 c,float f)=>new Color32((byte)Mathf.Clamp(c.r*f,0,255),(byte)Mathf.Clamp(c.g*f,0,255),(byte)Mathf.Clamp(c.b*f,0,255),255);
        static float Rand(System.Random r,float lo,float hi)=>Mathf.Lerp(lo,hi,(float)r.NextDouble());
        static Vector3 Ring(float a,float radius,float y)=>new Vector3(Mathf.Cos(a)*radius,y,Mathf.Sin(a)*radius);
        // A seeded irregular ring profile gives the foliage an undercut and gives a rock a split shoulder.
        static void Mass(MeshPen b,System.Random rng,Vector3 p,Vector3 scale,Color32 c,bool rock,bool frond=false){
            int sides=rock?9:frond?7:9;float phase=Rand(rng,0,6.28f);var lower=new Vector3[sides];var mid=new Vector3[sides];var top=new Vector3[sides];
            for(int i=0;i<sides;i++){float a=phase-i*2*Mathf.PI/sides;float ext=Rand(rng,.80f,1.15f);
                lower[i]=p+Vector3.Scale(Ring(a,ext*(rock?.77f:.48f),Rand(rng,-.18f,.02f)),scale);
                mid[i]=p+Vector3.Scale(Ring(a,ext,Rand(rng,.18f,.44f)),scale);
                top[i]=p+Vector3.Scale(Ring(a+.14f,ext*(frond?.30f:Rand(rng,.48f,.71f)),Rand(rng,.66f,.85f)),scale);}
            Vector3 tip=p+Vector3.Scale(new Vector3(.13f,1,-.12f),scale);
            for(int i=0;i<sides;i++){int j=(i+1)%sides;Color32 lo=Tone(c,Rand(rng,.67f,.86f)),hi=Tone(c,Rand(rng,.87f,1.12f));
                b.Tri(lower[i],lower[j],mid[i],lo);b.Tri(mid[i],lower[j],mid[j],lo);b.Tri(mid[i],mid[j],top[i],hi);b.Tri(top[i],mid[j],top[j],hi);
                b.Tri(top[i],top[j],tip,Tone(c,Rand(rng,.99f,1.17f)));
                if(frond){var outwards=mid[i]-p;outwards.y=0;
                    Vector3 needle=mid[i]+outwards*Rand(rng,.16f,.41f)-Vector3.up*scale.y*Rand(rng,.12f,.28f);
                    b.Tri(mid[i],needle,Vector3.Lerp(mid[i],mid[j],.57f),lo);
                    b.Tri(top[i],needle,mid[i],hi);}
                if(rock&&i%3==0){var a=Vector3.Lerp(mid[i],top[i],.35f);var d=Vector3.Lerp(mid[j],top[j],.32f);
                    b.Tri(a+(a-p)*.003f,d+(d-p)*.003f,Vector3.Lerp(mid[i],top[i],.41f)+(a-p)*.003f,Tone(c,1.22f));}}
        }
        public static Mesh Prop(int shape,int variant){
            var b=new MeshPen();var rng=new System.Random(731+shape*71+variant*23);
            if(shape>=2){Color32 stone=variant==0?new Color32(143,144,130,255):variant==1?new Color32(144,134,116,255):new Color32(126,137,135,255);
                Mass(b,rng,new Vector3(-.6f,-.27f,.3f),new Vector3(4.5f,shape==2?4.6f:7.7f,3.9f),stone,true);
                for(int j=0;j<4;j++){float az=Rand(rng,0,6.28f);float size=Rand(rng,.6f,2.3f);
                    Mass(b,rng,Ring(az,3.7f,-.15f),new Vector3(size*1.2f,size*.82f,size),Tone(stone,.91f),true);}
            }else if(shape==0){float h=11.4f+variant*.90f;b.Rod(Vector3.zero,new Vector3(.18f,h,0),.66f,.11f,7,Bark);
                Color32 low=new Color32((byte)(49+variant*5),(byte)(76+variant*7),60,255);
                for(int tier=0;tier<6;tier++){float y=2.3f+tier*h*.119f,r=(1-tier*.15f)*(4.0f+variant*.13f);int limbs=8-tier/2;
                    Mass(b,rng,new Vector3(0,y,0),new Vector3(r*.73f,3.65f-tier*.22f,r*.75f),Tone(low,1+tier*.072f),false,true);
                    for(int j=0;j<limbs;j++){float az=(j+.33f*tier)*2*Mathf.PI/limbs+Rand(rng,-.19f,.19f);
                        Vector3 end=Ring(az,r*.84f,y+Rand(rng,-.57f,.12f));b.Rod(new Vector3(0,y+.6f,0),end,.14f,.05f,4,Bark);
                        Mass(b,rng,new Vector3(end.x*.76f,end.y,end.z*.76f),new Vector3(r*.54f,2.2f-tier*.11f,r*.50f),Tone(low,Rand(rng,.88f,1.17f)+.054f*tier),false,true);}}
            }else{float h=7.2f+variant*.72f;b.Rod(Vector3.zero,new Vector3(.52f,h,.24f),.70f,.25f,7,Birch);
                Color32 canopy=variant==0?new Color32(78,105,69,255):variant==1?new Color32(96,116,73,255):new Color32(72,98,78,255);
                for(int j=0;j<9;j++){float az=j*2.39996f,r=j<6?Rand(rng,2,3.8f):Rand(rng,.55f,1.7f),y=h+(j<6?-.85f:1.6f)+Rand(rng,-.7f,1);
                    Vector3 p=Ring(az,r,y);b.Rod(new Vector3(.27f,h*.49f,0),p,.27f,.095f,5,Birch);
                    Mass(b,rng,p,new Vector3(2.55f,Rand(rng,2.9f,4.4f),2.40f),Tone(canopy,Rand(rng,.88f,1.13f)),false);}}
            return b.Finish("Coastal growth "+shape+"."+variant);
        }
        public static Mesh Scatter(){
            var b=new MeshPen();var rng=new System.Random(817);for(int i=0;i<10;i++){float a=Rand(rng,0,6.28f);
                var p=Ring(a,Rand(rng,.02f,.58f),0);var q=p+Ring(a+.9f,.16f,0);
                b.Tri(p,q,p+Ring(a,.32f,Rand(rng,.47f,.92f)),new Color32((byte)(77+i*3),(byte)(95+i*2),66,255));}
            Mass(b,rng,new Vector3(.42f,0,-.34f),new Vector3(.31f,.22f,.29f),new Color32(116,118,101,255),true);return b.Finish("Bent grass and gravel");
        }
        public static Mesh Ore(){
            var b=new MeshPen();var rng=new System.Random(471);for(int j=0;j<12;j++){float a=j*2.39996f;
                var p=Ring(a,Mathf.Sqrt(j)*1.5f,-.36f);float r=Rand(rng,.58f,1.45f),h=Rand(rng,1.65f,4.65f);
                b.Rod(p,p+new Vector3(.21f,h*.65f,.18f),r,r*.86f,5,Finish.Steel);
                Vector3 joint=p+new Vector3(.21f,h*.65f,.18f);b.Rod(joint,joint+new Vector3(.42f,h*.35f,.23f),r*.86f,.06f,5,j%3==0?Finish.Amber:Finish.Stripe);}
            return b.Finish("Veined amber mineral seam");
        }
    }
}
