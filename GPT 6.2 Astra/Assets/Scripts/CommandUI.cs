using System;
using UnityEngine;
using UnityEngine.InputSystem;
using static WarStrategy.InterfaceInk;

namespace WarStrategy
{
    public sealed partial class CommandUI:IDisposable
    {
        readonly Game g;readonly InterfaceInk ink=new InterfaceInk();MapChart mini;bool showRoster;
        float scale,width,height;string selectionText="",statsText="";float nextStats;int previousCount=-1;
        int shownBank=-1,shownCapacity=-1,shownRefund=-1,shownRate=-1,shownSecond=-1,shownSpeed=-1,shownMap=-1;bool shownFull;
        string bankText="",refundText="",rateText="",clockText="",mapText="";
        static readonly string[] tooltips=new string[C.Types],productionLabels=new string[C.Types];
        public bool Typing=>g.Panel&&typing;
        public CommandUI(Game game){g=game;}
        public void NewBattle(){mini?.Dispose();mini=g.Headless?null:new MapChart(g.W.Map,112);previousCount=-1;nextStats=0;showRoster=false;}
        public void Dispose(){mini?.Dispose();ink.Dispose();}
        internal static float ScaleFor(int w,int h)=>Mathf.Max(.35f,Mathf.Min(w/1280f,h/720f));
        void Measure(){scale=ScaleFor(Screen.width,Screen.height);width=Screen.width/scale;height=Screen.height/scale;}
        Rect R(float x,float y,float w,float h)=>new Rect(x,y,w,h);
        public bool OverMapUI(){if(g.Clean)return false;Measure();var m=Mouse.current;if(m==null)return false;Vector2 p=m.position.ReadValue()/scale;p.y=height-p.y;
            return p.y<52||p.y>height-147||(g.Panel&&p.x>width-357&&p.y<height-148)||(g.DebugView&&p.x<338&&p.y<365&&p.y>55);}
        public void Draw(){
            Measure();GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));GUI.depth=0;
            if(g.Page==Page.Menu){Menu();Tip();return;}
            if(g.Page==Page.Loading){ink.Fill(R(0,0,width,height),Back);ink.Emblem(width*.5f-16,height*.5f-82,32);
                ink.Text(R(0,height*.5f-33,width,36),g.LoadText,23,Paper,FontStyle.Bold,TextAnchor.MiddleCenter);
                ink.Fill(R(width*.5f-175,height*.5f+25,350,4),Edge);ink.Fill(R(width*.5f-175,height*.5f+25,350*g.LoadProgress,4),Accent);return;}
            if(g.W==null)return;
            bool modal=g.Page==Page.Pause||g.Page==Page.Result;
            GUI.enabled=!modal;
            if(!g.Clean){WorldAnnotations();Header();Hud();
                // Loading disposes the current world synchronously. Finish the panel before switching and return from this GUI pass.
                if(g.Panel&&TestPanel()){g.StartBenchmark();return;}if(g.DebugView)Diagnostics();
                if(g.W.Message!=null&&Time.realtimeSinceStartup<g.W.MessageUntil)Notice(g.W.Message);
                if(g.Bench!=null&&!g.Bench.Done)Notice(g.Bench.Status);CursorHint();}
            GUI.enabled=true;if(modal)Modal();
            Tip();
        }
        void Tip(){string tip=GUI.tooltip;if(!g.Clean&&!string.IsNullOrEmpty(tip)){
                Vector2 p=Event.current.mousePosition;float tw=Mathf.Clamp(tip.Length*6.5f+22,115,610);
                Rect r=R(Mathf.Clamp(p.x+10,5,width-tw-5),Mathf.Clamp(p.y+19,4,height-32),tw,27);ink.Box(r,Back);ink.Text(R(r.x+9,r.y,tw-16,27),tip,12,Paper);}
        }
        void Menu(){
            float x=(width-1180)*.5f,y=(height-670)*.5f,px=x+752;
            // The left plate is open to the live camera; the controls keep the same hit positions as the operation HUD.
            ink.Fill(R(0,0,width,49),new Color(.041f,.072f,.085f,.90f));ink.Fill(R(0,48,width,1),Edge);
            ink.Emblem(x,y-12,21);ink.Text(R(x+34,y-18,390,35),"WAR STRATEGY   /   THEATER COMMAND",12,Paper,FontStyle.Bold);
            ink.Text(R(width-245,6,201,37),"SINGLE PLAYER",11,Dim,FontStyle.Bold,TextAnchor.MiddleRight);
            ink.MenuShade(R(0,height*.39f,width,height*.61f));
            ink.Fill(R(x+727,y+61,456,548),new Color(.049f,.087f,.106f,.95f));ink.Fill(R(x+727,y+61,456,2),Edge);ink.Fill(R(x+727,y+61,73,3),Accent);
            ink.Text(R(px,y+79,412,21),"MISSION CONTROL",11,Accent,FontStyle.Bold);ink.Text(R(px,y+104,414,44),"Operation setup",31,Paper,FontStyle.Bold);
            ink.Text(R(px,y+157,390,22),"GRAPHICS",11,Dim,FontStyle.Bold);
            if(ink.Button(R(px,y+184,201,35),"High","Full lighting, bloom, detail and SMAA",ExpeditionLook.High))g.Look.Configure(true);
            if(ink.Button(R(px+214,y+184,210,35),"Performance","Reduced shadow, particle and scatter budgets",!ExpeditionLook.High))g.Look.Configure(false);
            ink.Line(new Vector2(px,y+239),new Vector2(px+424,y+239),Edge);
            ink.Text(R(px,y+251,410,28),"BATTLEFIELD",12,Accent,FontStyle.Bold);
            if(ink.Button(R(px,y+287,201,45),"5 × 5 km","Select the 5,000 metre battlefield",g.MapChoice==C.Small))g.MapChoice=C.Small;
            if(ink.Button(R(px+214,y+287,210,45),"10 × 10 km","Select the 10,000 metre battlefield",g.MapChoice==C.Large))g.MapChoice=C.Large;
            ink.Text(R(px,y+353,410,28),"OPPONENT",12,Accent,FontStyle.Bold);
            if(ink.Button(R(px,y+389,201,45),"Normal AI","Enable the adaptive opponent",g.StartAI))g.StartAI=true;
            if(ink.Button(R(px+214,y+389,210,45),"AI off","Start with enemy decisions paused",!g.StartAI))g.StartAI=false;
            if(ink.Button(R(px,y+478,424,58),"Start operation    ›","Start the selected map",false,true))g.StartMatch(g.MapChoice,g.StartAI);
            if(ink.Button(R(px,y+549,160,40),"Quit","Exit War Strategy"))g.Exit(0);
            float titleX=x+7,titleY=y+366;ink.Fill(R(titleX,titleY,37,3),Accent);
            ink.Text(R(titleX,titleY+13,595,32),g.MapChoice==C.Small?"WESTERN REACH   /   25 km²":"NORTHERN EXPANSE   /   100 km²",15,Accent,FontStyle.Bold);
            ink.Text(R(titleX-3,titleY+51,665,81),"War Strategy",64,Paper,FontStyle.Bold);
            ink.Text(R(titleX,titleY+140,640,32),"Command ground, air and naval forces.",22,Paper);
            ink.Text(R(titleX,titleY+180,655,28),"Destroy the enemy Main Robot to win.",15,Dim);
            ink.Fill(R(0,height-43,width,43),Back);ink.Text(R(x+6,height-41,900,38),"WASD   Pan       Wheel   Zoom       LMB   Select       RMB   Order       F2   Test panel       Esc   Pause",12,Dim);
        }
        void Header(){
            ink.Fill(R(0,0,width,50),Back);ink.Fill(R(0,49,width,1),Edge);ink.Emblem(17,12,20);
            ink.Text(R(48,5,134,39),"WAR STRATEGY",14,Paper,FontStyle.Bold);
            if(shownMap!=g.W.Map.Size){shownMap=g.W.Map.Size;mapText=(shownMap/1000)+" × "+(shownMap/1000)+" km";}
            ink.Text(R(191,4,105,40),mapText,13,Dim);
            bool due=g.Econ.RefundDue[0]>.01f;
            int bank=Mathf.RoundToInt(g.Econ.Bank[0]),cap=g.Econ.Capacity[0],refund=Mathf.RoundToInt(g.Econ.RefundDue[0]),rate=Mathf.RoundToInt(g.Econ.Income[0]);bool full=g.Econ.Bank[0]>=cap;
            if(bank!=shownBank||cap!=shownCapacity||full!=shownFull){shownBank=bank;shownCapacity=cap;shownFull=full;bankText=$"{bank:N0} / {cap:N0}"+(full?"   FULL":"");}
            if(refund!=shownRefund){shownRefund=refund;refundText="Refund due  +"+refund.ToString("N0");}
            if(rate!=shownRate){shownRate=rate;rateText=$"+{rate} / s";}
            if((int)g.W.Time!=shownSecond||g.SpeedIndex!=shownSpeed){shownSecond=(int)g.W.Time;shownSpeed=g.SpeedIndex;clockText=Clock(shownSecond)+"   ·   "+C.Speeds[shownSpeed]+"×";}
            ink.Text(R(305,4,214,due?23:40),bankText,16,Paper,FontStyle.Bold);
            if(due)ink.Text(R(305,27,210,16),refundText,10,Accent);
            ink.Text(R(522,4,110,40),rateText,14,Accent,FontStyle.Bold);
            ink.Text(R(645,4,182,40),g.AI.Enabled?"ENEMY AI   ON":"ENEMY AI   OFF",12,g.AI.Enabled?Red:Dim,FontStyle.Bold);
            ink.Text(R(width-414,4,155,40),clockText,15,Paper,FontStyle.Bold);
            ink.Key(R(width-242,9,35,31),"F2");ink.Text(R(width-198,9,105,31),"Test panel",13,g.Panel?Accent:Dim);
            if(ink.Button(R(width-86,9,72,31),"Pause","Esc · Pause the match"))g.TogglePause();
        }
        public static string Clock(float seconds)=>((int)seconds/60).ToString("00")+":"+((int)seconds%60).ToString("00");
        void Hud(){
            float y=height-145;ink.Fill(R(0,y,width,145),Back);ink.Fill(R(0,y,width,1),Edge);
            Rect map=R(13,y+11,123,123);if(mini!=null){mini.Refresh(g.W);GUI.DrawTexture(map,mini.Texture);
                Vector2 f=g.Rig.Focus/g.W.Map.Size;float d=Mathf.Clamp(g.Rig.Height/g.W.Map.Size*110,3,56);
                Vector2 p=new Vector2(map.x+f.x*map.width,map.yMax-f.y*map.height);ink.Line(new Vector2(p.x-d,p.y),new Vector2(p.x+d,p.y),Accent);ink.Line(new Vector2(p.x,p.y-d),new Vector2(p.x,p.y+d),Accent);
                if(Event.current.type==EventType.MouseDown&&Event.current.button==0&&map.Contains(Event.current.mousePosition)){Vector2 mp=Event.current.mousePosition;
                    g.Rig.Focus=new Vector2((mp.x-map.x)/map.width,(map.yMax-mp.y)/map.height)*g.W.Map.Size;Event.current.Use();}}
            float x=153;ink.Text(R(x,y+10,320,20),"SELECTION",11,Accent,FontStyle.Bold);
            if(g.Select.Count!=previousCount||Time.unscaledTime>nextStats){previousCount=g.Select.Count;nextStats=Time.unscaledTime+.22f;
                if(previousCount==0&&g.Select.Inspected>=0){Entity enemy=g.W.S.E[g.Select.Inspected];selectionText=C.S(enemy.Kind).Name+"  ·  Red";statsText=$"HP  {Mathf.CeilToInt(enemy.HP)} / {C.S(enemy.Kind).HP}     ·     {C.S(enemy.Kind).Domain}";}
                else if(previousCount==0){selectionText="No units selected";statsText="Click a unit or drag a selection box.";}
                else if(previousCount==1){ref Entity u=ref g.W.S.E[g.Select.Ids[0]];selectionText=C.S(u.Kind).Name;statsText=$"HP  {Mathf.CeilToInt(u.HP)} / {C.S(u.Kind).HP}     ·     {C.S(u.Kind).Domain}";}
                else {selectionText=previousCount.ToString("N0")+" selected";var sb=new System.Text.StringBuilder();for(int i=0;i<C.Types;i++)if(g.Select.Kinds[i]>0)sb.Append(C.S((Kind)i).Name+" ×"+g.Select.Kinds[i]+"   ");statsText=sb.ToString();}}
            float inset=0;if(g.Select.Count==1){inset=66;ink.Box(R(x,y+34,61,66),Panel);ink.Icon(R(x+2,y+36,57,61),(int)g.W.S.E[g.Select.Ids[0]].Kind);}
            ink.Text(R(x+inset,y+35,301-inset,32),selectionText,inset>0?18:22,Paper,FontStyle.Bold);ink.Text(R(x+inset,y+70,300-inset,22),statsText,12,Dim);
            if(g.Select.Count>1&&ink.Button(R(x,y+98,112,28),"Roster","Show the selection count for each type",showRoster))showRoster=!showRoster;
            if(showRoster&&g.Select.Count>1){int lines=0;for(int i=0;i<C.Types;i++)if(g.Select.Kinds[i]>0)lines++;float hh=lines*21+16;
                ink.Box(R(x,y-hh-4,235,hh),Panel);int line=0;for(int i=0;i<C.Types;i++)if(g.Select.Kinds[i]>0)ink.Text(R(x+12,y-hh+3+line++*21,210,20),C.S((Kind)i).Name+"    "+g.Select.Kinds[i],13,Paper);}
            ink.Fill(R(463,y+14,1,117),Edge);float bx=480;int unit=g.Select.Count==1?g.Select.Ids[0]:-1;Kind kind=unit>=0?g.W.S.E[unit].Kind:Kind.Scout;
            if(unit>=0&&C.Building(kind)){FactoryHud(unit,bx,y);return;}
            ink.Text(R(bx,y+10,350,20),"ORDERS",11,Accent,FontStyle.Bold);
            bool previousEnabled=GUI.enabled;GUI.enabled=previousEnabled&&g.Select.Count>0;Order[] opts=CommandOrders;for(int i=0;i<opts.Length;i++){Order o=opts[i];if(ink.Button(R(bx+(i%3)*111,y+40+(i/3)*40,104,33),OrderNames[i],OrderTips[i],g.Select.HasOrder&&g.Select.Mode==o,false,C.Types+(int)o)&&g.Select.Count>0)g.Select.Arm(o);}
            GUI.enabled=previousEnabled;float more=bx+351;ink.Fill(R(more-12,y+14,1,117),Edge);
            if(unit>=0&&kind==Kind.Commander){ink.Text(R(more,y+10,360,20),"CONSTRUCTION",11,Accent,FontStyle.Bold);
                for(int j=0;j<5;j++){Kind k=(Kind)(C.FirstBuilding+j);float bw=(width-more-22)/3;
                    if(ink.Button(R(more+(j%3)*bw,y+40+(j/3)*40,bw-5,33),Short(k),Tooltip(k),g.Select.Build==(int)k,false,(int)k)){g.Select.Cancel();g.Select.Build=(int)k;}}
                if((g.Econ.Plans[0].Active||g.Econ.Construction[0]>=0)&&ink.Button(R(more+2*((width-more-22)/3),y+80,(width-more-22)/3-5,33),"Cancel site","Cancel construction and refund its cost")){
                    if(g.Econ.Construction[0]>=0)g.Econ.Cancel(g.Econ.Construction[0],-1);else g.Econ.Plans[0].Active=false;}}
            else{ink.Text(R(more,y+10,350,20),"FIELD CONTROLS",11,Accent,FontStyle.Bold);ink.Text(R(more,y+42,365,26),"Home   Main Robot        Shift   Queue order",13,Paper);
                ink.Text(R(more,y+78,390,25),"F1   Diagnostics        F8   Clean view        F12   Capture",12,Dim);}
        }
        static readonly Order[] CommandOrders={Order.Move,Order.AttackMove,Order.Guard,Order.Patrol,Order.Stop,Order.Hold};
        static readonly string[] OrderNames={"M  Move","A  Attack-move","G  Guard","P  Patrol","S  Stop","H  Hold"};
        static readonly string[] OrderTips={"M then click · Move without engaging","A then click · Engage while advancing","G then click · Defend a unit or location","P then click · Patrol between points","S · Stop and return to idle defence","H · Hold position and fire in range"};
        static string Short(Kind k)=>k==Kind.GroundFactory?"Ground factory":k==Kind.AirFactory?"Air factory":k==Kind.Artillery?"Artillery":k==Kind.Infantry?"Infantry":k==Kind.Scout?"Scout":k==Kind.Recon?"Air recon":C.S(k).Name;
        static readonly string[] QueueLabels={"MR","TK","AR","AP","IF","AA","SC","FT","BM","RC","CR","DD","BB"};
        static string Tooltip(Kind k){ref readonly Spec a=ref C.S(k);return tooltips[(int)k]??=$"{a.Name}  ·  {a.Cost} resources  /  {a.Seconds}s  ·  HP {a.HP}  ·  DMG {a.Damage}  ·  RNG {a.Range}m  ·  SPD {a.Speed}  ·  VIS {a.Vision}m";}
        void FactoryHud(int id,float x,float y){
            Site site=g.Econ.Sites[id];ref Entity u=ref g.W.S.E[id];if(site==null)return;
            if(!u.Complete){ink.Text(R(x,y+18,480,32),"Under construction   "+(site.Progress*100).ToString("0")+"%",20,Paper,FontStyle.Bold);
                ink.Fill(R(x,y+58,320*site.Progress,5),Accent);if(ink.Button(R(x,y+80,177,34),"Cancel construction","Refund the building cost"))g.Econ.Cancel(id,-1);return;}
            if(!C.Factory(u.Kind)){ink.Text(R(x,y+26,550,45),u.Kind==Kind.Storage?"Bank capacity    +"+C.StorageCapacity:"Resource income    +"+C.Income+" / s",18,Paper);return;}
            ink.Text(R(x,y+8,355,22),"PRODUCTION",11,Accent,FontStyle.Bold);int pos=0;
            for(int i=1;i<C.FirstBuilding;i++){Kind k=(Kind)i;if(C.Producer(k)!=u.Kind)continue;
                string label=productionLabels[i]??=Short(k)+"  "+C.S(k).Cost;
                if(ink.Button(R(x+(pos%3)*124,y+36+pos/3*39,118,32),label,Tooltip(k),false,false,(int)k))g.Econ.Enqueue(id,k);pos++;}
            float qx=x+389;ink.Text(R(qx,y+8,355,22),"QUEUE   "+site.Count+" / "+C.FactoryQueue+"    ·    click to cancel",11,Accent,FontStyle.Bold);
            for(int j=0;j<site.Count;j++){float bw=(width-qx-15)/10;if(ink.Button(R(qx+j%10*bw,y+38+j/10*32,bw-2,27),QueueLabels[(int)site.Queue[j]],C.S(site.Queue[j]).Name+" · Cancel and refund any paid cost")){g.Econ.Cancel(id,j);break;}}
            if(site.Count>0){ink.Fill(R(qx,y+109,width-qx-20,5),Edge);ink.Fill(R(qx,y+109,(width-qx-20)*Mathf.Clamp01(site.Work/C.S(site.Queue[0]).Seconds),5),Accent);}
        }
        void Notice(string text){float w=Mathf.Clamp(text.Length*7+32,220,760);ink.Box(R((width-w)/2,height-184,w,29),Back);ink.Text(R((width-w)/2,height-184,w,29),text,13,Accent,FontStyle.Bold,TextAnchor.MiddleCenter);}
        void Modal(){
            ink.Fill(R(0,0,width,height),new Color(.025f,.05f,.065f,.78f));float x=(width-450)*.5f,y=(height-331)*.5f;ink.Box(R(x,y,450,331),Panel);
            bool pause=g.Page==Page.Pause;ink.Text(R(x+30,y+22,390,48),pause?"Operation paused":g.W.Winner==0?"Victory":"Defeat",35,Paper,FontStyle.Bold);
            ink.Text(R(x+30,y+80,390,28),Clock(g.W.Time)+"   ·   "+g.W.S.Built[0]+" units built   /   "+g.W.S.Lost[0]+" lost",15,Dim);
            if(pause&&ink.Button(R(x+30,y+127,390,44),"Resume","Esc · Resume the operation",false,true))g.TogglePause();
            if(ink.Button(R(x+30,y+183,390,43),"Restart","Restart the current map and seed",false,!pause))g.StartMatch(g.MapChoice,g.StartAI);
            if(ink.Button(R(x+30,y+238,390,43),"Main menu","Return to operation setup"))g.ReturnMenu();
        }
    }
}
