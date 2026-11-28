using System;
using UnityEngine;

namespace WarStrategy
{
    public struct Deposit { public Vector2 P; public int Owner, Claimant, Extractor; public float Progress; }
    public struct Prop { public Vector2 P; public byte Shape; public float Scale, Angle; }
    public sealed class BattleMap
    {
        public readonly int Size, Seed, N;
        public readonly Vector2[] Starts=new Vector2[2];
        public readonly float[] Heights;
        public readonly byte[] Surface, Blocks, Woods;
        public readonly int[][] Component;
        public readonly Deposit[] Fields;
        public readonly Prop[] Props;
        public int Revision;
        int[] newGround,frontier;int read,write,scan,label,buildingRevision=-1;
        public bool ConnectivityPending {get;private set;}
        readonly System.Random rng;
        readonly float phase;
        public BattleMap(int size,int seed)
        {
            Size=size; Seed=seed; N=size/C.NavCell; int cells=N*N;
            rng=new System.Random(seed); phase=(float)rng.NextDouble()*4;
            Heights=new float[(N+1)*(N+1)]; Surface=new byte[cells]; Blocks=new byte[cells]; Woods=new byte[cells];
            Component=new[]{new int[cells],new int[cells]};
            int scale=size==C.Small?1:4; Props=new Prop[(C.SmallTrees+C.SmallRocks)*scale]; Fields=new Deposit[size==C.Small?C.SmallFields:C.LargeFields];
            for(int z=0;z<=N;z++) for(int x=0;x<=N;x++) Heights[z*(N+1)+x]=Elevation(x*C.NavCell,z*C.NavCell);
            for(int z=0;z<N;z++) for(int x=0;x<N;x++){
                int i=z*N+x; Vector2 p=Center(i); Surface[i]=Height(p)<0?(byte)2:SlopeAt(p)>C.Slope?(byte)0:(byte)1; }
            for(int t=0;t<2;t++){
                float z=Size*(t==0?C.Geography.StartLatitude:1-C.Geography.StartLatitude); float coast=Bank(t,z);
                Starts[t]=new Vector2(coast+(t==0?1:-1)*Mathf.Min(C.Geography.StartMaxInset,Size*C.Geography.StartInset),z);
                Starts[t]=Center(Nearest(Starts[t],Domain.Ground));
            }
            MakeFields();
            for(int t=0;t<2;t++)Terrace(Starts[t],C.Geography.BaseTerrace);
            for(int i=0;i<Fields.Length;i++)Terrace(Fields[i].P,C.FieldClearance);
            MakeProps(C.SmallTrees*scale); Label(0); Label(1);
        }
        void Terrace(Vector2 p,float radius){
            float level=Mathf.Max(2,Height(p));int a=Cell(p-Vector2.one*(radius+C.NavCell*2)),b=Cell(p+Vector2.one*(radius+C.NavCell*2));
            for(int z=a/N;z<=Math.Min(N,b/N+1);z++)for(int x=a%N;x<=Math.Min(N,b%N+1);x++){
                int v=z*(N+1)+x;float d=Vector2.Distance(p,new Vector2(x*C.NavCell,z*C.NavCell));
                if(Heights[v]>0)Heights[v]=Mathf.Lerp(level,Heights[v],Mathf.SmoothStep(0,1,Mathf.InverseLerp(radius*.6f,radius+12,d)));
            }
            for(int z=a/N;z<=b/N;z++)for(int x=a%N;x<=b%N;x++){int i=z*N+x;Vector2 q=Center(i);Surface[i]=Height(q)<0?(byte)2:SlopeAt(q)>C.Slope?(byte)0:(byte)1;}
        }
        float Wave(float v) => Mathf.Sin(v);
        public float Bank(int team,float z) {
            float u=team==0?z/Size:1-z/Size;
            float w=C.Geography.Coast+C.Geography.CoastWave*Wave(u*C.Geography.CoastFrequency+phase)+C.Geography.CoastDetail*Wave(u*C.Geography.CoastDetailFrequency-phase);
            return (team==0?w:1-w)*Size;
        }
        float Elevation(float x,float z)
        {
            float u=x/Size,v=z/Size;
            float d=Mathf.Min(x-Bank(0,z),Bank(1,z)-x,(C.Geography.NorthCoast-v+C.Geography.CoastDetail*Wave(u*C.Geography.NorthFrequency))*Size);
            float lake1=(new Vector2((u-C.Geography.LakeX)/C.Geography.LakeAspect,v-C.Geography.LakeZ)).magnitude-C.Geography.LakeRadius;
            d=Mathf.Min(d,lake1*Size);
            if(Size==C.Large) d=Mathf.Min(d,(new Vector2((u-C.Geography.SecondLakeX)/C.Geography.SecondAspect,v-C.Geography.SecondLakeZ).magnitude-C.Geography.SecondRadius)*Size);
            float a=Mathf.PerlinNoise(u*C.Geography.HillFrequency+phase,v*C.Geography.HillFrequency+phase),b=Mathf.PerlinNoise(u*C.Geography.DetailFrequency+phase,v*C.Geography.DetailFrequency);
            float h=C.Geography.HillBase+a*a*C.Geography.HillRise+b*C.Geography.DetailRise+Mathf.Max(0,b-C.Geography.RockThreshold)*C.Geography.RockRise+C.Geography.CliffRise*Mathf.SmoothStep(0,1,Mathf.InverseLerp(C.Geography.CliffMin,C.Geography.CliffMax,b));
            return d<0?Mathf.Max(-C.Geography.SeaDepth,d*C.Geography.SeaGrade):Mathf.Min(h,d*C.Geography.BeachGrade);
        }
        public Vector2 Clamp(Vector2 p)=>new Vector2(Mathf.Clamp(p.x,.05f,Size-.05f),Mathf.Clamp(p.y,.05f,Size-.05f));
        public int Cell(Vector2 p)=>Mathf.Clamp((int)(p.y/C.NavCell),0,N-1)*N+Mathf.Clamp((int)(p.x/C.NavCell),0,N-1);
        public Vector2 Center(int i)=>new Vector2((i%N+.5f)*C.NavCell,(i/N+.5f)*C.NavCell);
        public float Height(Vector2 p){
            float x=Mathf.Clamp(p.x/C.NavCell,0,N-.0001f), z=Mathf.Clamp(p.y/C.NavCell,0,N-.0001f);
            int ix=Math.Min((int)x,N-1),iz=Math.Min((int)z,N-1), i=iz*(N+1)+ix;
            return Mathf.Lerp(Mathf.Lerp(Heights[i],Heights[i+1],x-ix),Mathf.Lerp(Heights[i+N+1],Heights[i+N+2],x-ix),z-iz); }
        public float SlopeAt(Vector2 p){
            int i=Cell(p), v=i/N*(N+1)+i%N;
            float dx=(Heights[v+1]-Heights[v]+Heights[v+N+2]-Heights[v+N+1])/(2*C.NavCell);
            float dz=(Heights[v+N+1]-Heights[v]+Heights[v+N+2]-Heights[v+1])/(2*C.NavCell);
            return Mathf.Atan(Mathf.Sqrt(dx*dx+dz*dz))*Mathf.Rad2Deg; }
        public bool Pass(int i,Domain d)=>d==Domain.Air || (Surface[i]==(byte)d && (d==Domain.Naval || Blocks[i]==0));
        public bool Step(int a,int b,Domain d){
            if(!Pass(b,d))return false;
            if(a%N!=b%N && a/N!=b/N) return Pass(a/N*N+b%N,d)&&Pass(b/N*N+a%N,d);
            return true;
        }
        public int Nearest(Vector2 p,Domain d,int component=0){
            int centre=Cell(Clamp(p)), cx=centre%N, cz=centre/N, best=-1; float dist=float.MaxValue;
            int[] labels=Component[d==Domain.Naval?1:0];
            for(int r=0;r<N;r++){
                for(int dz=-r;dz<=r;dz++){
                    int z=cz+dz;if(z<0||z>=N)continue;
                    for(int dx=-r;dx<=r;dx+=(Math.Abs(dz)==r||r==0?1:2*r)){
                        int x=cx+dx;if(x<0||x>=N)continue;int i=z*N+x;
                        if(!Pass(i,d)||(component!=0&&labels[i]!=component))continue;
                        float ds=(Center(i)-p).sqrMagnitude;if(ds<dist){dist=ds;best=i;}
                    }
                }
                if(best>=0 && r*C.NavCell>Mathf.Sqrt(dist)+C.NavCell)break;
            }
            return best;
        }
        public bool NearField(Vector2 p,float radius){
            for(int i=0;i<Fields.Length;i++) if(Fields[i].P!=Vector2.zero && (Fields[i].P-p).sqrMagnitude<radius*radius)return true;return false;
        }
        void MakeFields(){
            for(int i=0;i<Fields.Length;i++){
                int t=i%2;Vector2 p;
                if(i<2)p=Starts[t]+new Vector2(t==0?C.Geography.FieldHomeX:-C.Geography.FieldHomeX,t==0?C.Geography.FieldHomeZ:-C.Geography.FieldHomeZ);
                else if(i<8){float latitude=C.Geography.ShoreFieldStart+C.Geography.ShoreFieldSpacing*((i-2)/2);float z=Size*(t==0?latitude:1-latitude);p=new Vector2(Bank(t,z)+(t==0?C.Geography.ShoreFieldInset:-C.Geography.ShoreFieldInset),z);}
                else {int tries=0; do{p=new Vector2((C.Geography.FieldMinX+(float)rng.NextDouble()*C.Geography.FieldWidth)*Size,(C.Geography.FieldMinZ+(float)rng.NextDouble()*C.Geography.FieldHeight)*Size);}
                    while(++tries<C.Geography.FieldAttempts && (!Pass(Cell(p),Domain.Ground)||NearField(p,C.Geography.FieldSpacing)||(p-Starts[0]).magnitude<C.Geography.BaseFieldExclusion||(p-Starts[1]).magnitude<C.Geography.BaseFieldExclusion));}
                Fields[i]=new Deposit{P=Center(Nearest(p,Domain.Ground)),Owner=-1,Claimant=-1,Extractor=-1};
            }
        }
        void MakeProps(int trees){
            Vector2 cluster=default;int inCluster=0;
            for(int i=0;i<Props.Length;){
                bool tree=i<trees;
                if(inCluster--<=0){cluster=new Vector2((float)rng.NextDouble()*Size,(float)rng.NextDouble()*Size);inCluster=tree?C.ForestSize:C.Geography.RockCluster;}
                Vector2 p=Clamp(cluster+C.Disc(rng.Next(tree?C.Geography.TreeScatter:C.Geography.RockScatter),tree?C.Geography.TreeGap:C.Geography.RockGap));
                if(!Pass(Cell(p),Domain.Ground)||NearField(p,C.FieldClearance)||(p-Starts[0]).sqrMagnitude<C.Geography.BaseClearing*C.Geography.BaseClearing||(p-Starts[1]).sqrMagnitude<C.Geography.BaseClearing*C.Geography.BaseClearing)continue;
                Props[i++]=new Prop{P=p,Shape=(byte)((tree?0:2)+rng.Next(2)),Scale=C.Geography.PropScale+(float)rng.NextDouble()*C.Geography.PropVariation,Angle=rng.Next(360)};
                Woods[Cell(p)]=(byte)(tree?1:2);
            }
            for(int i=0;i<Surface.Length;i++)if(Woods[i]!=0)Surface[i]=0;
        }
        void Label(int lane){
            var labels=Component[lane];var q=new int[N*N];Domain d=lane==0?Domain.Ground:Domain.Naval;int label=0;
            for(int i=0;i<labels.Length;i++){if(labels[i]!=0||!Pass(i,d))continue;
                ++label;int read=0,write=1;q[0]=i;labels[i]=label;
                while(read<write){int c=q[read++],x=c%N,z=c/N;
                    if(x>0)Mark(c-1);if(x+1<N)Mark(c+1);if(z>0)Mark(c-N);if(z+1<N)Mark(c+N);
                    void Mark(int n){if(labels[n]!=0||!Pass(n,d))return;labels[n]=label;q[write++]=n;}
                }
            }
        }
        public void Footprint(Vector2 p,float radius,int delta){
            int lo=Cell(p-Vector2.one*radius),hi=Cell(p+Vector2.one*radius);
            for(int z=lo/N;z<=hi/N;z++)for(int x=lo%N;x<=hi%N;x++){int c=z*N+x;Blocks[c]=(byte)Mathf.Clamp(Blocks[c]+delta,0,255);}
            Revision++;ConnectivityPending=true;
        }
        public void RefreshConnectivity(int budget){
            if(!ConnectivityPending)return;
            if(buildingRevision!=Revision){
                if(newGround==null){newGround=new int[N*N];frontier=new int[N*N];}else Array.Clear(newGround,0,newGround.Length);
                buildingRevision=Revision;scan=label=read=write=0;}
            // Publish a complete component map atomically. Local step checks enforce the new footprint immediately.
            while(budget-->0){
                if(read==write){
                    if(scan==Surface.Length){var old=Component[0];Component[0]=newGround;newGround=old;ConnectivityPending=false;Revision++;return;}
                    int seed=scan++;if(newGround[seed]!=0||!Pass(seed,Domain.Ground))continue;
                    read=0;write=1;frontier[0]=seed;newGround[seed]=++label;
                }
                int c=frontier[read++],x=c%N,z=c/N;
                if(x>0)Flood(c-1);if(x+1<N)Flood(c+1);if(z>0)Flood(c-N);if(z+1<N)Flood(c+N);
            }
        }
        void Flood(int c){if(newGround[c]==0&&Pass(c,Domain.Ground)){newGround[c]=label;frontier[write++]=c;}}
    }
}
