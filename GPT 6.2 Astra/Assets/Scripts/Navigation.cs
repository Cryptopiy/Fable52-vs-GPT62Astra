using System;
using UnityEngine;

namespace WarStrategy
{
    public sealed class Navigation
    {
        sealed class Flow
        {
            public int Goal=-1, Wanted, Region, Read, Write, Stamp, Revision=-1;
            public Domain Domain;
            public byte[] Directions;
            public int[] Frontier;
        }
        readonly BattleMap map;
        readonly Flow[] flows=new Flow[C.FlowSlots];
        static readonly int[] Dx={1,0,-1,0,1,-1,-1,1}, Dz={0,1,0,-1,1,1,-1,-1};
        int clock,next;
        public Navigation(BattleMap m){map=m;for(int i=0;i<flows.Length;i++)flows[i]=new Flow();}
        public int Request(Vector2 from,Vector2 wanted,Domain d,out bool projected){
            int src=map.Cell(from), dest=map.Cell(wanted), region=map.Component[d==Domain.Naval?1:0][src];
            int oldest=0;
            for(int i=0;i<flows.Length;i++){var f=flows[i];
                if(f.Goal>=0&&f.Wanted==dest&&f.Domain==d&&f.Region==region&&f.Revision==map.Revision){f.Stamp=++clock;projected=dest!=f.Goal;return i;}
                if(f.Stamp<flows[oldest].Stamp)oldest=i;
            }
            var field=flows[oldest];field.Wanted=dest;field.Domain=d;field.Region=region;
            field.Goal=map.Pass(dest,d)&&map.Component[d==Domain.Naval?1:0][dest]==region?dest:map.Nearest(wanted,d,region);
            projected=field.Goal!=dest;field.Stamp=++clock;field.Revision=map.Revision;field.Read=field.Write=0;
            if(field.Directions==null){field.Directions=new byte[map.N*map.N];field.Frontier=new int[map.N*map.N];}
            else Array.Clear(field.Directions,0,field.Directions.Length);
            if(field.Goal>=0){field.Directions[field.Goal]=9;field.Frontier[field.Write++]=field.Goal;}
            return oldest;
        }
        public void Work(int budget=C.PathBudget){
            map.RefreshConnectivity(budget);
            int unused=0;
            while(budget>0&&unused<flows.Length){
                if(next==flows.Length)next=0;var f=flows[next++];
                if(f.Read>=f.Write||f.Revision!=map.Revision){unused++;continue;}
                unused=0;int end=Math.Min(f.Write,f.Read+Math.Min(C.Movement.FlowSlice,budget));
                budget-=end-f.Read;
                while(f.Read<end){int cur=f.Frontier[f.Read++],cx=cur%map.N,cz=cur/map.N;
                    for(int k=0;k<8;k++){int x=cx-Dx[k],z=cz-Dz[k];if((uint)x>=map.N||(uint)z>=map.N)continue;
                        int c=z*map.N+x;if(f.Directions[c]!=0||!map.Step(cur,c,f.Domain))continue;
                        f.Directions[c]=(byte)(k+1);f.Frontier[f.Write++]=c;
                    }
                }
            }
        }
        public bool Direct(Vector2 p,Vector2 dest,Domain d){
            float length=(dest-p).magnitude;int steps=Math.Max(1,Mathf.CeilToInt(length/(C.NavCell*C.Movement.NavSample)));int prev=map.Cell(p);
            for(int j=1;j<=steps;j++){int c=map.Cell(Vector2.Lerp(p,dest,(float)j/steps));if(!map.Step(prev,c,d))return false;prev=c;}
            return true;
        }
        public Vector2 Waypoint(Vector2 p,Vector2 goal,Vector2 slot,Domain domain,out bool ended,out bool projected){
            ended=false;projected=false;Vector2 final=map.Clamp(goal+slot);
            if(domain==Domain.Air){ended=true;return final;}
            float local=Mathf.Max(C.Movement.LocalRoute,slot.magnitude+C.Movement.SlotApproach);
            if((p-final).sqrMagnitude<local*local && Direct(p,final,domain)){ended=true;return final;}
            int index=Request(p,goal,domain,out projected);Flow f=flows[index];int cell=map.Cell(p);
            if(f.Goal<0){ended=true;return p;}
            if(cell==f.Goal){ended=true;
                if(projected)return map.Center(f.Goal);
                if(Direct(p,final,domain))return final;
                Vector2 last=map.Center(f.Goal);int steps=Mathf.CeilToInt(Vector2.Distance(last,final)/(C.NavCell*.5f));
                for(int i=1;i<=steps;i++){Vector2 next=Vector2.Lerp(map.Center(f.Goal),final,(float)i/steps);if(!Direct(last,next,domain))break;last=next;}
                return last;}
            byte dir=f.Directions[cell];
            if(dir==0){if(f.Read==f.Write&&!map.ConnectivityPending){ // Handle a source still on a just-evacuated footprint.
                    float best=(p-goal).sqrMagnitude;int fallback=cell;
                    for(int k=0;k<8;k++){int x=cell%map.N+Dx[k],z=cell/map.N+Dz[k];if((uint)x>=map.N||(uint)z>=map.N)continue;
                        int n=z*map.N+x;float dd=(map.Center(n)-goal).sqrMagnitude;if(dd<best&&map.Step(cell,n,domain)){fallback=n;best=dd;}}
                    ended=fallback==cell;projected=true;return map.Center(fallback);}
                return p;}
            int d=dir-1;return map.Center(cell+Dz[d]*map.N+Dx[d]);
        }
    }
}
