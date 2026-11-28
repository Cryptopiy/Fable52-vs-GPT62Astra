using System;
using UnityEngine;

namespace WarStrategy
{
    public static class DetailChecks
    {
        public static void Geography(BattleMap m,Action<bool,string> check){
            int wetGroups=0;for(int i=0;i<m.Surface.Length;i++)wetGroups=Math.Max(wetGroups,m.Component[1][i]);
            bool[] border=new bool[wetGroups+1];int[] area=new int[wetGroups+1];int steep=0,bad=0;
            for(int i=0;i<m.Surface.Length;i++){int group=m.Component[1][i];if(group>0){area[group]++;if(i%m.N==0||i%m.N==m.N-1||i/m.N==0||i/m.N==m.N-1)border[group]=true;}
                if(m.SlopeAt(m.Center(i))>C.Slope){steep++;if(m.Pass(i,Domain.Ground))bad++;}}
            int lakes=0,seas=0;for(int k=1;k<=wetGroups;k++)if(area[k]>30){if(border[k])seas++;else lakes++;}
            int[] shore={0,0},near={0,0},shapes=new int[4];bool props=true;
            foreach(var p in m.Props){shapes[p.Shape]++;props&=!m.Pass(m.Cell(p.P),Domain.Ground)&&m.Pass(m.Cell(p.P),Domain.Air);}
            foreach(var f in m.Fields){int side=f.P.x<m.Size/2?0:1;if(Mathf.Abs(m.Bank(side,f.P.y)-f.P.x)<=150)shore[side]++;
                for(int t=0;t<2;t++)if((f.P-m.Starts[t]).magnitude<=800)near[t]++;}
            float coast0=(m.Center(m.Nearest(m.Starts[0],Domain.Naval))-m.Starts[0]).magnitude;
            float coast1=(m.Center(m.Nearest(m.Starts[1],Domain.Naval))-m.Starts[1]).magnitude;
            int scale=m.Size==C.Small?1:4;check(seas>=1&&lakes>=(scale==1?1:2)&&bad==0,$"W-02/04 {m.Size/1000}km border seas {seas}, lakes {lakes}, steep cells {steep}, traversable steep cells {bad}");
            check(props&&shapes[0]*shapes[1]>0&&shapes[2]*shapes[3]>0&&shapes[0]+shapes[1]==C.SmallTrees*scale&&shapes[2]+shapes[3]==C.SmallRocks*scale,
                $"W-03 {m.Size/1000}km verified {(shapes[0]+shapes[1])} blocking trees and {(shapes[2]+shapes[3])} rocks, four silhouettes");
            check(shore[0]>=3&&shore[1]>=3&&Math.Abs(near[0]-near[1])<=1&&coast0<=700&&coast1<=700,
                $"W-05/06 {m.Size/1000}km shore fields {shore[0]}/{shore[1]}, nearby fields {near[0]}/{near[1]}, water {coast0:F0}/{coast1:F0}m");
            long time=Timer.Now;var repeat=new BattleMap(m.Size,m.Seed);bool same=m.Props.Length==repeat.Props.Length;
            for(int i=0;i<m.Heights.Length&&same;i++)same=m.Heights[i]==repeat.Heights[i];
            for(int i=0;i<m.Props.Length&&same;i++)same=m.Props[i].P==repeat.Props[i].P&&m.Props[i].Shape==repeat.Props[i].Shape;
            double sec=Timer.Since(time)/1000;
            check(same&&sec<20,$"W-01 {m.Size/1000}km repeat seed {m.Seed}, all terrain samples and prop positions identical, {sec:F3}s");
        }
        public static void Construction(Action<bool,string> check){
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m);w.Judge=false;var econ=new Economy(w);int robot=w.S.Commanders[0];Vector2 home=m.Starts[0];
            bool ok=econ.FindSite(Kind.Storage,0,home+new Vector2(-40,25),false,out Vector2 site)&&econ.Request(Kind.Storage,0,site);
            int storage=econ.Construction[0];if(!ok||storage<0){check(false,"W-36 no normal construction site");return;}
            for(int i=0;i<15;i++)econ.Step(true);float start=econ.Sites[storage].Progress;Vector2 old=w.S.E[robot].P;
            w.S.E[robot].P=home+Vector2.right*380;w.S.Relink(robot);for(int i=0;i<20;i++)econ.Step(true);bool paused=econ.Sites[storage].Progress==start;
            w.S.E[robot].P=old;w.S.Relink(robot);econ.Step(true);bool advanced=econ.Sites[storage].Progress>start;
            bool blocked=!m.Pass(m.Cell(site),Domain.Ground);econ.Cancel(storage,0);
            check(paused&&advanced&&econ.Bank[0]==C.StartingBank,"W-36/42 construction pauses away from commander, resumes, refunds paid cost");
            check(blocked&&m.Pass(m.Cell(site),Domain.Ground),"W-56 footprint closes and reopens ground navigation");
            int f1=econ.DebugBuilding(Kind.GroundFactory,0,home+new Vector2(50,45)),f2=econ.DebugBuilding(Kind.GroundFactory,0,home+new Vector2(-55,-45));
            bool parallel=f1>=0&&f2>=0&&econ.Enqueue(f1,Kind.Scout)&&econ.Enqueue(f2,Kind.Scout);
            for(int i=0;i<43;i++)econ.Step(true);check(parallel&&w.S.Count[0,(int)Kind.Scout]==2,"W-38/39 two factories deliver in parallel");
            econ.Enqueue(f1,Kind.Tank);econ.Step(true);econ.Credit(0,C.Grant);econ.Cancel(f1,0);
            bool preserved=econ.Bank[0]==econ.Capacity[0]&&econ.RefundDue[0]==C.S(Kind.Tank).Cost;
            econ.Enqueue(f1,Kind.Tank);econ.Step(true);
            check(preserved&&econ.RefundDue[0]==0&&econ.Bank[0]==econ.Capacity[0],"W-42 full-bank refunds survive until the next debit creates room");
            int yard=econ.DebugBuilding(Kind.Shipyard,0,home);bool coastal=yard>=0&&econ.Enqueue(yard,Kind.Destroyer);
            for(int i=0;i<165;i++)econ.Step(true);for(int i=0;i<w.S.Alive;i++){ref Entity u=ref w.S.E[w.S.Live[i]];if(u.Kind==Kind.Destroyer)coastal&=m.Pass(m.Cell(u.P),Domain.Naval);}
            check(coastal&&w.S.Count[0,(int)Kind.Destroyer]==1,"W-37/38 shipyard footprint straddles shore and produces in water");
            int a=econ.DebugBuilding(Kind.Storage,0,home+Vector2.up*103),b=econ.DebugBuilding(Kind.Storage,0,home+Vector2.down*104);
            check(a>=0&&b>=0&&econ.Capacity[0]==C.BaseCapacity+2*C.StorageCapacity,"W-39 cumulative storage");
            int built=w.S.Structures[0];while(w.S.Structures[0]<C.BuildingCap)w.S.Add(Kind.Storage,0,home);
            check(w.S.Add(Kind.Storage,0,home)<0&&built>0,"W-39 sixty-building hard cap");
        }
        public static void Orders(Action<bool,string> check){
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m,false);w.Judge=false;var s=w.S;Vector2 p=m.Starts[0];
            int unit=w.Spawn(Kind.Recon,0,p);s.Give(unit,new Instruction(Order.Patrol,p+Vector2.right*120));s.Give(unit,new Instruction(Order.Patrol,p+Vector2.up*120),true);
            bool east=false,north=false,back=false;for(int i=0;i<100;i++){w.Step();var pos=s.E[unit].P;east|=pos.x>p.x+105;north|=pos.y>p.y+105;if(north&&pos.x>p.x+105)back=true;}
            check(east&&north&&back&&s.E[unit].QCount>0,"W-48/50 multi-point recon patrol cycles through queued points");
            int guard=w.Spawn(Kind.Fighter,0,p);s.Give(guard,new Instruction(Order.Guard,p,s.Key(unit)));s.Give(unit,new Instruction(Order.Hold,p));
            for(int i=0;i<80;i++)w.Step();check((s.E[guard].P-s.E[unit].P).magnitude<26,"W-46/47 guard follows a live friendly target");
            var ai=new Opponent(w,new Economy(w));int enemy=w.Spawn(Kind.Tank,1,p+Vector2.up*70);int blue=w.Spawn(Kind.Tank,0,p);
            s.Give(enemy,new Instruction(Order.AttackMove,p));ai.Toggle(false);bool idle=s.E[enemy].Job.Mode==Order.Idle;
            w.Fog.Update(s,true);s.Give(blue,new Instruction(Order.Hold,p));long shots=w.Guns.Fired;for(int i=0;i<24;i++)w.Step();
            check(idle&&w.Guns.Fired>shots,"W-58 AI off clears strategic orders and retains local defence");
            int key=s.Key(unit);w.Kill(unit,false);int next=w.Spawn(Kind.Recon,0,p);check(s.Resolve(key)<0&&s.Resolve(s.Key(next))==next,"W-78 stale order handles stay invalid after slot reuse");
        }
        public static void Groups(Game g,Action<bool,string> check){
            var s=g.W.S;var sel=g.Select;Vector2 p=g.W.Map.Starts[0];int a=g.W.Spawn(Kind.Scout,0,p+Vector2.right*35),b=g.W.Spawn(Kind.Fighter,0,p+Vector2.up*30);
            sel.Clear();sel.Add(a);sel.Add(b);sel.Group(0,true,1);sel.Clear();sel.Group(0,false,2);sel.Group(0,false,2.1f);
            check(sel.Count==2&&(g.Rig.Focus-(s.E[a].P+s.E[b].P)/2).magnitude<1,"W-45 assign, recall and double-tap a mixed control group");
            g.W.Kill(a,false);sel.Group(0,false,3);check(sel.Count==1&&sel.Ids[0]==b,"W-44/45 dead group members are removed");
            g.W.Kill(b,false);sel.Clear();g.Rig.Home();g.Rig.Apply();
        }
    }
}
