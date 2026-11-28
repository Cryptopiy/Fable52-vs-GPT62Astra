using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace WarStrategy
{
    // Golden views use fixed map positions, headings and simulation ticks. Both presets share the fixtures.
    public static class VisualGallery
    {
        static readonly string[] Names={"01-main-menu","02-command-base","03-ground-battle","04-air-intercept","05-coastal-fleet","06-forest-outcrop","07-tidal-shore","08-army","09-whole-theater","10-fog-frontier","11-factory-console"};
        static readonly Kind[] Land={Kind.Tank,Kind.APC,Kind.Infantry,Kind.Artillery,Kind.AA,Kind.Scout};
        static void Pose(Game g,Vector2 p,float height,float yaw){
            g.Rig.Focus=p;g.Rig.Height=g.Rig.TargetHeight=height;g.Rig.Yaw=yaw;g.Rig.Apply();
        }
        static int Place(Game g,Kind k,int team,Vector2 p,float yaw){
            int id=g.W.Spawn(k,team,p);if(id>=0){ref Entity u=ref g.W.S.E[id];u.Heading=yaw;g.W.Fog.Observe(id,u);}return id;
        }
        static IEnumerator Capture(Game g,string dir,int index){
            yield return null;yield return new WaitForEndOfFrame();
            Texture2D t=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(dir,Names[index]+".png"),t.EncodeToPNG());}
            finally{UnityEngine.Object.Destroy(t);}
            Debug.Log($"GALLERY {Names[index]} {Screen.width}x{Screen.height} seed {C.LargeSeed}");yield return null;
        }
        static Vector2 Grove(BattleMap m){
            Vector2 best=m.Props[0].P;float score=float.MinValue;
            for(int i=0;i<m.Props.Length;i+=3){Prop rock=m.Props[i];if(rock.Shape<2||m.Height(rock.P)<6)continue;
                int c=m.Cell(rock.P),trees=0,stones=0;for(int z=-2;z<=2;z++)for(int x=-2;x<=2;x++){
                    int j=c+z*m.N+x;if((uint)j>=m.Woods.Length)continue;if(m.Woods[j]==1)trees++;if(m.Woods[j]==2)stones++;}
                float value=Math.Min(trees,9)*3+Math.Min(stones,5)-Math.Abs(m.SlopeAt(rock.P)-12)*.15f;
                if(value>score){score=value;best=rock.P;}}
            return best;
        }
        static void Fight(Game g,int scene,Vector2 centre){
            var w=g.W;Domain d=scene==3?Domain.Air:scene==4?Domain.Naval:Domain.Ground;
            Kind[] kinds=d==Domain.Air?new[]{Kind.Fighter,Kind.Bomber,Kind.Fighter,Kind.Recon}:d==Domain.Naval?new[]{Kind.Battleship,Kind.Cruiser,Kind.Destroyer}:Land;
            int number=d==Domain.Ground?14:d==Domain.Air?6:4;
            for(int t=0;t<2;t++)for(int j=0;j<number;j++){float sign=t==0?-1:1;
                Vector2 p=centre+new Vector2((j%3-1)*(d==Domain.Naval?23:11)+sign*8,sign*(d==Domain.Naval?28:19)+sign*(j/3)*9);
                int id=Place(g,kinds[j%kinds.Length],t,p,t==0?10:190);if(id>=0)w.S.Give(id,new Instruction(Order.AttackMove,centre+Vector2.up*(-sign)*30));}
            for(int tick=0;tick<11;tick++){w.Nav.Work();w.Step();w.Fog.Update(w.S,true);}
            Pose(g,centre,d==Domain.Air?95:d==Domain.Naval?86:65,d==Domain.Naval?-46:d==Domain.Air?-24:31);
        }
        static void Base(Game g,Vector2 p,bool console){
            int fac=g.Econ.DebugBuilding(Kind.GroundFactory,0,p+new Vector2(-24,21));
            g.Econ.DebugBuilding(Kind.Storage,0,p+new Vector2(31,29));
            g.Econ.DebugBuilding(Kind.AirFactory,0,p+new Vector2(-53,45));
            for(int j=0;j<8;j++)Place(g,Land[j%Land.Length],0,p+new Vector2(9+(j%4)*8,-9-(j/4)*12),-32);
            if(fac>=0){g.Econ.Enqueue(fac,Kind.Tank);g.Econ.Enqueue(fac,Kind.APC);g.Econ.Step(false);}
            if(console&&fac>=0){g.Select.Add(fac);g.Panel=true;g.Clean=false;}
            Pose(g,p+(console?new Vector2(-10,15):new Vector2(1,8)),console?108:39,-29);
        }
        static IEnumerator Army(Game g,Vector2 p,string dir){
            var w=g.W;for(int j=0;j<1000;j++)Place(g,Land[j%Land.Length],0,p+new Vector2((j%40-19.5f)*10,(j/40-12)*10),24);
            Pose(g,p,370,12);yield return Capture(g,dir,7);g.Select.AllCombat();g.Select.Issue(Order.Move,p+Vector2.up*270);g.Select.Clear();
            g.AI.Toggle(true);g.SimPaused=false;yield return new WaitForSecondsRealtime(2);
            double begin=Time.realtimeSinceStartupAsDouble,t=begin;int frames=0,seen=0,minSeen=int.MaxValue;long shots=w.Guns.Fired;
            do{yield return null;t=Time.realtimeSinceStartupAsDouble;frames++;if(frames%24==1){seen=0;for(int i=0;i<w.S.Alive;i++){
                Entity u=w.S.E[w.S.Live[i]];
                Vector3 q=g.Rig.Cam.WorldToViewportPoint(new Vector3(u.P.x,w.Altitude(u),u.P.y));if(q.z>0&&q.x>=0&&q.x<=1&&q.y>=0&&q.y<=1&&!C.Building(u.Kind))seen++;}
                minSeen=Math.Min(minSeen,seen);}}while(t-begin<5);
            Debug.Log($"GALLERY LOAD frames {frames} wall {t-begin:F2} average {frames/(t-begin):F2} low {g.Perf.Last.Low:F2} min visible {minSeen} shots {w.Guns.Fired-shots}");
            if(minSeen<1000||Screen.width==1920&&ExpeditionLook.High&&frames/(t-begin)<60){Debug.Log("GALLERY FAIL visible-army performance or count");g.Exit(1);}
            g.SimPaused=true;g.AI.Toggle(false);
        }
        static IEnumerator HudProof(Game g){
            if(Screen.width!=1280||Screen.height!=720){g.Exit(1);yield break;}
            g.MapChoice=C.Large;g.StartMatch(C.Large,false);while(g.Page!=Page.Battle)yield return null;
            g.SimPaused=true;g.W.Fog.Reveal=true;Base(g,g.W.Map.Starts[0],true);
            yield return new WaitForSecondsRealtime(.5f);yield return new WaitForEndOfFrame();
            var frame=ScreenCapture.CaptureScreenshotAsTexture(2);bool valid=frame&&frame.width==2560&&frame.height==1440;
            if(valid){File.WriteAllBytes(Path.Combine(Game.Root,"Verification","visual-hud-1440.png"),frame.EncodeToPNG());Debug.Log("GALLERY HUD proof 2560x1440 from 1280x720 window");}
            if(frame)UnityEngine.Object.Destroy(frame);g.Exit(valid?0:1);
        }
        public static IEnumerator Run(Game g,string stage){
            if(stage=="hudproof"&&!g.Headless){yield return HudProof(g);yield break;}
            if(g.Headless||!(stage=="before"||stage=="after"||stage=="after_performance"||stage=="review")){g.Exit(1);yield break;}
            string dir=Path.Combine(Game.Root,"Screenshots",stage);Directory.CreateDirectory(dir);
            g.MapChoice=C.Large;yield return new WaitForSecondsRealtime(1.2f);yield return Capture(g,dir,0);
            for(int scene=1;scene<Names.Length;scene++){
                if(scene==1||scene==9){g.StartMatch(C.Large,false);while(g.Page!=Page.Battle)yield return null;}
                var w=g.W;var m=w.Map;w.Judge=false;g.SimPaused=true;g.Select.Clear();g.Panel=g.DebugView=false;g.Clean=true;
                w.Clear();var p=m.Starts[0];Place(g,Kind.Commander,0,p,-26);Place(g,Kind.Commander,1,m.Starts[1],155);
                float z=m.Size*.41f;Vector2 shore=new Vector2(m.Bank(0,z),z);
                w.Fog.Reveal=scene!=9;
                switch(scene){
                    case 1:case 10:Base(g,p,scene==10);break;
                    case 2:Fight(g,scene,p+new Vector2(75,68));break;
                    case 3:Fight(g,scene,shore+new Vector2(29,19));break;
                    case 4:Fight(g,scene,shore-Vector2.right*47);break;
                    case 5:Pose(g,Grove(m),37,-39);break;
                    case 6:Pose(g,shore,57,-34);break;
                    case 7:yield return Army(g,p+new Vector2(45,56),dir);continue;
                    case 8:Pose(g,Vector2.one*m.Size*.5f,g.Rig.Maximum,0);break;
                    case 9:Place(g,Kind.Scout,0,p+Vector2.up*220,10);w.Fog.Update(w.S,true);Pose(g,p+new Vector2(150,343),420,-19);break;
                }
                yield return new WaitForSecondsRealtime(.24f);yield return Capture(g,dir,scene);
            }
            g.Exit(0);
        }
    }
}
