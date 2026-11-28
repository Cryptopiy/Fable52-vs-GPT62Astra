using System;
using UnityEngine;

namespace WarStrategy
{
    public static class SystemChecks
    {
        public static void Require(bool ok,string name){if(!ok)throw new InvalidOperationException(name);}
        public static void EconomyAndFog(Action<bool,string> report)
        {
            var m=new BattleMap(C.Small,C.SmallSeed);var w=new World(m);var e=new Economy(w);
            int robot=w.S.Commanders[0];var p=m.Fields[0].P;
            report(w.Fog.Visible(0,m.Starts[0])&&!w.Fog.Visible(0,m.Starts[1]),"W-16/17 start vision");
            int scout=w.Spawn(Kind.Scout,0,p);w.Fog.Observe(scout,w.S.E[scout]);
            int contest=w.Spawn(Kind.Scout,1,p);for(int i=0;i<45;i++)e.Step(true);
            bool neutral=m.Fields[0].Owner<0;w.Judge=false;w.Kill(contest,false);
            for(int i=0;i<39;i++)e.Step(true);bool early=m.Fields[0].Owner<0;e.Step(true);
            report(neutral&&early&&m.Fields[0].Owner==0,"W-40 contested and four-second capture");
            bool bad=!e.CanPlace(Kind.Extractor,1,p,false,out _,out _)&&!e.CanPlace(Kind.GroundFactory,0,p,false,out _,out _);
            w.S.E[robot].P=p+Vector2.right*32;w.S.Relink(robot);
            bool placed=e.Request(Kind.Extractor,0,p);for(int i=0;i<96;i++)e.Step(true);
            float bank=e.Bank[0];for(int i=0;i<20;i++)e.Step(true);
            report(placed&&e.Income[0]==C.Income&&Mathf.Abs(e.Bank[0]-bank-C.Income*2)<.2f,$"W-41 extractor income · placed={placed} rate={e.Income[0]} change={e.Bank[0]-bank:F2} owner={m.Fields[0].Owner} message={w.Message}");
            report(bad&&!e.CanPlace(Kind.Storage,0,p,false,out _,out _),"W-37 ownership, deposit and overlap validation");
            bool site=e.FindSite(Kind.GroundFactory,0,m.Starts[0],false,out var fp);
            int f=site?e.DebugBuilding(Kind.GroundFactory,0,fp):-1;bool queue=f>=0;
            if(queue){for(int j=0;j<C.FactoryQueue;j++)queue&=e.Enqueue(f,Kind.Infantry);queue&=!e.Enqueue(f,Kind.Infantry);
                for(int j=0;j<2;j++)e.Step(true);float before=e.Bank[0];e.Cancel(f,0);
                queue&=Mathf.Abs(e.Bank[0]-before-C.S(Kind.Infantry).Cost)<.1f;
                for(int j=0;j<56;j++)e.Step(true);queue&=w.S.Count[0,(int)Kind.Infantry]>0&&e.Sites[f].Count==18;}
            report(queue,"W-38/42 paid production, queue cap, refund, delivery");
            int storage=e.DebugBuilding(Kind.Storage,0,m.Starts[0]+Vector2.right*85);bool capacity=storage>=0&&e.Capacity[0]==C.BaseCapacity+C.StorageCapacity;
            e.Credit(0,20000);if(storage>=0)w.Kill(storage);report(capacity&&e.Bank[0]==C.BaseCapacity,"W-43 storage destruction and bank clamp");
            var far=m.Starts[1];w.S.E[scout].P=far;w.Fog.Observe(scout,w.S.E[scout]);w.S.E[scout].P=p;w.Fog.Observe(scout,w.S.E[scout]);
            report(!w.Fog.Visible(0,far)&&w.Fog.Explored(0,far),"W-16 sight withdrawal preserves exploration");
        }
    }
}
