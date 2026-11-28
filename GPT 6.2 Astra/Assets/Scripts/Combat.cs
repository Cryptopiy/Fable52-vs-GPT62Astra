using UnityEngine;

namespace WarStrategy
{
    public struct Shot { public Vector2 A,B; public float Remaining,Duration,FromH,ToH; public Kind Kind; public int Team,Target; }
    public struct Burst { public Vector2 P; public float Age,Life,Heading,Altitude; public Kind Kind; public int Team; public bool Wreck,Metal; }
    public sealed class Combat
    {
        readonly World w; readonly Entities s;
        public readonly Shot[] Shots=new Shot[C.FlightSlots]; public readonly Burst[] Bursts=new Burst[C.Effects];
        public int ShotCount,BurstCount; public long Fired;
        public event System.Action<Burst> VisualImpact;
        int shotCursor,effectCursor;
        public Combat(World world){w=world;s=w.S;}
        public int Acquire(int id){
            ref Entity a=ref s.E[id];ref readonly Spec spec=ref C.S(a.Kind);if(spec.Mask==0)return -1;
            float range=spec.Range*(a.Job.Mode==Order.Hold?1:C.Acquisition);if(a.Kind==Kind.Bomber)range=Mathf.Max(range,C.BomberSearch);
            int enemy=1-a.Team,n=s.GridN,c=s.BucketAt(a.P),cx=c%n,cz=c/n,r=Mathf.CeilToInt(range/C.Bucket);
            int best=-1,bestPriority=-1,seen=0;float bestDist=float.MaxValue,bestHP=float.MaxValue;
            // Centre-first bucket rings keep acquisition local even in tightly packed stress tests.
            for(int ring=0;ring<=r;ring++)for(int dz=-ring;dz<=ring;dz++){
                int z=cz+dz;if((uint)z>=n)continue;
                for(int dx=-ring;dx<=ring;dx+=(Mathf.Abs(dz)==ring||ring==0?1:2*ring)){
                    int x=cx+dx;if((uint)x>=n)continue;
                    for(int j=s.Head(z*n+x,enemy);j>=0;j=s.E[j].NextLink){
                        ref Entity b=ref s.E[j];if(!C.CanHit(a.Kind,b.Kind))continue;float dist=(b.P-a.P).sqrMagnitude;
                        if(dist>range*range||!w.Fog.Visible(a.Team,b.P))continue;
                        if(a.Kind==Kind.Cruiser&&C.S(b.Kind).Domain==Domain.Air&&dist>Mathf.Pow(C.CruiserAA*C.Acquisition,2))continue;
                        int priority=(C.CanHit(b.Kind,a.Kind)?C.ThreatPriority:0)+(C.Bonus(a.Kind,b.Kind)>C.BonusThreshold?C.BonusPriority:0);
                        if((a.Kind==Kind.AA||a.Kind==Kind.Fighter)&&b.Kind==Kind.Bomber)priority+=C.SpecialistPriority;
                        if(a.Kind==Kind.Artillery)priority+=C.SpecialistPriority*NearbyCount(b.P,enemy,spec.Splash);
                        if(priority>bestPriority||(priority==bestPriority&&(dist<bestDist||(Mathf.Approximately(dist,bestDist)&&b.HP<bestHP)))){
                            bestPriority=priority;bestDist=dist;bestHP=b.HP;best=j;}
                        if(++seen>=C.TargetCandidates)return best;
                    }
                }
            }
            return best;
        }
        public int NearbyCount(Vector2 p,int team,float radius){
            int n=s.GridN,lo=s.BucketAt(p-Vector2.one*radius),hi=s.BucketAt(p+Vector2.one*radius),count=0;
            for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)
                for(int j=s.Head(z*n+x,team);j>=0;j=s.E[j].NextLink)if((s.E[j].P-p).sqrMagnitude<=radius*radius&&++count>=C.ClusterCountCap)return count;
            return count;
        }
        public bool Fire(int id,int target){
            ref Entity a=ref s.E[id];ref Entity b=ref s.E[target];ref readonly Spec spec=ref C.S(a.Kind);
            if(a.Cooldown>0||!C.CanHit(a.Kind,b.Kind)||!w.Fog.Visible(a.Team,b.P))return false;
            float d=Vector2.Distance(a.P,b.P);if(d>C.RangeFor(a.Kind,b.Kind)||d<spec.Minimum)return false;
            a.Cooldown=spec.Reload;float duration=a.Kind==Kind.Artillery?C.ArtilleryFlight:Mathf.Clamp(d/C.ShellSpeed,C.ShellMinFlight,C.ShellMaxFlight);
            var shot=new Shot{A=a.P,B=b.P,Kind=a.Kind,Team=a.Team,Target=s.Key(target),Remaining=duration,Duration=duration,
                FromH=w.Altitude(a)+2,ToH=w.Altitude(b)+1};Fired++;
            if(ShotCount<Shots.Length)Shots[ShotCount++]=shot;else Impact(shot);return true;
        }
        public void Impact(in Shot shot){
            ref readonly Spec spec=ref C.S(shot.Kind);
            int struck=s.Resolve(shot.Target);bool metal=struck>=0&&(s.E[struck].P-shot.B).sqrMagnitude<C.S(s.E[struck].Kind).Radius*C.S(s.E[struck].Kind).Radius;
            if(spec.Splash<=0){int target=s.Resolve(shot.Target);if(target>=0)w.Damage(target,spec.Damage*C.Bonus(shot.Kind,s.E[target].Kind),shot.Kind);}
            else{
                int n=s.GridN,lo=s.BucketAt(shot.B-Vector2.one*spec.Splash),hi=s.BucketAt(shot.B+Vector2.one*spec.Splash);
                for(int t=0;t<2;t++){if(t==shot.Team&&shot.Kind==Kind.Bomber)continue;
                    for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)
                        for(int j=s.Head(z*n+x,t);j>=0;){ref Entity b=ref s.E[j];int next=b.NextLink;
                            if(C.CanHit(shot.Kind,b.Kind)){float d=Vector2.Distance(b.P,shot.B);
                                if(d<=spec.Splash)w.Damage(j,spec.Damage*C.Bonus(shot.Kind,b.Kind)*(1-C.SplashFalloff*d/spec.Splash),shot.Kind);}j=next;}
                }
            }
            Effect(shot.B,shot.Kind,shot.Team,false,0,metal,shot.ToH);
        }
        public void Effect(Vector2 p,Kind k,int t,bool wreck,float angle,bool metal=false,float altitude=0){
            if(BurstCount>=C.Effects)return;var effect=new Burst{P=p,Kind=k,Team=t,Life=wreck?C.WreckLife:C.ImpactLife,Wreck=wreck,Heading=angle,Metal=metal,Altitude=altitude};
            Bursts[BurstCount++]=effect;VisualImpact?.Invoke(effect);
        }
        public void BeginTick(){shotCursor=ShotCount-1;effectCursor=BurstCount-1;}
        public bool Advance(float dt,int budget){
            shotCursor=Mathf.Min(shotCursor,ShotCount-1);effectCursor=Mathf.Min(effectCursor,BurstCount-1);
            while(shotCursor>=0&&budget-->0){int i=shotCursor--;Shots[i].Remaining-=dt;if(Shots[i].Remaining>0)continue;
                Impact(Shots[i]);Shots[i]=Shots[--ShotCount];}
            while(effectCursor>=0&&budget-->0){int i=effectCursor--;Bursts[i].Age+=dt;if(Bursts[i].Age>=Bursts[i].Life)Bursts[i]=Bursts[--BurstCount];}
            return shotCursor<0&&effectCursor<0;
        }
    }
}
