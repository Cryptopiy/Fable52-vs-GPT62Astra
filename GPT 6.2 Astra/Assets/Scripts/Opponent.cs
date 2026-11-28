using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class Opponent
    {
        readonly World w;readonly Entities s;readonly Economy e;readonly System.Random rng;
        public readonly Intelligence Intel;public bool Enabled=true;
        public string EconomyPlan="Establish ground production",ArmyPlan="Assemble reserve",ScoutPlan="Survey approaches",Reason="Balanced reconnaissance";
        public Kind Production=Kind.Scout;public int Waves,FieldTarget=-1;public float FirstExtractor=-1,FirstWave=-1,PeakStepMs;
        public readonly int[] Groups=new int[6]; readonly byte[] roles=new byte[C.Slots]; readonly int[] roleKeys=new int[C.Slots];
        public readonly int[] GroupCount=new int[6];
        readonly int[] squadStrength=new int[(C.Slots/C.SquadSize+1)*6],casualties=new int[(C.Slots/C.SquadSize+1)*6];
        readonly float[] lossTime=new float[(C.Slots/C.SquadSize+1)*6],regroupUntil=new float[(C.Slots/C.SquadSize+1)*6];
        int relief=-1;
        readonly int[] escort=new int[C.Slots];
        public static readonly string[] RoleNames={"Base defence","Field defence","Attack wave","Scouts","Naval","Air cover"};
        float nextSense=C.FirstSense,nextEconomy=C.FirstEconomy,nextArmy=C.FirstArmy,nextWave=C.FirstWaveEarliest;
        int cursor,cycle,survey;Vector2 attack,alarm;float alarmUntil,coastalAlarm,airAlarm;int nearestReserve=-1;
        public Opponent(World world,Economy economy){w=world;s=w.S;e=economy;Intel=new Intelligence(w);rng=new System.Random(C.AISeed);w.Removing+=Lost;w.Attacked+=UnderFire;}
        void UnderFire(int id,Kind source){
            if(!Enabled||s.E[id].Team!=1)return;
            bool site=C.Building(s.E[id].Kind)||s.E[id].Kind==Kind.Commander;
            if(site||w.Time>=alarmUntil){alarm=s.E[id].P;alarmUntil=w.Time+C.ThreatMemory;}
            if(Intel.Counts[(int)source]<=0)return;
            if(C.S(source).Domain==Domain.Naval)coastalAlarm=w.Time+C.ThreatMemory*C.Doctrine.AttackMemory;
            if(C.S(source).Domain==Domain.Air)airAlarm=w.Time+C.ThreatMemory*C.Doctrine.AttackMemory;
        }
        int Squad(int id,int role)=>id/C.SquadSize*6+role;
        void Unassign(int id){if(roleKeys[id]!=s.Key(id))return;int role=roles[id];Groups[role]--;
            if(--squadStrength[Squad(id,role)]==0)GroupCount[role]--;roleKeys[id]=0;}
        void Lost(int id){if(roleKeys[id]!=s.Key(id))return;int group=Squad(id,roles[id]);
            if(w.Time-lossTime[group]>C.ThreatMemory)casualties[group]=0;lossTime[group]=w.Time;
            if(++casualties[group]>=C.LossesToRetreat)regroupUntil[group]=w.Time+C.RegroupTime;Unassign(id);}
        void Role(int id,int role){if(roleKeys[id]==s.Key(id)&&roles[id]==role)return;Unassign(id);roles[id]=(byte)role;roleKeys[id]=s.Key(id);Groups[role]++;
            if(squadStrength[Squad(id,role)]++==0)GroupCount[role]++;}
        public void Toggle(bool value){
            if(Enabled==value)return;Enabled=value;
            if(!value){for(int i=0;i<s.Alive;i++){int id=s.Live[i];if(s.E[id].Team==1&&!C.Building(s.E[id].Kind))s.Give(id,new Instruction(Order.Idle,s.E[id].P));}}
        }
        public void Step(){
            if(!Enabled||s.Commanders[1]<0||w.Winner>=0)return;long clock=System.Diagnostics.Stopwatch.GetTimestamp();
            if(w.Time>=nextSense){Intel.Sense();nextSense=w.Time+C.AISensePeriod;}
            if(w.Time>=nextEconomy){Economics();nextEconomy=w.Time+C.AIPeriod;}
            if(w.Time>=nextArmy){Army();nextArmy=w.Time+C.AIPeriod*C.Doctrine.ArmyInterval;}
            float ms=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-clock)*1000.0/System.Diagnostics.Stopwatch.Frequency);PeakStepMs=Mathf.Max(PeakStepMs,ms);
        }
        int Count(Kind k)=>s.Count[1,(int)k];
        public int Queued(Kind k){int n=Count(k);for(int i=0;i<s.BuildingCount;i++){int id=s.Buildings[i];if(s.E[id].Team!=1)continue;
                var site=e.Sites[id];if(site==null)continue;for(int j=0;j<site.Count;j++)if(site.Queue[j]==k)n++;}return n;}
        int NearestField(Vector2 p,bool owned){
            int best=-1;float dist=float.MaxValue;
            for(int i=0;i<Intel.Fields.Length;i++){int owner=Intel.Fields[i];if(owner==-2||(owned?owner!=1:owner==1))continue;
                ref Deposit f=ref w.Map.Fields[i];if(owned&&Intel.Extracted[i])continue;float sq=(f.P-p).sqrMagnitude;if(sq<dist){dist=sq;best=i;}}
            return best;
        }
        void Economics(){
            int robot=s.Commanders[1];Vector2 home=w.Map.Starts[1];float[] sight=Intel.Counts;
            bool bomb=sight[(int)Kind.Bomber]>=C.Doctrine.BomberContact||airAlarm>w.Time, ships=Intel.Sea>=C.Doctrine.ShipContact,fighters=sight[(int)Kind.Fighter]>=C.Doctrine.FighterContact;
            bool armor=sight[(int)Kind.Tank]>=C.Doctrine.TankContact,apc=sight[(int)Kind.APC]>=C.Doctrine.ApcContact,inf=sight[(int)Kind.Infantry]>=C.Doctrine.InfantryContact;
            Kind preferred=Kind.Scout;
            if(bomb||(Intel.Air>0&&Queued(Kind.AA)==0)){preferred=Kind.AA;Reason="Air contact → mobile AA and fighters";}
            else if(coastalAlarm>w.Time){preferred=Kind.Artillery;Reason="Coastal attack → artillery, cruisers and bombers";}
            else if(ships){preferred=Kind.Bomber;Reason="Naval contact → bombers and destroyers";}
            else if(armor){preferred=Kind.Infantry;Reason="Tank contact → anti-armor infantry";}
            else if(apc){preferred=Kind.Tank;Reason="APC contact → tanks";}
            else if(inf){preferred=Kind.APC;Reason="Infantry contact → APCs";}
            else {Reason=fighters?"Fighter contact → interceptors and AA cover":"Balanced reconnaissance";preferred=Balanced();}
            Production=preferred;
            if(Count(Kind.Extractor)>0&&FirstExtractor<0&&e.Income[1]>0)FirstExtractor=w.Time;
            FieldTarget=NearestField(home,false);
            if(s.E[robot].HP<C.S(Kind.Commander).HP*C.RetreatHealth&&w.Time-s.E[robot].LastHit<C.ThreatMemory){
                s.Give(robot,new Instruction(Order.Move,home));EconomyPlan="Commander withdrawing";return;}
            if(e.Plans[1].Active||e.Construction[1]>=0){
                Vector2 at=e.Plans[1].Active?e.Plans[1].P:s.E[e.Construction[1]].P;
                if((s.E[robot].P-at).sqrMagnitude>C.BuildReach*C.BuildReach)Give(robot,Order.Move,at+(s.E[robot].P-at).normalized*(C.BuildReach*.5f));}
            if(e.Construction[1]<0&&!e.Plans[1].Active){
                int owned=NearestField(home,true);Kind building=Kind.Commander;Vector2 location=home+C.Doctrine.FirstFactoryOffset;
                if(Count(Kind.GroundFactory)==0)building=Kind.GroundFactory;
                else if(Count(Kind.Extractor)==0&&owned>=0){building=Kind.Extractor;location=w.Map.Fields[owned].P;}
                else if(Count(Kind.Extractor)==0&&FieldTarget>=0){
                    Vector2 field=w.Map.Fields[FieldTarget].P;
                    if((s.E[robot].P-field).sqrMagnitude>C.CaptureRange*C.CaptureRange)Give(robot,Order.Move,field);
                    EconomyPlan="Secure first deposit";}
                else if(bomb&&Count(Kind.AirFactory)==0)building=Kind.AirFactory;
                else if(ships&&Count(Kind.AirFactory)==0)building=Kind.AirFactory;
                else if(Count(Kind.Shipyard)==0&&(ships||e.Income[1]>=C.Doctrine.SeaIncomeFields*C.Income)&&e.Bank[1]>C.Doctrine.ShipyardReserve)building=Kind.Shipyard;
                else if(e.Bank[1]>C.Doctrine.StorageTrigger*e.Capacity[1])building=Kind.Storage;
                else if(Count(Kind.AirFactory)==0&&(e.Income[1]>0||w.Time>C.Doctrine.AirFactoryTime))building=Kind.AirFactory;
                else if(Count(Kind.GroundFactory)<Mathf.Min(C.Doctrine.FactoryLimit,1+(int)e.Income[1]/C.Income)&&e.Bank[1]>C.Doctrine.FactoryReserve)building=Kind.GroundFactory;
                else if(owned>=0&&e.Bank[1]>=C.S(Kind.Extractor).Cost){building=Kind.Extractor;location=w.Map.Fields[owned].P;}
                if(building!=Kind.Commander&&e.Bank[1]>=C.S(building).Cost){
                    if(e.FindSite(building,1,location,false,out var p)&&e.Request(building,1,p))EconomyPlan="Construct "+C.S(building).Name;
                }else if(Count(Kind.Extractor)==0&&FieldTarget>=0&&owned<0&&w.Time>C.Doctrine.FirstCaptureTime){
                    Vector2 f=w.Map.Fields[FieldTarget].P;if((s.E[robot].P-f).sqrMagnitude>C.CaptureRange*C.CaptureRange)Give(robot,Order.Move,f);EconomyPlan="Secure first deposit";}
            }
            for(int i=0;i<s.BuildingCount;i++){int id=s.Buildings[i];ref Entity fac=ref s.E[id];if(fac.Team!=1||!fac.Complete||!C.Factory(fac.Kind))continue;
                var site=e.Sites[id];Kind choice;bool urgent=false;
                if(fac.Kind==Kind.GroundFactory){
                    if(bomb||armor||apc||inf||coastalAlarm>w.Time||Intel.Air>0&&Queued(Kind.AA)==0){choice=preferred;if(C.Producer(choice)!=fac.Kind)choice=Kind.AA;urgent=true;}
                    else choice=Balanced();
                }else if(fac.Kind==Kind.AirFactory){
                    if(bomb||fighters){choice=Kind.Fighter;urgent=true;}
                    else if(ships){choice=Kind.Bomber;urgent=true;}
                    else if(Queued(Kind.Recon)==0)choice=Kind.Recon;
                    else if(sight[(int)Kind.AA]>0&&Count(Kind.Fighter)==0)choice=Kind.Fighter;
                    else choice=cycle%C.Doctrine.AirCycle==0?Kind.Fighter:Kind.Bomber;
                }else{choice=coastalAlarm>w.Time?Kind.Cruiser:ships?((cycle+1)%C.Doctrine.CapitalShipCycle==0?Kind.Battleship:Kind.Destroyer):Kind.Cruiser;urgent=ships;}
                if(urgent&&site.Count>1&&site.Queue[site.Count-1]!=choice)while(site.Count>(site.Paid?1:0))e.Cancel(id,site.Count-1);
                if(e.Income[1]==0&&e.Bank[1]<C.S(Kind.Extractor).Cost+C.S(Kind.Battleship).Cost){
                    while(site.Count>(site.Paid?1:0))e.Cancel(id,site.Count-1);continue;}
                int wanted=urgent?C.AAResponse:C.Doctrine.OrdinaryQueue;while(site.Count<wanted&&e.Enqueue(id,choice)){}
            }
            cycle++;
        }
        Kind Balanced(){
            if(Queued(Kind.Scout)<C.Doctrine.InitialScouts)return Kind.Scout;
            return C.Doctrine.GroundMix[cycle%C.Doctrine.GroundMix.Length];
        }
        void Give(int id,Order order,Vector2 p,int target=-1){
            ref Entity u=ref s.E[id];if(u.Job.Mode==order&&u.Job.Target==s.Key(target)&&(u.Job.Point-p).sqrMagnitude<C.Doctrine.OrderTolerance*C.Doctrine.OrderTolerance)return;
            s.Give(id,new Instruction(order,p,s.Key(target)));
        }
        Vector2 Survey(){
            Vector2 baseP=w.Map.Starts[1];survey++;
            Vector2 opposite=w.Map.Clamp(new Vector2(w.Map.Size-baseP.x,w.Map.Size-baseP.y));
            if(survey%C.Doctrine.SurveyHomeInterval==1&&!w.Fog.Explored(1,opposite))return opposite;
            for(int k=0;k<C.Doctrine.ScoutCandidates;k++){int a=survey+k;Vector2 p=new Vector2(
                    ((a*C.Doctrine.SurveyXStride)%C.Doctrine.SurveyColumns+.5f)/C.Doctrine.SurveyColumns*w.Map.Size,
                    ((a*C.Doctrine.SurveyZStride)%C.Doctrine.SurveyRows+.5f)/C.Doctrine.SurveyRows*w.Map.Size);
                if(!w.Fog.Explored(1,p)&&!Intel.Dangerous(p))return p;}
            return w.Map.Clamp(new Vector2((float)rng.NextDouble()*w.Map.Size,(float)rng.NextDouble()*w.Map.Size));
        }
        int Cover(Vector2 p){
            int n=s.GridN,lo=s.BucketAt(p-Vector2.one*C.Doctrine.CoverRange),hi=s.BucketAt(p+Vector2.one*C.Doctrine.CoverRange),best=-1;float sq=C.Doctrine.CoverRange*C.Doctrine.CoverRange;
            for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)for(int id=s.Head(z*n+x,1);id>=0;id=s.E[id].NextLink){
                ref Entity u=ref s.E[id];if(u.Kind!=Kind.Fighter&&u.Kind!=Kind.AA)continue;float d=(u.P-p).sqrMagnitude;if(d<sq){sq=d;best=id;}}
            return best;
        }
        void Army(){
            int robot=s.Commanders[1],strength=s.Units[1]-Count(Kind.Scout)-Count(Kind.Recon)-1;
            Vector2 home=w.Map.Starts[1];Intel.ChooseTarget(strength);
            for(int i=0;i<s.BuildingCount;i++){ref Entity b=ref s.E[s.Buildings[i]];if(b.Team==1&&w.Time-b.LastHit<C.ThreatMemory){alarm=b.P;alarmUntil=w.Time+C.ThreatMemory;}}
            if(w.Time-s.E[robot].LastHit<C.ThreatMemory){alarm=s.E[robot].P;alarmUntil=w.Time+C.ThreatMemory;}
            if(w.Time>=nextWave&&strength>=Mathf.Max(C.WaveMin,(Intel.Ground+Intel.Air*C.Doctrine.EstimateAir)*C.Doctrine.EstimateGround)&&Intel.HasTarget){
                Waves++;if(FirstWave<0)FirstWave=w.Time;attack=Intel.Target;nextWave=w.Time+C.WaveInterval;ArmyPlan="Concentrate on known enemy site";}
            if(strength<C.WaveMin/2&&Waves>0)ArmyPlan="Withdraw and regroup";
            int rounds=Math.Min(s.Alive,C.AIOrders*2),sent=0;float closest=float.MaxValue;nearestReserve=-1;
            for(int i=0;i<rounds&&sent<C.AIOrders;i++){if(cursor>=s.Alive)cursor=0;int id=s.Live[cursor++];ref Entity u=ref s.E[id];
                if(u.Team!=1||C.Building(u.Kind)||u.Kind==Kind.Commander)continue;sent++;
                if(w.Time-u.LastHit<C.Doctrine.RecentUnitHit){alarm=u.P;alarmUntil=w.Time+C.ThreatMemory;}
                if(u.Kind==Kind.Scout||u.Kind==Kind.Recon){Role(id,3);
                    if(FieldTarget>=0&&u.Kind==Kind.Scout&&(id%2==0||Count(Kind.Extractor)==0)){Give(id,Order.Guard,w.Map.Fields[FieldTarget].P);ScoutPlan="Survey and secure fields";}
                    else if(u.Job.Mode!=Order.Patrol||(u.P-u.Job.Point).sqrMagnitude<C.Doctrine.SurveyArrival*C.Doctrine.SurveyArrival){
                        Vector2 destination=Survey(),delta=destination-u.P;int samples=Mathf.CeilToInt(delta.magnitude/C.Bucket);
                        for(int j=1;j<=samples;j++){Vector2 sample=u.P+delta*((float)j/samples);if(!Intel.Dangerous(sample))continue;
                            Vector2 side=new Vector2(-delta.y,delta.x).normalized*C.ScoutDetour;
                            destination=w.Map.Clamp(Intel.Dangerous(sample+side)?sample-side:sample+side);break;}Give(id,Order.Patrol,destination);}continue;}
                int group=Squad(id,roles[id]);if(regroupUntil[group]>w.Time){Give(id,Order.Move,home);continue;}
                if(u.HP<C.S(u.Kind).HP*C.RetreatHealth&&w.Time-u.LastHit<C.Doctrine.RetreatWindow){Role(id,0);Give(id,Order.Move,home);continue;}
                if(C.S(u.Kind).Domain==Domain.Naval){Role(id,4);Vector2 coast=Intel.HasTarget?Intel.Target:w.Map.Fields[FieldTarget>=0?FieldTarget:1].P;
                    if(u.Kind!=Kind.Cruiser&&Intel.Sea>0&&w.Time-Intel.SeaSeen<C.MemorySeconds)coast=Intel.SeaPosition;
                    Give(id,Order.AttackMove,coast);continue;}
                bool coverNeeded=Intel.Counts[(int)Kind.Fighter]+Intel.Counts[(int)Kind.AA]>0;
                if(u.Kind==Kind.Fighter&&coverNeeded){int protectedUnit=s.Resolve(escort[id]);if(protectedUnit>=0&&s.E[protectedUnit].Kind==Kind.Bomber){
                        Role(id,5);Give(id,Order.Guard,s.E[protectedUnit].P,protectedUnit);continue;}}
                if(u.Kind==Kind.Bomber&&coverNeeded){
                    int cover=Cover(u.P);if(cover<0){Role(id,5);Give(id,Order.Guard,home,robot);continue;}
                    if(s.E[cover].Kind==Kind.AA&&Waves>0){Role(id,5);Give(id,Order.Guard,s.E[cover].P,cover);continue;}
                    if(s.E[cover].Kind==Kind.Fighter){escort[cover]=s.Key(id);Give(cover,Order.Guard,u.P,id);}
                }
                if(alarmUntil>w.Time){float distance=(u.P-alarm).sqrMagnitude;if(distance<closest){closest=distance;nearestReserve=id;}}
                if(alarmUntil>w.Time&&((u.P-alarm).sqrMagnitude<C.Doctrine.GuardRange*C.Doctrine.GuardRange||group==relief)){Role(id,0);Give(id,Order.AttackMove,alarm);continue;}
                if(id%C.Doctrine.FieldGuardEvery==0||u.Kind==Kind.AA&&id%C.Doctrine.AAGuardEvery==0){int protect=robot;
                    for(int j=0;j<s.BuildingCount;j++){int b=s.Buildings[j];if(s.E[b].Kind==Kind.Extractor&&s.E[b].Team==1){protect=b;break;}}
                    Role(id,1);Give(id,Order.Guard,s.E[protect].P,protect);}
                else if(Waves>0&&strength>=C.WaveMin/2){Role(id,C.S(u.Kind).Domain==Domain.Air?5:2);Give(id,Order.AttackMove,attack);}
                else if(id%C.Doctrine.HoldEvery==0){Role(id,0);Give(id,Order.Hold,u.P);}
                else{Role(id,0);Give(id,Order.Guard,home,robot);}
            }
            if(nearestReserve>=0){relief=Squad(nearestReserve,roles[nearestReserve]);Role(nearestReserve,0);Give(nearestReserve,Order.AttackMove,alarm);}
        }
    }
}
