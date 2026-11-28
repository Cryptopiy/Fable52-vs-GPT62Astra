using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class World
    {
        public readonly BattleMap Map; public readonly Entities S; public readonly Visibility Fog; public readonly Navigation Nav; public readonly Combat Guns;
        public float Time;public int Ticks,Winner=-1,Moving;public bool EnemyPassive,Judge=true;
        public string Message=""; public float MessageUntil;
        public event Action<int> Removing;
        public event Action<int,Kind> Attacked;
        public bool TickInProgress {get;private set;}
        int tickCursor,tickMoving;bool flights;
        public World(BattleMap map,bool commanders=true){
            Map=map;S=new Entities(map.Size);Fog=new Visibility(map.Size);Nav=new Navigation(map);Guns=new Combat(this);
            if(commanders)for(int t=0;t<2;t++){int id=Spawn(Kind.Commander,t,map.Starts[t]);Fog.Observe(id,S.E[id]);S.Built[t]=0;}
        }
        public void Tell(string s){Message=s;MessageUntil=UnityEngine.Time.realtimeSinceStartup+4;}
        public bool Room(Vector2 p,Kind k){
            ref readonly Spec a=ref C.S(k);float radius=a.Radius+10;int n=S.GridN,lo=S.BucketAt(p-Vector2.one*radius),hi=S.BucketAt(p+Vector2.one*radius);
            for(int t=0;t<2;t++)for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)for(int id=S.Head(z*n+x,t);id>=0;id=S.E[id].NextLink){
                ref Entity e=ref S.E[id];ref readonly Spec b=ref C.S(e.Kind);if(b.Domain!=a.Domain)continue;
                float gap=(a.Radius+b.Radius)*C.Movement.DeploymentClearance;if((e.P-p).sqrMagnitude<gap*gap)return false;}
            return true;
        }
        public int Spawn(Kind k,int team,Vector2 p,bool complete=true){
            p=Map.Clamp(p);Domain d=C.S(k).Domain;
            if(!C.Building(k)&&d!=Domain.Air&&!Map.Pass(Map.Cell(p),d)){int cell=Map.Nearest(p,d);if(cell<0)return -1;p=Map.Center(cell);}
            int id=S.Add(k,team,p,complete);if(id<0){Tell(C.Building(k)?"Building cap reached":"Unit cap reached");return -1;}
            return id;
        }
        public float Altitude(in Entity e)=>Mathf.Max(0,Map.Height(e.P))+(C.S(e.Kind).Domain==Domain.Air?C.Cruise:0);
        public void Damage(int id,float amount,Kind source=Kind.Commander){
            ref Entity e=ref S.E[id];if(!e.Alive)return;e.HP-=amount;e.LastHit=Time;Attacked?.Invoke(id,source);if(e.HP<=0)Kill(id);
        }
        public void Kill(int id,bool effects=true){
            ref Entity e=ref S.E[id];if(!e.Alive)return;Removing?.Invoke(id);Fog.Forget(id,e);
            int t=e.Team;Kind k=e.Kind;if(effects)Guns.Effect(e.P,k,t,true,e.Heading);S.Remove(id);
            if(Judge&&Winner<0&&(k==Kind.Commander||(S.Units[t]+S.Structures[t]==0)))Winner=1-t;
        }
        public void Clear(int team=-1,bool buildings=true){
            for(int i=S.Alive-1;i>=0;i--){int id=S.Live[i];ref Entity e=ref S.E[id];
                if((team<0||e.Team==team)&&(buildings||!C.Building(e.Kind)))Kill(id,false);}
            if(team<0){Guns.ShotCount=Guns.BurstCount=0;if(S.Alive==0){TickInProgress=false;Moving=0;}}
        }
        public void BeginTick(){Time+=C.Tick;Ticks++;tickMoving=tickCursor=0;flights=true;TickInProgress=true;Guns.BeginTick();}
        public bool AdvanceTick(int batch){
            if(flights){flights=!Guns.Advance(C.Tick,batch);if(flights)return false;}
            int limit=Math.Min(S.Alive,tickCursor+batch);
            while(tickCursor<limit&&tickCursor<S.Alive){
                int id=S.Live[tickCursor++];ref Entity e=ref S.E[id];if(C.Building(e.Kind))continue;
                bool stationary=!e.Moving;e.Previous=e.P;e.Moving=false;e.Cooldown-=C.Tick;
                if(stationary&&e.Job.Mode==Order.Move&&Time-e.LastHit<C.ReturnFireWindow&&(Ticks+id)%C.SeekPhases==0&&!(EnemyPassive&&e.Team==1)){
                    int target=Guns.Acquire(id);if(target>=0)Guns.Fire(id,target);}
                DoUnit(id);if(e.Moving)tickMoving++;
            }
            if(tickCursor<S.Alive)return false;Moving=tickMoving;TickInProgress=false;return true;
        }
        public void Step(){if(!TickInProgress)BeginTick();while(!AdvanceTick(C.Slots)){}}
        void DoUnit(int id){
            ref Entity e=ref S.E[id];ref readonly Spec spec=ref C.S(e.Kind);Order mode=e.Job.Mode;
            bool passive=EnemyPassive&&e.Team==1;int focus=passive?-1:S.Resolve(e.Focus);
            int assigned=S.Resolve(e.Job.Target);
            if(focus>=0&&(!Fog.Visible(e.Team,S.E[focus].P)||!C.CanHit(e.Kind,S.E[focus].Kind)))focus=-1;
            if(mode==Order.Attack&&assigned>=0&&C.CanHit(e.Kind,S.E[assigned].Kind)&&Fog.Visible(e.Team,S.E[assigned].P)&&!passive)focus=assigned;
            else if(mode!=Order.Move&&(Ticks+id)%C.SeekPhases==0&&!passive&&spec.Mask!=0){
                int found=Guns.Acquire(id);if(found>=0||mode!=Order.Attack)focus=found;}
            if(mode==Order.Move||passive)focus=-1;e.Focus=S.Key(focus);
            Vector2 goal=e.Job.Point,slot=e.Job.Offset;bool walk=true,task=false;
            if(e.RunRemaining>0&&e.Kind==Kind.Bomber){
                goal=e.RunEnd;slot=default;e.RunRemaining-=spec.Speed*C.Tick;
            }else if(focus>=0){
                Vector2 enemy=S.E[focus].P,delta=enemy-e.P;float distance=delta.magnitude;
                if(mode!=Order.Attack&&(distance>spec.Range*C.Acquisition*C.TargetLeash&&e.Kind!=Kind.Bomber)) {e.Focus=-1;return;}
                if(e.Kind==Kind.Bomber&&distance>C.BombRelease&&distance<=spec.Range&&mode!=Order.Hold){goal=enemy;slot=default;}
                else if(distance<=C.RangeFor(e.Kind,S.E[focus].Kind)&&distance>=spec.Minimum){
                    e.Heading=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
                    bool fired=Guns.Fire(id,focus);walk=false;
                    if(e.Kind==Kind.Bomber){Vector2 dir=delta.sqrMagnitude>1?delta.normalized:new Vector2(Mathf.Sin(e.Heading*Mathf.Deg2Rad),Mathf.Cos(e.Heading*Mathf.Deg2Rad));
                        goal=Map.Clamp(enemy+dir*C.BomberRun);e.RunEnd=goal;e.RunRemaining=C.BomberRun+(fired?distance:0);slot=default;walk=true;}
                }else if(mode==Order.Hold)walk=false;
                else{goal=distance<spec.Minimum?Map.Clamp(e.P-delta.normalized*(spec.Minimum-distance+C.ArtilleryBackoff)):enemy;slot=default;}
            }else{
                if(mode==Order.Hold)return;
                if(mode==Order.Idle||mode==Order.Stop){goal=e.Anchor;slot=default;if((goal-e.P).sqrMagnitude<C.IdleRadius*C.IdleRadius)return;}
                if(mode==Order.Guard&&assigned>=0)goal=S.E[assigned].P;
                if(mode==Order.Guard&&(goal+slot-e.P).sqrMagnitude<C.Doctrine.FieldGuard*C.Doctrine.FieldGuard)return;
                if(mode==Order.Attack&&assigned<0){S.Next(id);return;}task=true;
            }
            if(!walk)return;
            Vector2 point=Nav.Waypoint(e.P,goal,slot,spec.Domain,out bool end,out bool projected);
            Vector2 offset=point-e.P;float dist=offset.magnitude;
            if(dist<C.Arrival){if(task&&end&&mode!=Order.Guard&&mode!=Order.Idle&&mode!=Order.Stop){if(projected&&e.Team==0)Tell("Destination unreachable · reached nearest accessible ground or water");S.Next(id);}return;}
            Vector2 step=offset*(Mathf.Min(spec.Speed*C.Tick,dist)/dist);
            if(spec.Domain!=Domain.Air){
                Vector2 repulse=Separation(id,e,spec);
                Vector2 adjusted=step+Vector2.ClampMagnitude(repulse,1)*step.magnitude*C.Avoidance;
                if(Nav.Direct(e.P,Map.Clamp(e.P+adjusted),spec.Domain))step=adjusted;
                else if(!Nav.Direct(e.P,Map.Clamp(e.P+step),spec.Domain))return;
            }
            e.P=Map.Clamp(e.P+step);e.Moving=true;e.Heading=Mathf.Atan2(step.x,step.y)*Mathf.Rad2Deg;S.Relink(id);
        }
        Vector2 Separation(int id,in Entity e,in Spec spec){
            Vector2 result=default;float radius=spec.Radius+10;int n=S.GridN;
            int lo=S.BucketAt(e.P-Vector2.one*radius),hi=S.BucketAt(e.P+Vector2.one*radius);
            for(int t=0;t<2;t++){int tested=0;
                for(int z=lo/n;z<=hi/n&&tested<C.LocalSamples;z++)for(int x=lo%n;x<=hi%n&&tested<C.LocalSamples;x++)
                    for(int j=S.Head(z*n+x,t);j>=0&&tested<C.LocalSamples;j=S.E[j].NextLink,tested++){
                        ref Entity other=ref S.E[j];if(j==id||C.S(other.Kind).Domain!=spec.Domain||C.Building(other.Kind))continue;
                        Vector2 away=e.P-other.P;float sq=away.sqrMagnitude,sep=(spec.Radius+C.S(other.Kind).Radius)*C.Movement.Separation;
                        if(sq<.001f)result+=id<j?Vector2.left:Vector2.right;
                        else if(sq<sep*sep)result+=away.normalized*(1-Mathf.Sqrt(sq)/sep);
                    }}
            return result;
        }
    }
}
