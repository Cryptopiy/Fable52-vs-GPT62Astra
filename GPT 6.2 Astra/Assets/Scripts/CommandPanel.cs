using UnityEngine;
using static WarStrategy.InterfaceInk;

namespace WarStrategy
{
    public sealed partial class CommandUI
    {
        Vector2 scroll,lastPointer;string batch="1";bool typing;float refresh,hoverAt;int hoverKey=-1;string debugText="",aiText="";
        public float PanelScrollY=>scroll.y;
        bool TestPanel(){
            float x=width-354,y=57,h=height-211;ink.Box(R(x,y,346,h),Panel);ink.Text(R(x+13,y+6,240,28),"Test panel",19,Paper,FontStyle.Bold);
            if(ink.Button(R(x+296,y+7,39,25),"×","F2 · Close test panel"))g.Function(2);
            Rect clip=R(x+6,y+40,334,h-47);float full=g.ShowAI?1300:732;
            scroll=GUI.BeginScrollView(clip,scroll,R(0,0,312,full));float w=307;
            if(ink.Button(R(2,2,150,29),"Enemy AI  "+(g.AI.Enabled?"ON":"OFF"),"F3 · Toggle enemy decisions",g.AI.Enabled))g.Function(3);
            if(ink.Button(R(157,2,150,29),"Enemy units passive","Suppress enemy weapons",g.W.EnemyPassive)){g.W.EnemyPassive=!g.W.EnemyPassive;g.Log("Enemy units passive "+g.W.EnemyPassive);}
            ink.Text(R(3,42,w,22),"DEPLOY",11,Accent,FontStyle.Bold);
            for(int i=1;i<C.Types;i++){Kind k=(Kind)i;int j=i-1;
                if(ink.Button(R(2+(j%3)*103,69+j/3*32,100,28),Short(k),Tooltip(k),g.Select.Spawn==i,false,i)){
                    g.Select.Cancel();g.Select.Spawn=i;g.Log("Spawn type "+C.S(k).Name);}}
            if(ink.Button(R(2,270,151,27),"Player  /  blue","Deploy for the player",g.Select.SpawnTeam==0)){g.Select.SpawnTeam=0;g.Log("Spawn faction player");}
            if(ink.Button(R(157,270,150,27),"Enemy  /  red","Deploy for the enemy",g.Select.SpawnTeam==1)){g.Select.SpawnTeam=1;g.Log("Spawn faction enemy");}
            ink.Text(R(4,307,46,26),"Count",12,Dim);GUI.SetNextControlName("batch-count");
            string edited=GUI.TextField(R(53,309,95,25),batch,5);if(edited!=batch){
                string digits="";foreach(char c in edited)if(c>='0'&&c<='9')digits+=c;batch=digits;if(int.TryParse(batch,out int v))SetBatch(v);}
            typing=GUI.GetNameOfFocusedControl()=="batch-count";
            if(ink.Button(R(153,309,39,25),"−","Decrease batch size"))SetBatch(g.Select.SpawnCount-1);
            if(ink.Button(R(197,309,39,25),"+","Increase batch size"))SetBatch(g.Select.SpawnCount+1);
            if(ink.Button(R(2,343,98,27),"×10","Set batch size to ten"))SetBatch(10);
            if(ink.Button(R(105,343,98,27),"×100","Set batch size to one hundred"))SetBatch(100);
            if(ink.Button(R(208,343,98,27),"×1000","Set batch size to one thousand"))SetBatch(1000);
            ink.Text(R(3,376,w,24),g.Select.Spawn<0?"Choose a type, then click the map.":"Click to deploy   ·   Esc or RMB cancels",12,Dim);
            ink.Text(R(3,411,w,22),"SIMULATION",11,Accent,FontStyle.Bold);
            if(ink.Button(R(2,440,150,28),"Reveal map","Toggle player display fog",g.W.Fog.Reveal)){g.W.Fog.Reveal=!g.W.Fog.Reveal;g.Log("Reveal map "+g.W.Fog.Reveal);}
            if(ink.Button(R(157,440,150,28),"Free camera","Unlock view centre at high zoom",g.Rig.Free)){g.Rig.Free=!g.Rig.Free;g.Log("Free camera "+g.Rig.Free);}
            if(ink.Button(R(2,475,150,28),"+10,000 player","Add 10,000 to the player bank, up to capacity"))Grant(0);
            if(ink.Button(R(157,475,150,28),"+10,000 enemy","Add 10,000 to the enemy bank, up to capacity"))Grant(1);
            if(ink.Button(R(2,510,98,28),"Kill player","Destroy all player units"))Kill(0);
            if(ink.Button(R(105,510,98,28),"Kill enemy","Destroy all enemy units"))Kill(1);
            if(ink.Button(R(208,510,98,28),"Kill both","Destroy both factions' units"))Kill(-1);
            if(ink.Button(R(2,545,150,28),"Pause simulation","Freeze simulation time",g.SimPaused)){g.SimPaused=!g.SimPaused;g.Log("Simulation paused "+g.SimPaused);}
            if(ink.Button(R(157,545,150,28),"Show AI debug","Show the opponent's knowledge and plans",g.ShowAI)){g.ShowAI=!g.ShowAI;g.Log("AI debug "+g.ShowAI);}
            for(int i=0;i<C.Speeds.Length;i++)if(ink.Button(R(2+i*62,582,58,28),C.Speeds[i]+"×","Set game speed",g.SpeedIndex==i))g.SetSpeed(i);
            bool benchmark=ink.Button(R(2,629,305,39),"Run benchmark","Start the unattended stress benchmark");
            if(g.ShowAI){ink.Text(R(3,690,w,28),"OPPONENT INTELLIGENCE",12,Accent,FontStyle.Bold);RefreshDebug();
                ink.Text(R(4,722,w,566),aiText,12,Paper,FontStyle.Normal,TextAnchor.UpperLeft);}
            GUI.EndScrollView();return benchmark;
        }
        void Grant(int t){g.Econ.Credit(t,C.Grant);g.Log("Add resources "+Game.Team(t)+" +"+C.Grant);}
        void Kill(int t){g.Log("Kill units "+(t<0?"both":Game.Team(t)));g.W.Clear(t,false);}
        void SetBatch(int n){g.Select.SpawnCount=Mathf.Clamp(n,1,C.PanelMax);batch=g.Select.SpawnCount.ToString();g.Log("Spawn count "+batch);}
        void RefreshDebug(){
            if(Time.unscaledTime<refresh)return;refresh=Time.unscaledTime+.3f;
            var s=g.W.S;var p=g.Perf;var f=p.Last;var ms=p.Cpu;
            var b=new System.Text.StringBuilder();b.AppendLine($"FPS  {1000/Mathf.Max(.01f,p.CurrentMs):F0}     5s AVG  {f.Average:F0}     1% LOW  {f.Low:F0}");
            b.AppendLine($"Frame  {p.CurrentMs:F2} ms      Draws  {p.DrawCalls}");b.AppendLine($"Sim  {ms.Sim:F2}     Path  {ms.Path:F2}     Fog  {ms.Fog:F2} ms");
            b.AppendLine($"AI  {ms.AI:F2}     Render prep  {ms.Render:F2} ms");b.AppendLine($"Map  {g.W.Map.Size/1000} km      Moving / idle  {g.W.Moving} / {s.Units[0]+s.Units[1]-g.W.Moving}");
            b.AppendLine($"Units  {s.Units[0]} blue / {s.Units[1]} red     Buildings  {s.Structures[0]+s.Structures[1]}");
            b.AppendLine($"Projectiles  {g.W.Guns.ShotCount}      Effects  {g.W.Guns.BurstCount}");
            for(int i=0;i<C.FirstBuilding;i+=2){b.Append(Short((Kind)i)+"  "+s.Count[0,i]+"/"+s.Count[1,i]);if(i+1<C.FirstBuilding)b.Append("       "+Short((Kind)(i+1))+"  "+s.Count[0,i+1]+"/"+s.Count[1,i+1]);b.AppendLine();}
            debugText=b.ToString();var ai=g.AI;b.Clear();b.AppendLine(ai.EconomyPlan);b.AppendLine(ai.ArmyPlan);b.AppendLine(ai.ScoutPlan);b.AppendLine(ai.Reason);
            b.AppendLine("Production   "+Short(ai.Production));b.AppendLine($"Threat   Ground {ai.Intel.Ground}   Air {ai.Intel.Air}   Sea {ai.Intel.Sea}");
            b.AppendLine($"Economy   {g.Econ.Bank[1]:N0}  /  +{g.Econ.Income[1]:0} per second");b.AppendLine("Last seen composition");
            for(int k=0;k<C.Types;k++)if(ai.Intel.Counts[k]>0)b.AppendLine("   "+C.S((Kind)k).Name+"   "+ai.Intel.Counts[k]);
            b.AppendLine("Role    /    groups    /    units");for(int k=0;k<6;k++)b.AppendLine("   "+Opponent.RoleNames[k]+"    "+ai.GroupCount[k]+"   /   "+ai.Groups[k]);aiText=b.ToString();
        }
        void Diagnostics(){RefreshDebug();ink.Box(R(12,58,324,291),Back);ink.Text(R(24,66,298,25),"F1   /   LIVE DIAGNOSTICS",12,Accent,FontStyle.Bold);
            ink.Text(R(24,100,299,248),debugText,12,Paper,FontStyle.Normal,TextAnchor.UpperLeft);}
        Vector2 ScreenPoint(Vector2 p,float altitude){Vector3 q=g.Rig.Cam.WorldToScreenPoint(new Vector3(p.x,altitude,p.y));return new Vector2(q.x/scale,height-q.y/scale);}
        void WorldAnnotations(){
            if(Event.current.type!=EventType.Repaint)return;
            if(g.Rig.Height<C.BarHeight){
                int inspected=g.Select.Inspected;
                float radius=g.Rig.Cam.orthographicSize*2.7f+60;int n=g.W.S.GridN;
                int lo=g.W.S.BucketAt(g.Rig.Focus-Vector2.one*radius),hi=g.W.S.BucketAt(g.Rig.Focus+Vector2.one*radius);
                for(int t=0;t<2;t++)for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)
                    for(int id=g.W.S.Head(z*n+x,t);id>=0;id=g.W.S.E[id].NextLink){ref Entity e=ref g.W.S.E[id];ref readonly Spec spec=ref C.S(e.Kind);
                        if((!g.Select.Chosen[id]&&id!=inspected&&e.HP>=spec.HP)||(t==1&&!g.W.Fog.Display(e.P)))continue;
                        Vector2 p=ScreenPoint(e.P,g.W.Altitude(e)+spec.Radius*1.55f);if(p.x<0||p.x>width||p.y<52||p.y>height-148)continue;
                        ink.Fill(R(p.x-19,p.y-3,38,6),Back);float hp=Mathf.Clamp01(e.HP/spec.HP);ink.Fill(R(p.x-18,p.y-2,36*hp,3),hp<.29f?Red:t==0?Blue:Red);for(int mark=1;mark<4;mark++)ink.Fill(R(p.x-18+mark*9,p.y-2,1,3),Back);}
            }
            if(g.Select.Dragging){Vector2 a=g.Select.Origin/scale,b=g.Select.Pointer/scale;a.y=height-a.y;b.y=height-b.y;
                var r=Rect.MinMaxRect(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
                ink.Fill(r,new Color(.65f,.92f,.60f,.13f));ink.Line(r.min,new Vector2(r.xMax,r.yMin),Accent);ink.Line(r.min,new Vector2(r.xMin,r.yMax),Accent);
                ink.Line(r.max,new Vector2(r.xMax,r.yMin),Accent);ink.Line(r.max,new Vector2(r.xMin,r.yMax),Accent);}
        }
        void CursorHint(){
            if(g.Select==null||OverMapUI())return;Vector2 p=Event.current.mousePosition;string msg=null;
            if(g.Select.Spawn>=0)msg="＋  "+Short((Kind)g.Select.Spawn)+" ×"+g.Select.SpawnCount;
            else if(g.Select.Build>=0)msg="Place  "+Short((Kind)g.Select.Build);
            else if(g.Select.HasOrder)msg=g.Select.Mode+"   ·   click destination";
            if(msg==null&&g.Bench==null){
                if((p-lastPointer).sqrMagnitude>9){lastPointer=p;hoverAt=Time.unscaledTime+.32f;hoverKey=-1;}
                if(Time.unscaledTime>=hoverAt){hoverKey=g.W.S.Key(g.Select.Pick(new Vector2(p.x*scale,Screen.height-p.y*scale)));hoverAt=Time.unscaledTime+.4f;}
                int id=g.W.S.Resolve(hoverKey);if(id>=0&&(g.W.S.E[id].Team==0||g.W.Fog.Display(g.W.S.E[id].P))){
                    ref Entity u=ref g.W.S.E[id];ref readonly Spec a=ref C.S(u.Kind);float bx=Mathf.Clamp(p.x+15,4,width-244),by=Mathf.Clamp(p.y+19,52,height-218);
                    ink.Box(R(bx,by,238,59),Back);ink.Text(R(bx+10,by+3,218,24),a.Name+"   ·   "+Mathf.CeilToInt(u.HP)+" HP",13,Paper,FontStyle.Bold);
                    ink.Text(R(bx+10,by+29,220,22),$"ATK {a.Damage}   RNG {a.Range}   SPD {a.Speed}   VIS {a.Vision}",11,Dim);}
            }
            if(msg==null)return;float ww=msg.Length*7+19;ink.Box(R(p.x+14,p.y+12,ww,26),Back);ink.Text(R(p.x+21,p.y+12,ww-8,26),msg,12,Accent);
        }
    }
}
