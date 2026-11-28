using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class SpawnTool
    {
        struct Batch { public Kind Kind;public int Team,Count,Done,Candidate;public Vector2 Point; }
        readonly Batch[] jobs=new Batch[64];int head,count;readonly World w;readonly Economy econ;
        public bool Busy=>count>0;
        public SpawnTool(World world,Economy economy){w=world;econ=economy;}
        public void Queue(Kind k,int team,Vector2 point,int number){
            if(k==Kind.Commander)return;
            if(C.S(k).Domain==Domain.Naval&&!w.Map.Pass(w.Map.Cell(point),Domain.Naval)){w.Tell("Ships require open water");return;}
            if(!C.Building(k)&&C.S(k).Domain==Domain.Ground&&!w.Map.Pass(w.Map.Cell(point),Domain.Ground)){
                int cell=w.Map.Nearest(point,Domain.Ground);if(cell<0){w.Tell("No accessible ground");return;}point=w.Map.Center(cell);}
            if(count==jobs.Length){w.Tell("Spawn queue full");return;}
            jobs[(head+count++)%jobs.Length]=new Batch{Kind=k,Team=team,Point=w.Map.Clamp(point),Count=Mathf.Clamp(number,1,C.PanelMax)};
        }
        public void Update(){
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
            for(int work=0;work<C.SpawnBudget&&count>0;work++){
                ref Batch b=ref jobs[head];bool building=C.Building(b.Kind);int id;
                Vector2 p=w.Map.Clamp(b.Point+C.Disc(b.Candidate++,building?C.S(b.Kind).Radius*2:C.S(b.Kind).Radius*C.Movement.SpawnGap));
                if(!building&&C.S(b.Kind).Domain!=Domain.Air&&(!w.Map.Pass(w.Map.Cell(p),C.S(b.Kind).Domain)||!w.Room(p,b.Kind))){
                    if(b.Candidate>Mathf.Max(500,b.Count*32)){w.Tell("No more deployment space");head=(head+1)%jobs.Length;count--;}
                    continue;}
                if(building)id=econ.DebugBuilding(b.Kind,b.Team,p);
                else id=w.Spawn(b.Kind,b.Team,p);
                b.Done++;
                if(b.Done>=b.Count||id<0){head=(head+1)%jobs.Length;count--;}
                if((work&7)==7&&(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency>C.Movement.SpawnBudgetMs)break;
            }
        }
    }
}
