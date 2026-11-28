using System;
using System.Collections;
using UnityEngine;

namespace WarStrategy
{
    // Exercises the same command, selection, placement and spawn services used by the interactive HUD.
    public static class AcceptanceRun
    {
        public static IEnumerator Run(Game g,string mode){
            int failures=0;void Check(bool ok,string name){Debug.Log((ok?"ACCEPT PASS ":"ACCEPT FAIL ")+name);if(!ok)failures++;}
            if(mode=="menu"){g.gameObject.AddComponent<InputCheckDriver>().Begin(g);yield break;}
            if(mode=="panel-bench"){yield return InterfaceChecks.LaunchBenchmark(g);yield break;}
            if(mode=="pace"){yield return Pacing(g,Check);g.Exit(failures==0?0:1);yield break;}
            if(mode=="scale"){yield return Scale(g,Check);g.Exit(failures==0?0:1);yield break;}
            if(mode=="film"){yield return Film(g);g.Exit(0);yield break;}
            g.SimPaused=true;g.Rig.TargetHeight=g.Rig.Height=C.Closest;g.Rig.Apply();yield return null;
            float low=g.Rig.Cam.transform.position.y-g.W.Map.Height(g.Rig.Focus);g.Rig.Height=g.Rig.TargetHeight=g.Rig.Maximum;g.Rig.Apply();yield return null;
            bool fits=true;for(int x=0;x<2;x++)for(int z=0;z<2;z++){Vector3 v=g.Rig.Cam.WorldToViewportPoint(new Vector3(x*g.W.Map.Size,0,z*g.W.Map.Size));fits&=v.x>=0&&v.x<=1&&v.y>=0&&v.y<=1;}
            Check(low<=6.01f&&fits,$"camera {g.MapChoice/1000}km minimum height {low:F2}m, all four corners {fits}");
            g.Rig.Home();g.Rig.Height=g.Rig.TargetHeight=C.HomeHeight;g.Rig.Apply();g.SimPaused=false;g.SetSpeed(4);
            if(mode=="large"){
                var s=g.W.S;Vector2 end=g.W.Map.Center(g.W.Map.Nearest(g.W.Map.Starts[1]+Vector2.down*310,Domain.Ground));g.Function(2);g.Select.SpawnAt(Kind.Tank,0,g.W.Map.Starts[0],200);
                while(g.Spawner.Busy)yield return null;g.Select.AllCombat();g.Select.Issue(Order.Move,end);
                g.Rig.TargetHeight=g.Rig.Height=g.Rig.Maximum;g.Rig.Apply();float until=g.W.Time+835;int arrived=0;
                do{yield return null;arrived=0;for(int i=0;i<g.Select.Count;i++)if((s.E[g.Select.Ids[i]].P-end).magnitude<145)arrived++;}
                while(arrived<200&&g.W.Time<until&&g.Page==Page.Battle);
                Check(arrived==200,$"200 ground units cross 10km map; {arrived} within 145m at {g.W.Time:F1}s");
                g.W.Fog.Reveal=true;g.Log("Reveal map true");g.SetSpeed(1);yield return new WaitForSecondsRealtime(5);
                Check(g.Perf.Last.Average>=30,$"W-07 whole 10km revealed view {g.Perf.Last.Average:F1} FPS, 1% low {g.Perf.Last.Low:F1}");
            }else{
                var w=g.W;var s=w.S;var e=g.Econ;int robot=s.Commanders[0];g.Select.Add(robot);
                bool site=e.FindSite(Kind.GroundFactory,0,w.Map.Starts[0]+new Vector2(38,38),false,out var location)&&e.Request(Kind.GroundFactory,0,location);
                yield return Until(g,()=>s.Count[0,(int)Kind.GroundFactory]>0&&e.Construction[0]<0,65);
                int factory=Find(g,Kind.GroundFactory,0);Check(site&&factory>=0&&s.E[factory].Complete,"select Main Robot and build Ground Factory");
                if(factory>=0){foreach(Kind k in new[]{Kind.Scout,Kind.Tank,Kind.APC,Kind.Infantry,Kind.AA})e.Enqueue(factory,k);
                    yield return Until(g,()=>e.Sites[factory].Count==0,110);}
                g.Rig.Home();g.Rig.Apply();g.Select.Box(new Rect(0,0,Screen.width,Screen.height),false);
                bool commands=g.Select.Count>=5;Vector2 rally=w.Map.Starts[0]+Vector2.up*70;
                foreach(Order order in new[]{Order.Move,Order.AttackMove,Order.Guard,Order.Patrol}){g.Select.Arm(order);g.Select.Issue(order,rally);g.Select.HasOrder=false;
                    commands&=g.Select.Count>0&&s.E[g.Select.Ids[0]].Job.Mode==order;yield return null;}
                Check(commands,"five distinct factory products, camera-box selection and four orders");
                int scout=Find(g,Kind.Scout,0);Vector2 field=w.Map.Fields[0].P;
                if(scout>=0)s.Give(scout,new Instruction(Order.Guard,field));s.Give(robot,new Instruction(Order.Move,field+Vector2.right*33));
                yield return Until(g,()=>w.Map.Fields[0].Owner==0,55);
                bool extractor=e.Request(Kind.Extractor,0,field);yield return Until(g,()=>e.Income[0]>0,45);
                Check(extractor&&e.Income[0]>0,$"scout capture and extractor income +{e.Income[0]}/s");
                g.Function(2);g.ShowAI=true;
                float observation=w.Time;yield return DefendBase(g,robot,field,observation+600);
                Check(w.Time-observation>=599.9f&&g.Page==Page.Battle&&g.AI.FirstExtractor>=0&&g.AI.Waves>0,
                    $"observed {w.Time-observation:F1}s at 8×; AI extractor {g.AI.FirstExtractor:F1}s, first wave {g.AI.FirstWave:F1}s, waves {g.AI.Waves}");
                g.SetSpeed(1);g.Function(3);g.Function(1);var enemy=w.Map.Starts[0]+Vector2.up*155;g.Rig.Focus=enemy;g.Rig.Height=g.Rig.TargetHeight=350;g.Rig.Apply();
                g.Select.SpawnAt(Kind.Bomber,1,enemy,100);g.Select.SpawnAt(Kind.AA,0,enemy+Vector2.right*85,50);while(g.Spawner.Busy)yield return null;
                bool masks=!C.CanHit(Kind.AA,Kind.Tank)&&C.CanHit(Kind.AA,Kind.Bomber)&&!C.CanHit(Kind.Bomber,Kind.Fighter);
                Check(!g.AI.Enabled&&masks,"F3 off; panel deployed 100 enemy Bombers and 50 player AA");
                g.Select.SpawnAt(Kind.Tank,0,enemy+Vector2.right*102,1000);g.Select.SpawnAt(Kind.Tank,1,enemy-Vector2.right*105,1000);
                while(g.Spawner.Busy)yield return null;g.SetSpeed(1);yield return new WaitForSecondsRealtime(5);
                Check(g.DebugView&&g.Page==Page.Battle,$"F1 active stress battle: 2,000 tanks deployed, trailing FPS {g.Perf.Last.Average:F1}, 1% low {g.Perf.Last.Low:F1}");
            }
            g.Function(8);yield return null;g.Function(12);yield return new WaitForSecondsRealtime(.65f);
            Check(g.Clean,"F8 clean view and F12 timestamped screenshot");g.Exit(failures==0?0:1);
        }
        static int Find(Game g,Kind k,int team){for(int i=0;i<g.W.S.Alive;i++){int id=g.W.S.Live[i];if(g.W.S.E[id].Kind==k&&g.W.S.E[id].Team==team)return id;}return -1;}
        static IEnumerator Until(Game g,Func<bool> condition,float gameSeconds){float end=g.W.Time+gameSeconds;while(!condition()&&g.W.Time<end&&g.Page==Page.Battle)yield return null;}
        static IEnumerator DefendBase(Game g,int robot,Vector2 field,float end){
            var w=g.W;var e=g.Econ;var s=w.S;int assigned=0;float next=0;
            if(e.FindSite(Kind.GroundFactory,0,field+Vector2.up*55,false,out var site))e.Request(Kind.GroundFactory,0,site);
            while(w.Time<end&&g.Page==Page.Battle){
                if(w.Time>=next){next=w.Time+2;
                    for(int i=0;i<s.BuildingCount;i++){int id=s.Buildings[i];if(s.E[id].Team!=0||s.E[id].Kind!=Kind.GroundFactory||!s.E[id].Complete)continue;
                        Site factory=e.Sites[id];factory.Rally=field+Vector2.up*64;
                        if(factory.Count<2){Kind k=assigned%4==0?Kind.Tank:assigned%4==1?Kind.Infantry:Kind.AA;if(e.Enqueue(id,k))assigned++;}}
                    // Deploy paid defenders around the commander's site as each factory delivers them.
                    for(int j=0;j<s.Alive;j++){int id=s.Live[j];Entity u=s.E[id];
                        if(u.Team!=0||C.Building(u.Kind)||u.Kind==Kind.Commander||u.Kind==Kind.Scout||u.Job.Mode==Order.Guard)continue;
                        Vector2 post=s.E[robot].P+C.Disc(id%36,9);s.Give(id,new Instruction(Order.Guard,post));}}
                yield return null;}
        }
        static IEnumerator Pacing(Game g,Action<bool,string> check){
            g.SimPaused=true;var w=g.W;int batches=0;
            while(w.Time<2700&&w.Winner<0){
                long clock=Timer.Now;do{w.Nav.Work();w.Step();if(w.Ticks%4==0)w.Fog.Update(w.S,true);g.Econ.Step(true);g.AI.Step();}
                while(Timer.Since(clock)<34&&w.Time<2700&&w.Winner<0);
                if(++batches%200==0)Debug.Log($"PACING {w.Time:F0}s income {g.Econ.Income[1]} units {w.S.Units[1]} known {g.AI.Intel.HasTarget} waves {g.AI.Waves}");yield return null;
            }
            check(g.AI.FirstExtractor>0&&g.AI.FirstExtractor<=240,$"W-75 first extractor {g.AI.FirstExtractor:F1}s");
            check(g.AI.FirstWave>0&&g.AI.FirstWave<=720,$"W-75 first wave {g.AI.FirstWave:F1}s");
            check(w.Winner==1,$"W-75 idle-player outcome winner {w.Winner} after {w.Time:F1}s");
        }
        static IEnumerator Scale(Game g,Action<bool,string> check){
            g.W.Judge=false;g.Function(2);g.Function(1);g.Select.SpawnAt(Kind.Scout,0,g.W.Map.Starts[0],5000);g.Select.SpawnAt(Kind.Infantry,1,g.W.Map.Starts[1],5000);
            double spawnWorst=0,last=Time.realtimeSinceStartupAsDouble;
            while(g.Spawner.Busy){yield return null;double stamp=Time.realtimeSinceStartupAsDouble;spawnWorst=Math.Max(spawnWorst,(stamp-last)*1000);last=stamp;}
            check(spawnWorst<250&&g.W.S.Count[0,(int)Kind.Scout]==5000&&g.W.S.Count[1,(int)Kind.Infantry]>=5000,$"W-59 two 5,000-unit panel batches, worst deployment frame {spawnWorst:F2}ms");
            long start=Timer.Now;g.Select.AllCombat();double select=Timer.Since(start);g.Select.Issue(Order.Move,g.W.Map.Starts[1]);
            double until=Time.realtimeSinceStartupAsDouble+13,ai=0,fog=0,fogMax=0;int n=0;
            while(Time.realtimeSinceStartupAsDouble<until){yield return null;ai+=g.Perf.Cpu.AI;fog+=g.Perf.Cpu.Fog;fogMax=Math.Max(fogMax,g.Perf.Cpu.Fog);n++;}
            check(select<60,$"W-44 selected {g.Select.Count} in {select:F2}ms");
            check(fogMax<3,$"W-19 5,000 own moving scouts, fog mean {fog/n:F2}ms peak {fogMax:F2}ms");
            check(ai/n<2&&g.AI.PeakStepMs<8,$"W-72 5,000 enemy units, AI mean {ai/n:F3}ms peak {g.AI.PeakStepMs:F2}ms");
        }
        static IEnumerator Film(Game g){
            g.Function(2);g.W.Fog.Reveal=true;g.Log("Reveal map true");var p=g.W.Map.Starts[0];
            g.Econ.DebugBuilding(Kind.GroundFactory,0,p+new Vector2(40,40));g.Econ.DebugBuilding(Kind.Storage,0,p+new Vector2(-40,15));
            foreach(Kind k in new[]{Kind.Tank,Kind.APC,Kind.Infantry,Kind.Scout,Kind.AA,Kind.Fighter})g.Select.SpawnAt(k,0,p+C.Disc((int)k,17),3);
            while(g.Spawner.Busy)yield return null;g.Rig.Height=g.Rig.TargetHeight=130;g.Rig.Apply();g.Select.Add(g.W.S.Commanders[0]);g.Function(2);
            g.Select.Issue(Order.Patrol,p+new Vector2(65,32));g.Select.Issue(Order.Patrol,p+new Vector2(45,-35),-1,true);
            yield return new WaitForSecondsRealtime(1);g.Screenshot();yield return new WaitForSecondsRealtime(.8f);g.Function(8);yield return null;g.Screenshot();yield return new WaitForSecondsRealtime(1);
            float z=g.W.Map.Size*.41f;Vector2 coast=new Vector2(g.W.Map.Bank(0,z),z);
            foreach(Kind k in C.Mix){Domain d=C.S(k).Domain;Vector2 station=coast+new Vector2(d==Domain.Naval?-60:d==Domain.Air?15:65,((int)k%6-3)*18);
                if(d!=Domain.Air)station=g.W.Map.Center(g.W.Map.Nearest(station,d));g.Select.SpawnAt(k,0,station,2);}
            while(g.Spawner.Busy)yield return null;g.Rig.Focus=coast;g.Rig.Yaw=-15;g.Rig.Height=g.Rig.TargetHeight=157;g.Rig.Apply();
            yield return new WaitForSecondsRealtime(.6f);g.Screenshot();yield return new WaitForSecondsRealtime(.7f);
        }
    }
}
