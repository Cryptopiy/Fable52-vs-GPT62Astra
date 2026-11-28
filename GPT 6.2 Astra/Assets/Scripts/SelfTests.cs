using System;
using System.Collections;
using UnityEngine;

namespace WarStrategy
{
    public static class SelfTests
    {
        public static IEnumerator Run(Game game){
            int pass=0,fail=0;double start=Time.realtimeSinceStartupAsDouble;
            void Check(bool value,string label){if(value)pass++;else fail++;Debug.Log((value?"PASS ":"FAIL ")+label);}
            game.Page=Page.Loading;game.LoadProgress=.1f;game.LoadText="Testing combat and terrain";yield return null;
            var small=new BattleMap(C.Small,C.SmallSeed);
            RunCase(()=>CombatChecks(small,Check),Check);yield return null;
            RunCase(()=>Duels(small,Check),Check);yield return null;
            RunCase(()=>SystemChecks.EconomyAndFog(Check),Check);yield return null;
            RunCase(()=>OrdersAndCap(small,Check),Check);yield return null;
            RunCase(()=>DetailChecks.Construction(Check),Check);yield return null;
            RunCase(()=>DetailChecks.Orders(Check),Check);yield return null;
            RunCase(()=>MapChecks(small,Check),Check);yield return null;
            RunCase(()=>MapChecks(new BattleMap(C.Large,C.LargeSeed),Check),Check);yield return null;
            foreach(var k in new[]{Kind.Bomber,Kind.Tank,Kind.Battleship}){RunCase(()=>AiChecks.Adapt(k,k==Kind.Bomber?100:k==Kind.Tank?80:60,Check),Check);yield return null;}
            RunCase(()=>AiChecks.Adapt(Kind.APC,35,Check),Check);yield return null;
            RunCase(()=>AiChecks.Adapt(Kind.Infantry,45,Check),Check);yield return null;
            RunCase(()=>AiChecks.Doctrine(Check),Check);yield return null;
            RunCase(()=>AiChecks.CoastalCampaign(Check),Check);yield return null;
            GC.Collect();game.Page=Page.Menu;game.StartMatch(C.Large,false);
            while(game.Page!=Page.Battle)yield return null;
            RunCase(()=>VisualChecks(game,Check),Check);yield return null;
            DetailChecks.Groups(game,Check);var w=game.W;Vector2 from=w.Map.Starts[0];game.Spawner.Queue(Kind.Tank,0,from,1000);while(game.Spawner.Busy)yield return null;
            game.Select.AllCombat();double settle=Time.realtimeSinceStartupAsDouble+2;
            while(Time.realtimeSinceStartupAsDouble<settle)yield return null;
            int idleFrames=0,movingFrames=0;double t0=Time.realtimeSinceStartupAsDouble,t=t0,worst=0;
            while(t-t0<5){yield return null;t=Time.realtimeSinceStartupAsDouble;idleFrames++;}double idle=idleFrames/(t-t0);
            long command=Timer.Now;game.Select.Issue(Order.Move,w.Map.Starts[1]);double commandMs=Timer.Since(command);
            t0=t=Time.realtimeSinceStartupAsDouble;while(t-t0<5){yield return null;double now=Time.realtimeSinceStartupAsDouble;worst=Math.Max(worst,(now-t)*1000);t=now;movingFrames++;}
            double moving=movingFrames/(t-t0);
            Check(moving>=.6*idle&&worst<=100&&commandMs<100&&game.Select.Count==1000,
                $"W-49/55 actual {(game.Headless?"headless":"rendered")} frames · idle {idle:F1} FPS, route {moving:F1}, worst {worst:F2} ms, command {commandMs:F2} ms");
            Debug.Log($"SELFTEST SUMMARY {pass} passed, {fail} failed in {Time.realtimeSinceStartupAsDouble-start:F2}s");game.Exit(fail==0?0:1);
        }
        static void VisualChecks(Game game,Action<bool,string> check){
            bool geometry=true,identification=true;int vertices=0;
            for(int i=0;i<C.Types;i++){var k=(Kind)i;var hull=Workshop.Body(k);var mount=Workshop.Mount(k);
                geometry&=hull.vertexCount>90&&hull.bounds.size.sqrMagnitude>1;vertices+=hull.vertexCount;
                bool accent=false;foreach(var c in hull.colors32)accent|=c.a==0;
                if(mount){foreach(var c in mount.colors32)accent|=c.a==0;UnityEngine.Object.Destroy(mount);}
                identification&=accent;UnityEngine.Object.Destroy(hull);}
            check(geometry&&identification,$"V-09/10 all {C.Types} production hulls have geometry and painted faction IDs ({vertices} body vertices)");
            if(game.Headless)return;
            bool saved=ExpeditionLook.High;
            foreach(bool high in new[]{true,false}){game.Look.Configure(high);int cap=game.View.ProbeEffectBudget();
                check(game.Look.HasProfile(high),"V-03/19 live volume, bloom, vignette, AA and cascade state "+ExpeditionLook.Preset);
                check(cap==(high?C.Visual.HighFX:C.Visual.FastFX),"V-14 effect pool refuses entry after "+cap+" on "+ExpeditionLook.Preset);
                float switchAt=high?C.Visual.HighDetailPixels:C.Visual.FastDetailPixels;
                check(ExpeditionLook.RichModel(switchAt)&&!ExpeditionLook.RichModel(switchAt-.1f),"V-11 projected model LOD crosses at "+switchAt+" pixels");}
            game.Look.Configure(saved);
        }
        static void RunCase(Action action,Action<bool,string> check){try{action();}catch(Exception ex){check(false,ex.GetType().Name+" "+ex.Message+" "+ex.StackTrace);}}
        static void CombatChecks(BattleMap map,Action<bool,string> check){
            int[] masks={3,3,3,3,3,4,1,4,3,0,5,2,2};bool allowed=true;
            var w=new World(map,false);w.Judge=false;Vector2 p=map.Starts[0];
            for(int a=0;a<C.FirstBuilding;a++)for(int d=0;d<3;d++){
                Kind target=d==0?Kind.Tank:d==1?Kind.Destroyer:Kind.Bomber;int atk=w.S.Add((Kind)a,0,p),b=w.S.Add(target,1,p+Vector2.right*72);
                // Fixtures share open coordinates so target-class tests are independent of coast geography.
                float range=(C.S((Kind)a).Range+C.S((Kind)a).Minimum)/2;
                w.S.E[b].P=p+Vector2.right*range;w.S.Relink(b);w.Fog.Observe(atk,w.S.E[atk]);
                bool fired=w.Guns.Fire(atk,b);allowed&=fired==((masks[a]&(int)C.S(target).Domain)!=0);
                w.Kill(atk,false);w.Kill(b,false);w.Guns.ShotCount=0;
            }
            check(allowed,"W-20 live fire for 13 weapons × 3 target domains");
            bool order=C.S(Kind.Scout).Cost<C.S(Kind.Infantry).Cost&&C.S(Kind.Infantry).Cost<C.S(Kind.APC).Cost&&C.S(Kind.APC).Cost<C.S(Kind.Tank).Cost&&
                C.S(Kind.Tank).Cost<C.S(Kind.Battleship).Cost&&C.S(Kind.Destroyer).Cost<C.S(Kind.Battleship).Cost&&C.S(Kind.Recon).Cost<C.S(Kind.Fighter).Cost&&
                C.S(Kind.Artillery).HP<C.S(Kind.Tank).HP&&C.S(Kind.Artillery).Range>=2*C.S(Kind.Tank).Range&&C.S(Kind.Scout).Vision>=2*C.S(Kind.Tank).Vision&&C.S(Kind.Recon).Vision>=1.5f*C.S(Kind.Scout).Vision;
            for(int k=0;k<C.FirstBuilding;k++){ref readonly Spec t=ref C.S((Kind)k);if(k!=(int)Kind.Recon)order&=t.Speed<C.S(Kind.Recon).Speed;
                if(t.Domain==Domain.Ground&&k!=(int)Kind.Scout)order&=t.Speed<C.S(Kind.Scout).Speed&&t.Vision<C.S(Kind.Scout).Vision;
                if(t.Domain==Domain.Ground&&k!=(int)Kind.Artillery)order&=t.Range<C.S(Kind.Artillery).Range;
                if(t.Domain==Domain.Naval&&k!=(int)Kind.Battleship)order&=t.Speed>C.S(Kind.Battleship).Speed&&t.HP<C.S(Kind.Battleship).HP&&t.Damage<C.S(Kind.Battleship).Damage&&t.Cost<C.S(Kind.Battleship).Cost;}
            check(order,"W-18/22/34 roster cost, HP, range, vision and speed ordering");
            int ally=w.S.Add(Kind.Tank,0,p+Vector2.right*5),foe=w.S.Add(Kind.Tank,1,p),far=w.S.Add(Kind.Tank,1,p+Vector2.right*25);
            w.Guns.Impact(new Shot{Kind=Kind.Tank,Team=0,B=p});
            check(w.S.E[foe].HP<w.S.E[ally].HP&&w.S.E[ally].HP<C.S(Kind.Tank).HP&&w.S.E[far].HP==C.S(Kind.Tank).HP,"W-23 enemy hit, friendly falloff and outside radius");
            w.Clear();int aa=w.S.Add(Kind.AA,0,p);int recon=w.S.Add(Kind.Recon,1,p+Vector2.up*20);int bomber=w.S.Add(Kind.Bomber,1,p+Vector2.up*75);
            w.Fog.Observe(aa,w.S.E[aa]);check(w.Guns.Acquire(aa)==bomber,"W-29 AA prefers threatening bomber to nearby recon");
            w.Clear();int art=w.S.Add(Kind.Artillery,0,p);w.S.Add(Kind.Tank,1,p+Vector2.right*61);int cluster=w.S.Add(Kind.Tank,1,p+Vector2.right*140);
            w.S.Add(Kind.Tank,1,p+Vector2.right*145);w.S.Add(Kind.Tank,1,p+Vector2.right*150);w.Fog.Observe(art,w.S.E[art]);
            int pick=w.Guns.Acquire(art);check(pick>=0&&(w.S.E[pick].P-w.S.E[cluster].P).magnitude<20,"W-29 artillery cluster preference");
            w.Clear();int attacker=w.S.Add(Kind.Tank,0,p);int harmless=w.S.Add(Kind.Storage,1,p+Vector2.up*22);
            int heavy=w.S.Add(Kind.Tank,1,p+Vector2.up*36),counter=w.S.Add(Kind.APC,1,p+Vector2.up*50);
            w.Fog.Observe(attacker,w.S.E[attacker]);bool priorities=w.Guns.Acquire(attacker)==counter;w.Kill(counter,false);
            priorities&=w.Guns.Acquire(attacker)==heavy;int equal=w.S.Add(Kind.Tank,1,w.S.E[heavy].P);w.S.E[equal].HP-=10;
            priorities&=w.Guns.Acquire(attacker)==equal;w.S.E[heavy].P=p+Vector2.up*24;w.S.Relink(heavy);priorities&=w.Guns.Acquire(attacker)==heavy;
            w.Fog.Forget(attacker,w.S.E[attacker]);priorities&=w.Guns.Acquire(attacker)<0&&!w.Guns.Fire(attacker,harmless);
            check(priorities,"W-29 threat, damage bonus, nearest, lower HP and loss of vision");
            w.Clear();var econ=new Economy(w);var ai=new Opponent(w,econ);int h=w.S.Add(Kind.Bomber,0,map.Starts[0]);int r=w.S.Add(Kind.Scout,1,map.Starts[1]);w.Fog.Update(w.S,true);
            w.Fog.Reveal=true;ai.Intel.Sense();bool hidden=!ai.Intel.Known(h);w.S.E[r].P=map.Starts[0];w.S.Relink(r);w.Fog.Observe(r,w.S.E[r]);ai.Intel.Sense();
            check(hidden&&ai.Intel.Known(h),"W-65/78 display reveal preserves AI fog boundary");
        }
        static void Duels(BattleMap map,Action<bool,string> check){
            Kind[] left={Kind.Tank,Kind.APC,Kind.Infantry,Kind.Fighter},right={Kind.APC,Kind.Infantry,Kind.Tank,Kind.Bomber};
            var world=new World(map,false);world.Judge=false;
            for(int pair=0;pair<4;pair++){int wins=0;float worst=1;int money=pair==3?720:800;
                for(int run=0;run<10;run++){world.Clear();var rng=new System.Random(421+run);int initial=money/C.S(left[pair]).Cost*C.S(left[pair]).HP;
                    for(int team=0;team<2;team++){Kind k=team==0?left[pair]:right[pair];int count=money/C.S(k).Cost;
                        for(int i=0;i<count;i++){Vector2 p=map.Starts[0]+new Vector2((team==0?-1:1)*(32+i/7*3),(i%7-3)*6+(float)rng.NextDouble()*3);
                            int id=world.S.Add(k,team,p);world.S.Give(id,new Instruction(Order.Hold,p));world.S.E[id].Cooldown=(float)rng.NextDouble()*.3f;}}
                    world.Fog.Update(world.S,true);
                    for(int i=0;i<1500&&world.S.Units[0]>0&&world.S.Units[1]>0;i++)world.Step();
                    float hp=0;for(int i=0;i<world.S.Alive;i++){ref Entity e=ref world.S.E[world.S.Live[i]];if(e.Team==0)hp+=e.HP;}
                    float fraction=hp/initial;worst=Mathf.Min(worst,fraction);if(world.S.Units[1]==0&&fraction>=.25f)wins++;}
                check(wins>=9,$"W-21 {C.S(left[pair]).Name} > {C.S(right[pair]).Name}: {wins}/10, minimum surviving HP {100*worst:F1}%");}
        }
        static void OrdersAndCap(BattleMap map,Action<bool,string> check){
            var w=new World(map);int commander=w.S.Commanders[1];w.Damage(commander,999999);check(w.Winner==0,"W-15 enemy commander destruction produces victory");
            w=new World(map);w.Kill(w.S.Commanders[0]);check(w.Winner==1,"W-15 player commander destruction produces defeat");
            var last=new World(map,false);last.Spawn(Kind.APC,0,map.Starts[0]);int lastRed=last.Spawn(Kind.Tank,1,map.Starts[1]);last.Kill(lastRed);
            check(last.Winner==0,"W-15 eliminating the final hostile entity ends the match");
            w.Clear();for(int t=0;t<2;t++){for(int i=0;i<C.UnitCap;i++)w.Spawn(Kind.Recon,t,map.Starts[t]);}
            check(w.Spawn(Kind.Recon,0,map.Starts[0])<0&&w.Spawn(Kind.Recon,1,map.Starts[1])<0&&w.S.Alive==2*C.UnitCap&&w.Message.Contains("cap"),"W-35 exact 25,000 per team / 50,000 total");
        }
        static void MapChecks(BattleMap map,Action<bool,string> check){
            DetailChecks.Geography(map,check);
            int wet=0;for(int i=0;i<map.Surface.Length;i++)if(map.Surface[i]==2)wet++;
            float water=(float)wet/map.Surface.Length;int shores=0;for(int j=0;j<map.Fields.Length;j++){var f=map.Fields[j];int near=map.Nearest(f.P,Domain.Naval);if((map.Center(near)-f.P).magnitude<=150)shores++;}
            float separation=Vector2.Distance(map.Starts[0],map.Starts[1])/(map.Size*Mathf.Sqrt(2));int region=map.Component[0][map.Cell(map.Starts[0])];
            check(water>=.20f&&water<=.35f&&shores>=6&&separation>=.70f,$"W-02/05/06 {map.Size/1000}km water {100*water:F1}%, coastal fields {shores}, base separation {100*separation:F1}%");
            var w=new World(map,false);w.Judge=false;int id=w.Spawn(Kind.Tank,0,map.Starts[0]);w.S.Give(id,new Instruction(Order.Move,map.Starts[1]));
            bool valid=true;int steps=0;for(;steps<14000&&(w.S.E[id].P-map.Starts[1]).magnitude>8;steps++){
                w.Nav.Work();w.Step();valid&=map.Pass(map.Cell(w.S.E[id].P),Domain.Ground);}
            check(valid&&(w.S.E[id].P-map.Starts[1]).magnitude<8,$"W-54 {map.Size/1000}km actual cross-map journey in {steps*C.Tick:F1}s, remaining {Vector2.Distance(w.S.E[id].P,map.Starts[1]):F1}m");
            Vector2 land=map.Starts[0];int waterCell=map.Nearest(land,Domain.Naval);Vector2 sea=map.Center(waterCell);
            Vector2 launch=map.Center(map.Nearest(land+Vector2.up*225,Domain.Naval,map.Component[1][waterCell]));
            int ship=w.Spawn(Kind.Destroyer,0,launch);w.S.Give(ship,new Instruction(Order.Move,land));bool waterRoute=true;
            for(int i=0;i<480;i++){w.Nav.Work();w.Step();waterRoute&=map.Pass(map.Cell(w.S.E[ship].P),Domain.Naval);}
            check(waterRoute&&w.S.E[ship].Job.Mode==Order.Idle&&Vector2.Distance(w.S.E[ship].P,sea)<C.NavCell,$"W-51/52 {map.Size/1000}km unreachable land order travels {Vector2.Distance(launch,w.S.E[ship].P):F0}m to connected coastline");
        }
    }
}
