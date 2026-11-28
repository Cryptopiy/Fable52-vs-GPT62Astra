using System;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;

namespace WarStrategy
{
    public struct Timings { public double Sim,Path,Fog,AI,Render; }
    public static class Timer { public static long Now=>Stopwatch.GetTimestamp();public static double Since(long tick)=>(Stopwatch.GetTimestamp()-tick)*1000.0/Stopwatch.Frequency; }
    public struct FrameSummary { public double Average,Low,Min,Worst;public int Count; }
    public sealed class FrameStats:IDisposable
    {
        readonly float[] frames=new float[C.PerfSamples],scratch=new float[C.PerfSamples];int write,used;double refresh;
        ProfilerRecorder batches;public int DrawCalls=>batches.Valid&&batches.LastValue>0?(int)batches.LastValue:Submitted;
        public int Submitted;public float CurrentMs;public FrameSummary Last;public Timings Cpu;
        public FrameStats(bool graphics){if(graphics)batches=ProfilerRecorder.StartNew(ProfilerCategory.Render,"Draw Calls Count",1);}
        public void Push(float dt,double now){
            if(dt<=0)return;CurrentMs=dt*1000;frames[write++]=dt;if(write==frames.Length)write=0;used=Math.Min(used+1,frames.Length);
            if(now<refresh)return;refresh=now+C.StatsPeriod;int count=0;double sum=0;
            for(int j=1;j<=used&&sum<5;j++){float f=frames[(write-j+frames.Length)%frames.Length];scratch[count++]=f;sum+=f;}
            Last=Summarize(scratch,count);
        }
        public static FrameSummary Summarize(float[] values,int count){
            if(count==0)return default;double sum=0,tail=0;Array.Sort(values,0,count);int n=Math.Max(1,(int)Math.Ceiling(count*.01));
            for(int i=0;i<count;i++){sum+=values[i];if(i>=count-n)tail+=values[i];}
            return new FrameSummary{Average=count/sum,Low=n/tail,Min=1.0/values[count-1],Worst=values[count-1]*1000,Count=count};
        }
        public void Dispose(){batches.Dispose();}
    }
}
