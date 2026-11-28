using System;
using UnityEngine;

namespace WarStrategy
{
    public struct Instruction
    {
        public Order Mode; public Vector2 Point,Offset; public int Target;
        public Instruction(Order mode,Vector2 p,int target=-1){Mode=mode;Point=p;Offset=default;Target=target;}
    }
    public struct Entity
    {
        public bool Alive, Moving, Complete;
        public Kind Kind; public int Team, Generation, Dense, Spatial, PrevLink, NextLink, QHead,QCount, Focus;
        public Vector2 P,Previous,Anchor,RunEnd;
        public float HP,Heading,Cooldown,LastHit,RunRemaining;
        public Instruction Job;
    }
    public sealed class Entities
    {
        public readonly Entity[] E=new Entity[C.Slots];
        public readonly int[] Live=new int[C.Slots], Units=new int[2], Structures=new int[2], Commanders={-1,-1}, Built=new int[2], Lost=new int[2];
        public readonly int[,] Count=new int[2,C.Types];
        public readonly int[] Buildings=new int[2*C.BuildingCap];
        public int Alive, BuildingCount;
        readonly int[] free=new int[C.Slots], heads;
        readonly Instruction[] queued=new Instruction[C.Slots*C.OrderQueue];
        readonly int n; int used,returned;
        public Entities(int size){n=(size+C.Bucket-1)/C.Bucket;heads=new int[n*n*2];Array.Fill(heads,-1);}
        public int Key(int id)=>id<0?-1:(E[id].Generation<<16)|id;
        public int Resolve(int key){if(key<0)return -1;int id=key&65535;return id<E.Length&&E[id].Alive&&E[id].Generation==(key>>16)?id:-1;}
        public int BucketAt(Vector2 p)=>Mathf.Clamp((int)(p.y/C.Bucket),0,n-1)*n+Mathf.Clamp((int)(p.x/C.Bucket),0,n-1);
        public int GridN=>n;
        public int Head(int cell,int team)=>heads[cell+team*n*n];
        public int Add(Kind k,int t,Vector2 p,bool complete=true){
            bool building=C.Building(k);if(building?Structures[t]>=C.BuildingCap:Units[t]>=C.UnitCap)return -1;
            int id=returned>0?free[--returned]:used++;int gen=E[id].Generation%32766+1;
            E[id]=new Entity{Alive=true,Complete=complete,Kind=k,Team=t,Generation=gen,P=p,Previous=p,Anchor=p,HP=C.S(k).HP,
                Dense=Alive,Spatial=-1,NextLink=-1,PrevLink=-1,Focus=-1,LastHit=-10000,Job=new Instruction(Order.Idle,p),Heading=t==0?42:222};
            Live[Alive++]=id;Count[t,(int)k]++;
            if(building){Structures[t]++;Buildings[BuildingCount++]=id;}else{Units[t]++;Built[t]++;}
            if(k==Kind.Commander)Commanders[t]=id;Relink(id);return id;
        }
        void Unlink(int id){
            ref Entity e=ref E[id];if(e.Spatial<0)return;
            if(e.PrevLink>=0)E[e.PrevLink].NextLink=e.NextLink;else heads[e.Spatial]=e.NextLink;
            if(e.NextLink>=0)E[e.NextLink].PrevLink=e.PrevLink;
        }
        public void Relink(int id){
            ref Entity e=ref E[id];int h=BucketAt(e.P)+e.Team*n*n;if(h==e.Spatial)return;Unlink(id);
            e.Spatial=h;e.PrevLink=-1;e.NextLink=heads[h];if(e.NextLink>=0)E[e.NextLink].PrevLink=id;heads[h]=id;
        }
        public void Remove(int id){
            ref Entity e=ref E[id];if(!e.Alive)return;Unlink(id);e.Alive=false;Live[e.Dense]=Live[--Alive];E[Live[e.Dense]].Dense=e.Dense;
            Count[e.Team,(int)e.Kind]--;if(C.Building(e.Kind)){Structures[e.Team]--;for(int i=0;i<BuildingCount;i++)if(Buildings[i]==id){Buildings[i]=Buildings[--BuildingCount];break;}}
            else {Units[e.Team]--;Lost[e.Team]++;} if(e.Kind==Kind.Commander)Commanders[e.Team]=-1;free[returned++]=id;
        }
        public void Give(int id,Instruction job,bool append=false){
            ref Entity e=ref E[id];if(!e.Alive||C.Building(e.Kind))return;
            if(append&&e.Job.Mode!=Order.Idle&&e.Job.Mode!=Order.Stop){
                if(e.QCount>=C.OrderQueue)return;queued[id*C.OrderQueue+(e.QHead+e.QCount++)%C.OrderQueue]=job;return;}
            e.QCount=e.QHead=0;e.Job=job;e.Focus=-1;e.Anchor=e.P;e.RunRemaining=0;
        }
        public Instruction Queued(int id,int i)=>queued[id*C.OrderQueue+(E[id].QHead+i)%C.OrderQueue];
        public void Next(int id){
            ref Entity e=ref E[id];
            if(e.Job.Mode==Order.Patrol){
                if(e.QCount>0){var prior=e.Job;e.Job=Queued(id,0);e.QHead=(e.QHead+1)%C.OrderQueue;
                    queued[id*C.OrderQueue+(e.QHead+e.QCount-1)%C.OrderQueue]=prior;}
                else{Vector2 old=e.Anchor;e.Anchor=e.Job.Point;e.Job.Point=old;}return;}
            if(e.QCount==0){e.Job=new Instruction(Order.Idle,e.P);e.Anchor=e.P;}
            else{e.Job=Queued(id,0);e.QHead=(e.QHead+1)%C.OrderQueue;e.QCount--;e.Anchor=e.P;}
        }
    }
}
