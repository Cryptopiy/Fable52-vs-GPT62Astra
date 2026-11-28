using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace WarStrategy
{
    public struct HardwareSample
    {
        public int VRAM,Temp;public long FreeMiB;public string Failure;
        public bool Ready=>Failure==null&&VRAM<=8704&&Temp<=78&&FreeMiB>=12288;
        public string Stop=>Failure!=null?Failure:VRAM>10752?"VRAM above 10.5 GiB":Temp>=83?"GPU temperature at 83 °C":FreeMiB<6144?"Free RAM below 6 GiB":null;
    }
    public sealed class HardwareWatch
    {
        [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Length,Load;public ulong Phys,Free,Page,FreePage,Virtual,FreeVirtual,Extended; }
        [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Memory status);
        public static Task<HardwareSample> Read()=>Task.Run(()=>{
            try{Memory mem=new Memory{Length=(uint)Marshal.SizeOf<Memory>()};if(!GlobalMemoryStatusEx(ref mem))throw new Exception("RAM telemetry unavailable");
                var start=new ProcessStartInfo("nvidia-smi","--query-gpu=memory.used,memory.total,utilization.gpu,temperature.gpu,power.draw --format=csv,noheader"){
                    CreateNoWindow=true,UseShellExecute=false,RedirectStandardOutput=true};
                using(var p=Process.Start(start)){if(!p.WaitForExit(4500)){p.Kill();throw new Exception("GPU telemetry timed out");}
                    if(p.ExitCode!=0)throw new Exception("GPU telemetry unavailable");string[] fields=p.StandardOutput.ReadToEnd().Trim().Split(',');
                    return new HardwareSample{VRAM=int.Parse(fields[0].Trim().Split(' ')[0],CultureInfo.InvariantCulture),Temp=int.Parse(fields[3].Trim(),CultureInfo.InvariantCulture),
                        FreeMiB=(long)(mem.Free/1048576)};}
            }catch(Exception ex){return new HardwareSample{Failure=ex.Message};}
        });
    }
}
