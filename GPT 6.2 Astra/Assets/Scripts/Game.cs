using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    public enum Page { Menu,Loading,Battle,Pause,Result }
    public sealed class Game:MonoBehaviour
    {
        [NonSerialized] public World W;[NonSerialized] public Economy Econ;[NonSerialized] public Opponent AI;[NonSerialized] public CameraRig Rig;[NonSerialized] public Selection Select;[NonSerialized] public SpawnTool Spawner;
        [NonSerialized] public BattleRenderer View;[NonSerialized] public FrameStats Perf;[NonSerialized] public CommandUI UI;[NonSerialized] public BattleBenchmark Bench;
        public ExpeditionLook Look{get;private set;}MenuFlyover menuScene;
        public Page Page=Page.Menu;public bool Clean,DebugView,Panel,ShowAI,SimPaused,StartAI=true,Headless;
        public int MapChoice=C.Small,SpeedIndex=1,Seed;public float LoadProgress;public string LoadText,Acceptance;
        static string[] args;bool benchmarkCli,selftest,quitting;public bool Gallery{get;private set;}double last,deadline;float accumulator;
        static int warnings,errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]static void ObserveLog(){
            warnings=errors=0;Application.logMessageReceivedThreaded-=CountLog;Application.logMessageReceivedThreaded+=CountLog;}
        static void CountLog(string condition,string stack,LogType type){if(type==LogType.Warning)System.Threading.Interlocked.Increment(ref warnings);
            else if(type==LogType.Error||type==LogType.Assert||type==LogType.Exception)System.Threading.Interlocked.Increment(ref errors);}
        public static string Root{
            get{string dir=Directory.GetParent(Application.dataPath).FullName;
                return Directory.GetParent(dir).FullName;}
        }
        public static string Option(string flag){for(int i=1;i<args.Length;i++)if(string.Equals(args[i],flag,StringComparison.OrdinalIgnoreCase))return i+1<args.Length?args[i+1]:"";return null;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]static void Bootstrap(){
            if(FindAnyObjectByType<Game>()==null)new GameObject("War Strategy · command").AddComponent<Game>();}
        void Awake(){
            args=Environment.GetCommandLineArgs();Application.runInBackground=true;QualitySettings.vSyncCount=1;Application.targetFrameRate=-1;
            Headless=SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null;if(Headless)Application.targetFrameRate=60;Perf=new FrameStats(!Headless);UI=new CommandUI(this);
            benchmarkCli=Option("-benchmark")!=null;selftest=Option("-selftest")!=null;Acceptance=Option("-accept");
            if(benchmarkCli&&Headless){Debug.Log("The rendering benchmark requires a graphics device. Headless simulation is available with -selftest.");Exit(1);return;}
            MapChoice=Option("-map")=="10"||(benchmarkCli&&Option("-map")==null)?C.Large:C.Small;StartAI=Option("-ai")!="off";
            if(int.TryParse(Option("-autoseconds"),out int secs)){using(var process=System.Diagnostics.Process.GetCurrentProcess()){
                double boot=(DateTime.UtcNow-process.StartTime.ToUniversalTime()).TotalSeconds;
                deadline=Time.realtimeSinceStartupAsDouble+Math.Max(.1,secs-boot);}}
            last=Time.realtimeSinceStartupAsDouble;
            if(!Headless)Look=new ExpeditionLook(Camera.main,Option("-quality"));
            Gallery=Option("-gallery")!=null;
            if(Gallery)StartCoroutine(VisualGallery.Run(this,Option("-gallery")));
            else if(selftest)StartCoroutine(SelfTests.Run(this));
            else if(Acceptance=="menu")StartCoroutine(InterfaceChecks.Menu(this));
            else if(benchmarkCli||Option("-map")!=null||Acceptance!=null)StartMatch(MapChoice,StartAI,benchmarkCli);
        }
        public void StartMatch(int size,bool ai,bool benchmark=false){if(Page==Page.Loading)return;MapChoice=size;StartAI=ai;StartCoroutine(Load(size,ai,benchmark));}
        IEnumerator Load(int size,bool opponent,bool benchmark){
            menuScene?.Dispose();menuScene=null;DisposeMatch();Page=Page.Loading;LoadText="Surveying terrain";LoadProgress=.08f;yield return null;
            double start=Time.realtimeSinceStartupAsDouble;int fallback=size==C.Small?C.SmallSeed:C.LargeSeed;
            Seed=int.TryParse(Option("-seed"),out int seed)?seed:fallback;
            var map=new BattleMap(size,Seed);LoadProgress=.46f;LoadText="Linking movement and intelligence";yield return null;
            W=new World(map);Econ=new Economy(W);AI=new Opponent(W,Econ);AI.Toggle(opponent);Camera cam=Camera.main;
            if(cam==null){cam=new GameObject("Map camera").AddComponent<Camera>();cam.tag="MainCamera";}
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.042f,.081f,.10f);
            Rig=new CameraRig(cam,W);Select=new Selection(W,Rig,Econ);Spawner=new SpawnTool(W,Econ);Select.SpawnAt=(k,t,p,n)=>{Log("Spawn "+n+" "+C.S(k).Name+" for "+Team(t));Spawner.Queue(k,t,p,n);};
            LoadProgress=.72f;LoadText="Drawing the operation map";yield return null;
            if(!Headless)View=new BattleRenderer(W,Rig,Select,Econ);
            LoadProgress=1;UI.NewBattle();Panel=DebugView=Clean=SimPaused=ShowAI=false;SpeedIndex=1;accumulator=0;Page=Page.Battle;
            Debug.Log($"FIELD READY {size/1000}km seed {Seed} in {Time.realtimeSinceStartupAsDouble-start:F3}s; {map.Props.Length} props; {map.Fields.Length} deposits");
            if(benchmark)Bench=new BattleBenchmark(this,benchmarkCli||Acceptance=="panel-bench");
            else if(Acceptance!=null)StartCoroutine(AcceptanceRun.Run(this,Acceptance));
        }
        public void StartBenchmark(){Log("Run benchmark");StartMatch(Option("-map")=="5"?C.Small:C.Large,false,true);}
        public void ReturnMenu(){if(Bench!=null&&!Bench.Done){Bench.Finish("Returned to menu");return;}StopAllCoroutines();DisposeMatch();Page=Page.Menu;Clean=false;Panel=false;}
        void DisposeMatch(){View?.Dispose();View=null;Bench=null;W=null;AI=null;Select=null;Econ=null;Spawner=null;Rig=null;QualitySettings.vSyncCount=1;}
        void OnDestroy(){menuScene?.Dispose();View?.Dispose();Look?.Dispose();Perf?.Dispose();UI?.Dispose();}
        public void Exit(int code){if(quitting)return;quitting=true;
            if(code==0&&(errors!=0||warnings!=0)&&(Gallery||selftest||benchmarkCli||Option("-accept")!=null))code=1;
            Debug.Log($"UNITY LOG COUNTS warnings={warnings} errors={errors}");Debug.Log("WAR STRATEGY EXIT "+code);Application.Quit(code);}
        public static string Team(int t)=>t==0?"Blue":"Red";
        public void Log(string action)=>Debug.Log("CONTROL · "+action);
        public void Function(int key){
            if(key==12){Screenshot();return;}
            if(key==3){if(AI!=null){AI.Toggle(!AI.Enabled);Log("Enemy AI "+AI.Enabled);}else{StartAI=!StartAI;Log("Enemy AI at start "+StartAI);}return;}
            if(W==null)return;
            if(key==1){DebugView=!DebugView;Log("Diagnostics "+DebugView);}
            if(key==2){Panel=!Panel;if(!Panel)Select.Cancel();Log("Test panel "+Panel);}
            if(key==8){Clean=!Clean;Log("Clean view "+Clean);}
        }
        public void Screenshot(){
            if(Headless)return;string dir=Path.Combine(Root,"War Strategy","Screenshots");Directory.CreateDirectory(dir);
            string filename=Path.Combine(dir,"war_strategy_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+".png");
            ScreenCapture.CaptureScreenshot(filename);Log("Screenshot "+filename);
        }
        public void SetSpeed(int index){SpeedIndex=Mathf.Clamp(index,0,C.Speeds.Length-1);Log("Game speed "+C.Speeds[SpeedIndex]);}
        public void TogglePause(){if(Page==Page.Battle)Page=Page.Pause;else if(Page==Page.Pause)Page=Page.Battle;}
        void Update(){
            double now=Time.realtimeSinceStartupAsDouble;float frame=(float)Math.Max(.00001,now-last);last=now;Perf.Push(frame,now);
            if(deadline>0&&now>=deadline){Exit(Gallery||selftest||Acceptance!=null||Bench!=null?1:0);return;}
            var k=Keyboard.current;if(k!=null){
                if(k.f1Key.wasPressedThisFrame)Function(1);if(k.f2Key.wasPressedThisFrame)Function(2);if(k.f3Key.wasPressedThisFrame)Function(3);
                if(k.f8Key.wasPressedThisFrame)Function(8);if(k.f12Key.wasPressedThisFrame)Function(12);
                if(k.escapeKey.wasPressedThisFrame&&(Page==Page.Battle||Page==Page.Pause)){if(Select==null||!Select.Cancel())TogglePause();}
            }
            if(Page==Page.Menu&&!Headless){menuScene??=new MenuFlyover(Camera.main);menuScene.Draw(Look,frame,Gallery);return;}
            if(W==null||Page==Page.Loading)return;
            if(Page==Page.Battle&&Bench==null&&!Headless&&!Gallery){
                bool over=UI.OverMapUI();Rig.Update(Mathf.Min(frame,.12f),over,Acceptance==null&&Application.isFocused,Select.Count>0);
                if(!Clean)Select.Handle(over,UI.Typing);else Select.Handle(false,false);
            }
            Spawner.Update();Timings ms=default;
            if(Page==Page.Battle&&!SimPaused){
                accumulator+=Mathf.Min(frame,.35f)*C.Speeds[SpeedIndex];
                int loops=0;long budget=Timer.Now;
                while((W.TickInProgress||accumulator>=C.Tick)&&loops<C.MaxTicks){
                    long t=Timer.Now;if(!W.TickInProgress){accumulator-=C.Tick;W.BeginTick();}
                    bool complete=W.AdvanceTick(C.SimBatch);if(complete){Econ.Step(AI.Enabled);loops++;}ms.Sim+=Timer.Since(t);
                    if(complete){t=Timer.Now;AI.Step();ms.AI+=Timer.Since(t);}
                    if(Timer.Since(budget)>=C.SimBudgetMs)break;
                }
                accumulator=Mathf.Min(accumulator,C.Tick*C.MaxTicks);
                long path=Timer.Now;W.Nav.Work();ms.Path=Timer.Since(path);
                if(W.Winner>=0&&Bench==null)Page=Page.Result;
            }
            if(Page==Page.Battle){long fog=Timer.Now;W.Fog.Update(W.S);View?.UpdateFogTexture();ms.Fog=Timer.Since(fog);}
            if(View!=null){long t=Timer.Now;float visualTime=Gallery?2.5f+W.Time:Time.time;Look.Frame(Rig.Height,visualTime);
                Perf.Submitted=View.Draw(Mathf.Clamp01(accumulator/C.Tick),Clean,visualTime);ms.Render=Timer.Since(t);}
            Perf.Cpu=ms;Bench?.Update(now,frame);
        }
        void OnGUI(){if(!Headless&&UI!=null)UI.Draw();}
    }
}
