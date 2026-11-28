using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace WarStrategy
{
    public sealed class BattleBenchmark
    {
        readonly Game game;readonly bool quit;readonly float[] frames=new float[C.PerfSamples];
        readonly List<string> csv=new List<string>(),table=new List<string>();readonly string path;
        readonly Vector2[,] centres=new Vector2[2,3];readonly int[,] ordinal=new int[2,3];int step,phase,spawned,n,peakVram,peakTemp,gateAttempts;
        int playable,comfort,collapse;long peakMemory,stepShots;double drawSum,phaseStart,nextHardware,started;float stepTime;Timings sum;
        Task<HardwareSample> sensor;public bool Done;public string Status="Checking shared GPU";
        public BattleBenchmark(Game g,bool autoQuit){
            game=g;quit=autoQuit;var w=g.W;w.Judge=false;g.AI.Toggle(false);w.Clear();w.Fog.Reveal=true;g.SimPaused=true;
            int coastCell=w.Map.Nearest(new Vector2(w.Map.Bank(0,w.Map.Size*.5f),w.Map.Size*.5f),Domain.Naval);
            Vector2 coast=w.Map.Center(coastCell);
            for(int t=0;t<2;t++){float sign=t==0?-1:1;
                centres[t,0]=w.Map.Center(w.Map.Nearest(coast+new Vector2(170,sign*68),Domain.Ground));
                centres[t,1]=w.Map.Center(w.Map.Nearest(coast+new Vector2(-125,sign*78),Domain.Naval));centres[t,2]=coast+new Vector2(45,sign*65);}
            g.Rig.Focus=coast+Vector2.right*26;g.Rig.Height=g.Rig.TargetHeight=w.Map.Size*C.Stress.ViewFraction;g.Rig.Yaw=0;g.Rig.Apply();
            path=Path.Combine(Game.Root,"Benchmarks","benchmark_"+(w.Map.Size/1000)+"_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            csv.Add("units,avg_fps,one_percent_low,min_fps,worst_ms,simulation_ms,path_ms,fog_ms,ai_ms,render_prep_ms,peak_managed_mib,draw_calls,frames,alive_end,game_seconds,shots_fired,preset");
            table.Add("| Units | Avg FPS | 1% low | Min FPS | Worst ms | Sim ms | Path ms | Fog ms | AI ms | Render prep ms | Managed MiB | Draws | Frames | Alive at end | Game seconds | Shots |");
            table.Add("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
            started=Time.realtimeSinceStartupAsDouble;sensor=HardwareWatch.Read();
        }
        public void Update(double now,float dt){
            if(Done)return;
            if(sensor!=null&&sensor.IsCompleted){
                var hw=sensor.Result;sensor=null;peakVram=Math.Max(peakVram,hw.VRAM);peakTemp=Math.Max(peakTemp,hw.Temp);
                if(phase==0){
                    if(hw.Ready){phase=1;QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;nextHardware=now+C.Stress.SensorInterval;}
                    else if(hw.Failure!=null||++gateAttempts>=10){Finish("Launch gate: "+(hw.Failure??"shared resources unavailable"));return;}
                    else{nextHardware=now+UnityEngine.Random.Range(30,91);Status="Waiting for shared GPU";}
                }else if(hw.Stop!=null){Finish(hw.Stop);return;}else nextHardware=now+C.Stress.SensorInterval;
            }
            if(sensor==null&&now>=nextHardware)sensor=HardwareWatch.Read();
            if(now-started>=C.Stress.MaxSeconds){Finish("Benchmark safety time limit");return;}
            if(phase==0)return;
            if(phase==1){
                int total=C.Steps[step];Status="Deploying "+total.ToString("N0")+" units";
                int end=Math.Min(total,spawned+C.SpawnBudget*2);long deployStart=Timer.Now;
                while(spawned<end){
                    int t=spawned%2,serial=spawned/2;Kind k=C.Mix[serial%C.Mix.Length];Domain d=C.S(k).Domain;
                    int lane=d==Domain.Ground?0:d==Domain.Naval?1:2,index=ordinal[t,lane]++;
                    float spacing=d==Domain.Naval?C.Stress.NavalSpacing:d==Domain.Air?C.Stress.AirSpacing:C.Stress.GroundSpacing;
                    int columns=Mathf.Max(3,Mathf.CeilToInt(Mathf.Sqrt(total/(lane==0?4f:8f))));
                    if(lane==1)columns=Mathf.Min(columns,Mathf.Max(9,(int)(game.W.Map.Size*.065f/spacing)));
                    float along=(index/columns)*spacing,across=(index%columns)*spacing;
                    float z=game.W.Map.Size*.5f+(t==0?-1:1)*(39+along);z=Mathf.Clamp(z,20,game.W.Map.Size-20);
                    float shore=game.W.Map.Bank(0,z);Vector2 p=new Vector2(shore+(lane==1?-30-across:lane==2?12+across:40+across),z);
                    int id=game.W.Spawn(k,t,p);
                    if(id>=0){var cmd=new Instruction(Order.AttackMove,centres[1-t,lane]);cmd.Offset=new Vector2(lane==1?-across:across,(t==0?1:-1)*along*.38f);game.W.S.Give(id,cmd);}
                    spawned++;
                    if((spawned&31)==0&&Timer.Since(deployStart)>C.Stress.SliceMs)break;
                }
                if(spawned==total){stepTime=game.W.Time;stepShots=game.W.Guns.Fired;game.SimPaused=false;phase=2;phaseStart=now;Status="Settling "+total.ToString("N0")+" units";}return;
            }
            if(phase==2&&now-phaseStart>=C.BenchmarkSettle){phase=3;phaseStart=now;n=0;sum=default;peakMemory=0;drawSum=0;Status="Measuring "+C.Steps[step].ToString("N0")+" units";return;}
            if(phase==3){if(n<frames.Length)frames[n++]=dt;var f=game.Perf;Timings t=f.Cpu;
                sum.Sim+=t.Sim;sum.Path+=t.Path;sum.Fog+=t.Fog;sum.AI+=t.AI;sum.Render+=t.Render;drawSum+=f.DrawCalls;
                peakMemory=Math.Max(peakMemory,GC.GetTotalMemory(false));if(now-phaseStart<C.BenchmarkMeasure)return;
                int total=C.Steps[step];var r=FrameStats.Summarize(frames,n);
                double[] values={total,r.Average,r.Low,r.Min,r.Worst,sum.Sim/n,sum.Path/n,sum.Fog/n,sum.AI/n,sum.Render/n,peakMemory/1048576.0,drawSum/n,n,game.W.S.Alive,game.W.Time-stepTime,game.W.Guns.Fired-stepShots};
                var parts=Array.ConvertAll(values,v=>v.ToString("0.##",CultureInfo.InvariantCulture));csv.Add(string.Join(",",parts)+","+ExpeditionLook.Preset);table.Add("| "+string.Join(" | ",parts)+" |");
                if(r.Average>=C.Playable)playable=total;if(r.Average>=C.Comfort)comfort=total;if(r.Average<C.Collapse&&collapse==0)collapse=total;
                Debug.Log("BENCH "+csv[csv.Count-1]);Save("In progress");
                if(r.Average<C.BenchmarkStopFps){Finish("Step average below 5 FPS");return;}
                if(++step==C.Steps.Length){Finish("Largest step completed");return;}
                phase=4;phaseStart=now;game.SimPaused=true;spawned=0;Array.Clear(ordinal,0,ordinal.Length);Status="Clearing battlefield";return;
            }
            if(phase==4){long cleanup=Timer.Now;var s=game.W.S;
                while(s.Alive>0&&Timer.Since(cleanup)<C.Stress.SliceMs)game.W.Kill(s.Live[s.Alive-1],false);
                if(s.Alive==0){game.W.Clear();phase=5;phaseStart=now;}return;}
            if(phase==5&&now-phaseStart>=C.BenchmarkClear)phase=1;
        }
        void Save(string reason){
            string summary=$"Playable limit {playable:N0} · Comfort limit {comfort:N0} · Collapse point {(collapse==0?"not reached":collapse.ToString("N0"))}";
            string md=$"# War Strategy benchmark\n\n{game.W.Map.Size/1000} × {game.W.Map.Size/1000} km · {Screen.width} × {Screen.height} · {SystemInfo.graphicsDeviceName} · {ExpeditionLook.Preset} preset\n\n"+
                string.Join("\n",table)+"\n\n"+summary+$"\n\nStop reason: {reason}. Peak shared GPU memory {peakVram} MiB. Peak GPU temperature {peakTemp} °C.\n";
            File.WriteAllLines(path+".csv",csv);File.WriteAllText(path+".md",md);
        }
        public void Finish(string reason){
            if(Done)return;Done=true;QualitySettings.vSyncCount=1;Save(reason);Status=reason;Debug.Log("BENCHMARK SUMMARY\n"+File.ReadAllText(path+".md"));
            if(quit)game.Exit(0);else game.ReturnMenu();
        }
    }
}
