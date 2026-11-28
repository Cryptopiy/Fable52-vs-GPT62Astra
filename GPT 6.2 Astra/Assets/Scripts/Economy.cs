using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class Site
    {
        public readonly Kind[] Queue=new Kind[C.FactoryQueue];
        public int Count,Field=-1,Id=-1;public bool Paid;public float Work,Progress;public Vector2 Rally,Exit;
    }
    public struct Blueprint { public bool Active; public Kind Kind; public Vector2 P; }
    public sealed class Economy
    {
        readonly World w;readonly Entities s;readonly Site[] pool=new Site[2*C.BuildingCap];
        public readonly Site[] Sites=new Site[C.Slots];
        public readonly float[] Bank={C.StartingBank,C.StartingBank},Income=new float[2];
        public readonly float[] RefundDue=new float[2];
        public readonly int[] Capacity={C.BaseCapacity,C.BaseCapacity},Construction={-1,-1};
        public readonly Blueprint[] Plans=new Blueprint[2];
        public Economy(World world){w=world;s=w.S;for(int i=0;i<pool.Length;i++)pool[i]=new Site();w.Removing+=OnRemoval;}
        void Redeem(int t){float amount=Mathf.Min(RefundDue[t],Mathf.Max(0,Capacity[t]-Bank[t]));RefundDue[t]-=amount;Bank[t]+=amount;}
        void Debit(int t,float amount){Bank[t]-=amount;Redeem(t);}
        void Refund(int t,float amount){RefundDue[t]+=amount;Redeem(t);}
        public void Credit(int t,float amount){Redeem(t);Bank[t]=Mathf.Min(Capacity[t],Bank[t]+amount);}
        public int FieldAt(Vector2 p,float radius=C.FieldClearance){int best=-1;float sq=radius*radius;
            for(int i=0;i<w.Map.Fields.Length;i++){float d=(w.Map.Fields[i].P-p).sqrMagnitude;if(d<=sq){sq=d;best=i;}}return best;}
        public bool CanPlace(Kind k,int t,Vector2 point,bool debug,out Vector2 p,out int field){
            p=w.Map.Clamp(point);field=FieldAt(p,k==Kind.Extractor?C.CaptureRange:C.S(k).Radius+C.DepositMargin);
            if(!C.Building(k))return false;
            if(k==Kind.Extractor){if(field<0||w.Map.Fields[field].Extractor>=0||w.Map.Fields[field].Owner!=t)return false;p=w.Map.Fields[field].P;}
            else if(field>=0)return false;
            if(!debug&&!w.Fog.Explored(t,p))return false;
            float r=C.S(k).Radius;bool land=false,water=false;
            if(p.x<r||p.y<r||p.x>w.Map.Size-r||p.y>w.Map.Size-r)return false;
            for(int iz=-1;iz<=1;iz++)for(int ix=-1;ix<=1;ix++){
                Vector2 q=p+new Vector2(ix*r,iz*r);int idx=w.Map.Cell(q);bool wet=w.Map.Height(q)<=0;
                if(w.Map.Blocks[idx]!=0||w.Map.Woods[idx]!=0||w.Map.SlopeAt(q)>C.BuildingSlope)return false;
                if(wet)water=true;else land=true;
            }
            return k==Kind.Shipyard?land&&water:land&&!water;
        }
        public bool FindSite(Kind k,int t,Vector2 around,bool debug,out Vector2 p){
            if(k==Kind.Extractor){p=around;return CanPlace(k,t,around,debug,out p,out _);}
            if(k==Kind.Shipyard){
                int wet=w.Map.Nearest(around,Domain.Naval);if(wet<0){p=around;return false;}
                around=w.Map.Center(wet);
            }
            for(int i=0;i<C.SiteCandidates;i++){Vector2 at=around+C.Disc(i,C.SiteSpacing);if(CanPlace(k,t,at,debug,out p,out _)&&
                    (s.Commanders[t]<0||(s.E[s.Commanders[t]].P-p).sqrMagnitude>C.RobotClearance*C.RobotClearance))return true;}
            p=around;return false;
        }
        public bool Request(Kind k,int team,Vector2 at){
            int commander=s.Commanders[team];if(commander<0||Construction[team]>=0||Plans[team].Active){w.Tell("Main Robot is busy");return false;}
            if(Bank[team]<C.S(k).Cost){w.Tell("Not enough resources");return false;}
            if(!CanPlace(k,team,at,false,out var p,out _)){w.Tell("Cannot build here");return false;}
            if(s.Structures[team]>=C.BuildingCap){w.Tell("Building cap reached");return false;}
            Plans[team]=new Blueprint{Active=true,Kind=k,P=p};
            if((s.E[commander].P-p).sqrMagnitude>C.BuildReach*C.BuildReach){
                Vector2 approach=p+(s.E[commander].P-p).normalized*(C.S(k).Radius+C.BuildApproach);
                s.Give(commander,new Instruction(Order.Move,approach));
            }else Begin(team);
            return true;
        }
        void Begin(int t){
            var plan=Plans[t];Plans[t].Active=false;
            if(Bank[t]<C.S(plan.Kind).Cost||!CanPlace(plan.Kind,t,plan.P,false,out var p,out int f)){w.Tell("Cannot start construction");return;}
            int id=AddSite(plan.Kind,t,p,f,false);if(id<0)return;Debit(t,C.S(plan.Kind).Cost);Construction[t]=id;
            int robot=s.Commanders[t];if(robot>=0)s.Give(robot,new Instruction(Order.Hold,s.E[robot].P));
        }
        public int DebugBuilding(Kind k,int t,Vector2 at){
            if(!FindSite(k,t,at,true,out var p)||!CanPlace(k,t,p,true,out p,out int f)){w.Tell("Cannot build here");return -1;}
            return AddSite(k,t,p,f,true);
        }
        int AddSite(Kind k,int team,Vector2 p,int f,bool done){
            int id=w.Spawn(k,team,p,done);if(id<0)return -1;
            Site site=null;for(int i=0;i<pool.Length;i++)if(pool[i].Id<0){site=pool[i];break;}
            site.Id=id;site.Field=f;site.Count=0;site.Work=0;site.Paid=false;site.Progress=done?1:0;
            w.Map.Footprint(p,C.S(k).Radius,1);
            // A scout may be standing on the deposit it just captured. Move occupants to its accessible perimeter.
            float reach=C.S(k).Radius+C.NavCell;int grid=s.GridN,lo=s.BucketAt(p-Vector2.one*reach),hi=s.BucketAt(p+Vector2.one*reach);
            for(int t=0;t<2;t++)for(int z=lo/grid;z<=hi/grid;z++)for(int x=lo%grid;x<=hi%grid;x++)
                for(int unit=s.Head(z*grid+x,t);unit>=0;){ref Entity u=ref s.E[unit];int next=u.NextLink;
                    if(!C.Building(u.Kind)&&C.S(u.Kind).Domain==Domain.Ground&&!w.Map.Pass(w.Map.Cell(u.P),Domain.Ground)){
                        int edge=w.Map.Nearest(u.P,Domain.Ground);if(edge>=0){u.Previous=u.P=w.Map.Center(edge);u.Anchor=u.P;s.Relink(unit);}}unit=next;}
            Domain d=k==Kind.Shipyard?Domain.Naval:Domain.Ground;
            int exit=w.Map.Nearest(p+Vector2.up*(C.S(k).Radius+18),d);site.Exit=exit>=0?w.Map.Center(exit):p;
            site.Rally=site.Exit;Sites[id]=site;if(k==Kind.Extractor)w.Map.Fields[f].Extractor=id;
            if(done)Recount();return id;
        }
        void Recount(){
            Capacity[0]=Capacity[1]=C.BaseCapacity;Income[0]=Income[1]=0;
            for(int i=0;i<s.BuildingCount;i++){int id=s.Buildings[i];ref Entity e=ref s.E[id];if(!e.Complete||Sites[id]==null)continue;
                if(e.Kind==Kind.Storage)Capacity[e.Team]+=C.StorageCapacity;
                if(e.Kind==Kind.Extractor&&w.Map.Fields[Sites[id].Field].Owner==e.Team)Income[e.Team]+=C.Income;}
            for(int t=0;t<2;t++){Bank[t]=Mathf.Min(Bank[t],Capacity[t]);Redeem(t);}
        }
        void OnRemoval(int id){
            Site site=Sites[id];if(site==null)return;
            ref Entity e=ref s.E[id];w.Map.Footprint(e.P,C.S(e.Kind).Radius,-1);
            if(site.Field>=0&&e.Kind==Kind.Extractor)w.Map.Fields[site.Field].Extractor=-1;
            if(Construction[e.Team]==id)Construction[e.Team]=-1;site.Id=-1;Sites[id]=null;Recount();
        }
        public bool Enqueue(int id,Kind k){
            if(id<0||Sites[id]==null||!s.E[id].Complete||k==Kind.Commander||C.Building(k)||s.E[id].Kind!=C.Producer(k))return false;
            Site site=Sites[id];if(site.Count==C.FactoryQueue){w.Tell("Production queue full");return false;}
            if(s.Units[s.E[id].Team]>=C.UnitCap){w.Tell("Unit cap reached");return false;}
            site.Queue[site.Count++]=k;return true;
        }
        public void Cancel(int id,int index){
            if(id<0||Sites[id]==null)return;Site site=Sites[id];ref Entity e=ref s.E[id];
            if(!e.Complete){Refund(e.Team,C.S(e.Kind).Cost);w.Kill(id,false);return;}
            if(index<0||index>=site.Count)return;
            if(index==0){if(site.Paid)Refund(e.Team,C.S(site.Queue[0]).Cost);site.Paid=false;site.Work=0;}
            for(int j=index+1;j<site.Count;j++)site.Queue[j-1]=site.Queue[j];site.Count--;
        }
        public bool Presence(Vector2 p,int team){
            int n=s.GridN,lo=s.BucketAt(p-Vector2.one*C.CaptureRange),hi=s.BucketAt(p+Vector2.one*C.CaptureRange);
            for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)
                for(int id=s.Head(z*n+x,team);id>=0;id=s.E[id].NextLink)
                    if(!C.Building(s.E[id].Kind)&&(s.E[id].P-p).sqrMagnitude<=C.CaptureRange*C.CaptureRange)return true;
            return false;
        }
        public void Step(bool aiOn){
            for(int i=0;i<w.Map.Fields.Length;i++){
                ref Deposit f=ref w.Map.Fields[i];bool a=Presence(f.P,0),b=Presence(f.P,1);if(a&&b)continue;
                int t=a?0:b&&aiOn?1:-1;
                if(t<0||f.Owner==t){f.Progress=0;f.Claimant=-1;continue;}
                if(t!=f.Claimant){f.Claimant=t;f.Progress=0;}f.Progress+=C.Tick;
                if(f.Progress+.0001f>=C.CaptureTime){if(f.Extractor>=0)w.Kill(f.Extractor);f.Owner=t;f.Progress=0;f.Claimant=-1;}
            }
            for(int t=0;t<2;t++){Credit(t,Income[t]*C.Tick);int robot=s.Commanders[t];
                if((t==0||aiOn)&&Plans[t].Active&&robot>=0&&(s.E[robot].P-Plans[t].P).sqrMagnitude<=C.BuildReach*C.BuildReach)Begin(t);}
            for(int i=0;i<s.BuildingCount;i++){
                int id=s.Buildings[i];ref Entity e=ref s.E[id];Site site=Sites[id];if(site==null||(e.Team==1&&!aiOn))continue;
                if(!e.Complete){int robot=s.Commanders[e.Team];if(robot<0||(s.E[robot].P-e.P).sqrMagnitude>C.BuildReach*C.BuildReach)continue;
                    site.Progress+=C.Tick/C.S(e.Kind).Seconds;if(site.Progress+.0001f>=1){site.Progress=1;e.Complete=true;Construction[e.Team]=-1;Recount();}continue;}
                if(site.Count==0)continue;Kind k=site.Queue[0];ref readonly Spec spec=ref C.S(k);
                if(!site.Paid){if(Bank[e.Team]<spec.Cost)continue;Debit(e.Team,spec.Cost);site.Paid=true;}
                site.Work+=C.Tick;if(site.Work+.0001f<spec.Seconds)continue;
                if(s.Units[e.Team]>=C.UnitCap){w.Tell("Unit cap reached");continue;}
                int unit=w.Spawn(k,e.Team,site.Exit+C.Disc((w.Ticks+id)%11,spec.Radius));
                if(unit>=0)s.Give(unit,new Instruction(Order.Move,site.Rally+C.Disc(unit%12,2)));
                site.Paid=false;Cancel(id,0);
            }
        }
    }
}
