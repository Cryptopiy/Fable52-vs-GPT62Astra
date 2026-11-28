using System;
using System.Collections;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace WarStrategy
{
    public static class InterfaceChecks
    {
        [DllImport("user32.dll")]static extern bool PostMessage(IntPtr hwnd,uint message,IntPtr w,IntPtr l);
        static int failures;
        static void Check(bool ok,string s){UnityEngine.Debug.Log((ok?"ACCEPT PASS ":"ACCEPT FAIL ")+s);if(!ok)failures++;}
        static IEnumerator Click(float x,float y){
            using(var proc=Process.GetCurrentProcess()){
                float scale=Mathf.Min(Screen.width/1280f,Screen.height/720f);int xx=(int)(x*scale),yy=(int)(y*scale);
                IntPtr point=(IntPtr)((yy<<16)|(xx&65535));IntPtr hwnd=proc.MainWindowHandle;
                if(hwnd!=IntPtr.Zero){PostMessage(hwnd,0x200,IntPtr.Zero,point);yield return null;PostMessage(hwnd,0x201,(IntPtr)1,point);
                    yield return new WaitForSecondsRealtime(.06f);PostMessage(hwnd,0x202,IntPtr.Zero,point);}
            }yield return new WaitForSecondsRealtime(.25f);
        }
        public static IEnumerator Menu(Game g){
            yield return new WaitForSecondsRealtime(1);g.Screenshot();yield return new WaitForSecondsRealtime(.4f);
            yield return Click(1100,226);Check(!ExpeditionLook.High,"V-19 Performance menu control switches the live preset");
            yield return Click(900,226);Check(ExpeditionLook.High,"V-19 High menu control restores the full preset");
            yield return Click(1100,330);Check(g.MapChoice==C.Large,"native window click selects 10km menu option");
            yield return Click(900,330);Check(g.MapChoice==C.Small,"native window click selects 5km menu option");
            yield return Click(1100,435);Check(!g.StartAI,"native window click disables opponent at start");
            yield return Click(900,435);Check(g.StartAI,"native window click selects Normal AI");
            yield return Click(991,530);yield return new WaitForSecondsRealtime(.7f);
            if(g.Page==Page.Menu){Check(false,"native Start button");g.Exit(1);}
        }
        static IEnumerator Tap(Keyboard kb,Key key){
            InputSystem.QueueStateEvent(kb,new KeyboardState(key));yield return null;yield return null;
            InputSystem.QueueStateEvent(kb,new KeyboardState());yield return null;yield return null;
        }
        static IEnumerator PanelClick(Game g,float x,float y){yield return Click(932+x,97+y-g.UI.PanelScrollY);}
        static IEnumerator ScrollDown(Game g){
            for(int j=0;j<4&&g.UI.PanelScrollY<250;j++)yield return Click(1258,542);
        }
        static IEnumerator CameraInputs(Game g,Keyboard keyboard){
            var rig=g.Rig;var mouse=InputSystem.AddDevice<Mouse>();Vector2 centre=Vector2.one*g.W.Map.Size*.5f;
            var neutral=new MouseState{position=new Vector2(Screen.width*.5f,Screen.height*.5f)};
            InputSystem.QueueStateEvent(mouse,neutral);yield return null;g.SimPaused=true;
            float pan=0;bool mapped=true;
            foreach(Key key in new[]{Key.D,Key.RightArrow,Key.A,Key.LeftArrow,Key.W,Key.UpArrow,Key.S,Key.DownArrow}){
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(key));yield return null;
                rig.SnapFocus(centre);rig.Yaw=0;rig.Update(.1f,false,false,false);Vector2 d=rig.Focus-centre;
                if(key==Key.D)pan=d.x;
                bool positive=key==Key.D||key==Key.RightArrow||key==Key.W||key==Key.UpArrow;
                bool horizontal=key==Key.D||key==Key.RightArrow||key==Key.A||key==Key.LeftArrow;
                mapped&=(horizontal?d.x:d.y)*(positive?1:-1)>1;
            }
            InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.D,Key.LeftShift));yield return null;
            rig.SnapFocus(centre);rig.Update(.1f,false,false,false);float fast=rig.Focus.x-centre.x;
            Check(mapped&&Mathf.Abs(fast-2*pan)<.1f,"W-09/12 eight pan bindings and double Shift speed while paused");
            yield return Tap(keyboard,Key.E);float yaw=rig.Yaw;yield return Tap(keyboard,Key.Q);
            Check(yaw>0&&rig.Yaw<yaw,"W-09 E and Q rotate the running camera in opposite directions");
            rig.Yaw=0;rig.SnapFocus(centre);float height=rig.Height;
            var wheel=neutral;wheel.scroll=new Vector2(0,120);InputSystem.QueueStateEvent(mouse,wheel);yield return null;yield return null;
            Check(rig.TargetHeight<height&&rig.Height<height&&rig.Height>rig.TargetHeight,"W-10 wheel changes target height with smooth interpolation");
            var drag=neutral.WithButton(MouseButton.Middle);drag.delta=new Vector2(30,20);InputSystem.QueueStateEvent(mouse,drag);yield return null;yield return null;
            Check((rig.Focus-centre).sqrMagnitude>1,"W-09 middle mouse drag pans the running camera");
            bool edges=true;foreach(var direction in new[]{Vector2.left,Vector2.right,Vector2.up,Vector2.down}){
                var edge=neutral;edge.position=neutral.position+Vector2.Scale(direction,neutral.position-Vector2.one);
                InputSystem.QueueStateEvent(mouse,edge);yield return null;rig.SnapFocus(centre);rig.Update(.1f,true,true,false);
                edges&=Vector2.Dot(rig.Focus-centre,direction)>1;}
            Check(edges,"W-09 all four screen edges pan, including the edges occupied by the HUD");
            InputSystem.QueueStateEvent(mouse,neutral);yield return null;rig.Height=rig.TargetHeight=rig.Maximum;rig.Apply();yield return Tap(keyboard,Key.Home);
            Check((rig.Focus-g.W.S.E[g.W.S.Commanders[0]].P).sqrMagnitude<1,"W-11 Home key centres the live commander");
            foreach(int h in new[]{720,1080,1440}){int w=h*16/9;float scale=CommandUI.ScaleFor(w,h);
                Check(w/scale==1280&&h/scale==720,$"W-83 {w} × {h} resolves to the validated 1280 × 720 interface bounds");}
            InputSystem.RemoveDevice(mouse);rig.Height=rig.TargetHeight=C.HomeHeight;rig.Yaw=0;rig.Home();rig.Apply();g.SimPaused=false;
        }
        public static IEnumerator LaunchBenchmark(Game g){
            var k=InputSystem.AddDevice<Keyboard>();yield return Tap(k,Key.F2);yield return Tap(k,Key.F1);yield return ScrollDown(g);
            yield return PanelClick(g,230,559);
            yield return PanelClick(g,150,648);InputSystem.RemoveDevice(k);
            bool launched=g.Page==Page.Loading||g.Bench!=null;Check(launched,"native F2 benchmark button starts a fresh benchmark with diagnostics open");if(!launched)g.Exit(1);
        }
        public static IEnumerator Battle(Game g){
            Check(g.Page==Page.Battle&&g.MapChoice==C.Small&&g.AI.Enabled,"native Start button opens a 5km Normal operation");
            Keyboard kb=InputSystem.AddDevice<Keyboard>();yield return CameraInputs(g,kb);yield return Tap(kb,Key.F2);Check(g.Panel,"F2 input opens test panel");
            yield return Tap(kb,Key.F3);Check(!g.AI.Enabled,"F3 input disables opponent");
            yield return Click(1160,112);Check(g.W.EnemyPassive,"panel checkbox suppresses enemy unit weapons");yield return Click(1160,112);
            yield return Click(979,178);yield return Click(1160,380);Check(g.Select.Spawn==(int)Kind.Tank&&g.Select.SpawnTeam==1,"panel type picker and enemy faction");
            yield return Click(992,380);yield return Click(977,454);Check(g.Select.SpawnTeam==0&&g.Select.SpawnCount==10,"player faction and ×10 count button");
            var m=InputSystem.AddDevice<Mouse>();Vector2 point=g.W.Map.Starts[0]+Vector2.right*68;Vector3 pixel=g.Rig.Cam.WorldToScreenPoint(new Vector3(point.x,g.W.Map.Height(point),point.y));
            var state=new MouseState{position=new Vector2(pixel.x,pixel.y)};InputSystem.QueueStateEvent(m,state);yield return null;
            InputSystem.QueueStateEvent(m,state.WithButton(MouseButton.Left));yield return null;yield return null;InputSystem.QueueStateEvent(m,state);yield return null;
            while(g.Spawner.Busy)yield return null;Check(g.W.S.Count[0,(int)Kind.Tank]>=10,"map click deploys ten real tanks and preserves deployment mode");
            InputSystem.QueueStateEvent(m,state.WithButton(MouseButton.Right));yield return null;yield return null;InputSystem.QueueStateEvent(m,state);yield return null;
            Check(g.Select.Spawn<0,"right-click cancels deployment");InputSystem.RemoveDevice(m);
            yield return ScrollDown(g);yield return PanelClick(g,76,454);yield return PanelClick(g,232,454);
            Check(g.W.Fog.Reveal&&g.Rig.Free,"native reveal and free-camera buttons");
            yield return PanelClick(g,76,489);yield return PanelClick(g,232,489);
            Check(g.Econ.Bank[0]==g.Econ.Capacity[0]&&g.Econ.Bank[1]==g.Econ.Capacity[1],"native resource grants to both banks");
            yield return PanelClick(g,76,559);yield return PanelClick(g,148,595);yield return PanelClick(g,225,559);
            Check(g.SimPaused&&g.SpeedIndex==2&&g.ShowAI,"native simulation pause, 2× speed and AI debug");
            yield return PanelClick(g,225,559);yield return PanelClick(g,76,559);yield return PanelClick(g,92,595);
            yield return PanelClick(g,76,454);yield return PanelClick(g,232,454);
            yield return Tap(kb,Key.F1);Check(g.DebugView,"F1 input enables diagnostic panel");
            yield return Tap(kb,Key.F12);yield return new WaitForSecondsRealtime(.3f);
            yield return Tap(kb,Key.F8);Check(g.Clean,"F8 input removes HUD, panels and world annotations");
            yield return Tap(kb,Key.F12);yield return new WaitForSecondsRealtime(.3f);
            yield return Tap(kb,Key.Escape);Check(g.Page==Page.Pause,"Escape input pauses during clean view");yield return Tap(kb,Key.Escape);
            yield return Tap(kb,Key.F8);yield return Tap(kb,Key.F3);yield return Tap(kb,Key.F2);yield return Tap(kb,Key.F1);
            yield return new WaitForSecondsRealtime(62);
            Check(g.Page==Page.Battle&&g.W.Time>55,"continued windowed normal play");
            yield return Tap(kb,Key.F2);yield return ScrollDown(g);yield return PanelClick(g,148,523);
            Check(g.Page==Page.Result&&g.W.Winner==0,"native kill-enemy button opens Victory");var prior=g.W;g.Acceptance=null;
            yield return Click(637,399);yield return new WaitForSecondsRealtime(1);
            Check(g.Page==Page.Battle&&g.W!=prior&&g.W.S.Commanders[0]>=0,"native Restart creates a fresh match");
            yield return Tap(kb,Key.Escape);yield return Click(638,452);yield return new WaitForSecondsRealtime(.45f);
            Check(g.Page==Page.Menu,"native pause-menu return");InputSystem.RemoveDevice(kb);
            if(failures!=0){g.Exit(1);yield break;}yield return Click(890,594);yield return new WaitForSecondsRealtime(.5f);g.Exit(1);
        }
    }
    public sealed class InputCheckDriver:MonoBehaviour
    {
        public void Begin(Game game){StartCoroutine(InterfaceChecks.Battle(game));}
    }
}
