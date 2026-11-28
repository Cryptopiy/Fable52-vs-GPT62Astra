using System;
using UnityEngine;

namespace WarStrategy
{
    public static class AiChecks
    {
        public static void Adapt(Kind threat,int count,Action<bool,string> report){
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m);var e=new Economy(w);var ai=new Opponent(w,e);
            Vector2 baseP=m.Starts[1],point=baseP+Vector2.down*278;
            if(threat==Kind.Battleship)point=m.Center(m.Nearest(baseP,Domain.Naval));
            for(int j=0;j<count;j++){
                Vector2 at=point+C.Disc(j,threat==Kind.Battleship?2:3);
                int id=w.Spawn(threat,0,at);w.S.Give(id,new Instruction(Order.Hold,at));
            }
            w.Fog.Update(w.S,true);int response=0,peakSeen=0;float first=-1;
            for(int j=0;j<910;j++){
                w.Nav.Work();w.Step();if(j%5==0)w.Fog.Update(w.S,true);e.Step(true);ai.Step();
                peakSeen=Math.Max(peakSeen,(int)ai.Intel.Counts[(int)threat]);if(first<0&&peakSeen>0)first=w.Time;
                response=threat==Kind.Bomber?ai.Queued(Kind.AA)+ai.Queued(Kind.Fighter):threat==Kind.Tank?ai.Queued(Kind.Infantry):
                    threat==Kind.APC?ai.Queued(Kind.Tank):threat==Kind.Infantry?ai.Queued(Kind.APC):ai.Queued(Kind.Bomber)+ai.Queued(Kind.Destroyer);
                if(first>=0&&response>=(threat==Kind.Bomber?10:1))break;
                if(w.Winner>=0)break;
            }
            report(peakSeen==count&&first>=0&&w.Time-first<=90&&response>=(threat==Kind.Bomber?10:1),
                $"W-79 {count} {C.S(threat).Name} · seen {peakSeen}, counters queued/built {response}, elapsed {w.Time-first:F1}s");
        }
        public static void Doctrine(Action<bool,string> check){
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m);var e=new Economy(w);var ai=new Opponent(w,e);
            void Advance(int ticks){for(int j=0;j<ticks;j++){w.Nav.Work();w.Step();w.Fog.Update(w.S,true);e.Step(ai.Enabled);ai.Step();}}
            Advance(190);int factory=-1;for(int j=0;j<w.S.BuildingCount;j++){int id=w.S.Buildings[j];if(w.S.E[id].Team==1&&w.S.E[id].Kind==Kind.GroundFactory)factory=id;}
            bool began=factory>=0&&w.S.E[factory].Complete;int original=w.S.Key(factory);if(factory>=0)w.Kill(factory,false);
            Advance(400);bool rebuilt=false;for(int j=0;j<w.S.BuildingCount;j++){int id=w.S.Buildings[j];if(w.S.E[id].Team==1&&w.S.E[id].Kind==Kind.GroundFactory&&w.S.Key(id)!=original)rebuilt=true;}
            check(began&&rebuilt,"W-64/73 normal AI rebuilds a destroyed first Ground Factory through its commander");
            int robot=w.S.Commanders[1];Vector2 home=m.Starts[1];w.S.E[robot].Previous=w.S.E[robot].P=m.Center(m.Nearest(home+Vector2.down*120,Domain.Ground));w.S.Relink(robot);
            for(int j=0;j<12;j++)w.Spawn(Kind.Infantry,1,home+C.Disc(j,5));
            w.Damage(robot,C.S(Kind.Commander).HP*.70f,Kind.Artillery);Advance(18);
            bool relief=false;for(int j=0;j<w.S.Alive;j++){ref Entity u=ref w.S.E[w.S.Live[j]];if(u.Team==1&&u.Kind==Kind.Infantry&&u.Job.Mode==Order.AttackMove)relief=true;}
            check(w.S.E[robot].Job.Mode==Order.Move&&(w.S.E[robot].Job.Point-home).sqrMagnitude<1&&relief,"W-67/69/71 damaged commander withdraws and reserves receive relief orders");
            var targetWorld=new World(new BattleMap(C.Small,C.SmallSeed));var supply=new Economy(targetWorld);var opponent=new Opponent(targetWorld,supply);var tm=targetWorld.Map;
            targetWorld.Spawn(Kind.Scout,0,tm.Fields[0].P);for(int j=0;j<41;j++)supply.Step(true);
            int mine=supply.DebugBuilding(Kind.Extractor,0,tm.Fields[0].P);
            supply.DebugBuilding(Kind.GroundFactory,0,tm.Starts[0]+Vector2.up*75);
            targetWorld.Spawn(Kind.Recon,1,tm.Starts[0]+Vector2.up*310);targetWorld.Fog.Update(targetWorld.S,true);opponent.Intel.Sense();
            opponent.Intel.ChooseTarget(3);bool weak=mine>=0&&opponent.Intel.HasTarget&&(opponent.Intel.Target-targetWorld.S.E[mine].P).sqrMagnitude<1;
            opponent.Intel.ChooseTarget(40);check(weak&&(opponent.Intel.Target-tm.Starts[0]).sqrMagnitude<1,"W-68 remembered extractor priority and killable commander priority");
        }
        public static void CoastalCampaign(Action<bool,string> check){
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m);var eco=new Economy(w);var ai=new Opponent(w,eco);
            Vector2 home=m.Starts[1],sea=m.Center(m.Nearest(home,Domain.Naval));
            for(int j=0;j<6;j++){int ship=w.Spawn(Kind.Battleship,0,sea+C.Disc(j,9));w.S.Give(ship,new Instruction(Order.Hold,w.S.E[ship].P));}
            int yard=-1;bool launched=false;float shipTime=0;
            for(int tick=0;tick<3500&&!launched&&w.Winner<0;tick++){
                w.Nav.Work();w.Step();w.Fog.Update(w.S,true);eco.Step(true);ai.Step();
                for(int j=0;j<w.S.BuildingCount;j++){int id=w.S.Buildings[j];if(w.S.E[id].Team==1&&w.S.E[id].Kind==Kind.Shipyard&&w.S.E[id].Complete)yard=id;}
                launched=yard>=0&&w.S.Count[1,(int)Kind.Destroyer]+w.S.Count[1,(int)Kind.Battleship]>0;shipTime=w.Time;}
            int robot=w.S.Commanders[1];string builder=robot>=0?w.S.E[robot].Job.Mode+" at "+w.S.E[robot].P:"lost";
            bool legal=eco.FindSite(Kind.Shipyard,1,home+new Vector2(-48,-36),false,out var shore);
            check(launched&&w.S.Count[1,(int)Kind.AirFactory]>0,$"W-70 coastal campaign: paid shipyard {yard>=0}, operational red warship {launched}, time {shipTime:F1}s; bank {eco.Bank[1]:F0}, income {eco.Income[1]}, observed ships {ai.Intel.Sea}, plan {ai.EconomyPlan}, pending {eco.Plans[1].Active} {eco.Plans[1].P}, active {eco.Construction[1]}, commander {builder}, legal shore {legal} {shore}");
            int bomber=w.Spawn(Kind.Bomber,1,home+Vector2.right*8),fighter=w.Spawn(Kind.Fighter,1,home+Vector2.right*11);
            int contact=w.Spawn(Kind.Fighter,0,home+Vector2.down*345);w.S.Give(contact,new Instruction(Order.Hold,w.S.E[contact].P));
            bool escort=false;for(int j=0;j<50&&!escort;j++){w.Fog.Update(w.S,true);w.Nav.Work();w.Step();eco.Step(true);ai.Step();
                int target=w.S.Resolve(w.S.E[fighter].Job.Target);escort=w.S.E[fighter].Job.Mode==Order.Guard&&target>=0&&w.S.E[target].Kind==Kind.Bomber;}
            check(escort&&w.S.E[bomber].Alive,"W-66/70 observed fighter threat assigns a live fighter to bomber escort");
        }
    }
}
