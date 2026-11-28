using UnityEngine;

namespace WarStrategy
{
    public struct Contact { public int Key;public Kind Kind;public Vector2 P;public float Seen; }
    public sealed class Intelligence
    {
        readonly World w;readonly Entities s;readonly Contact[] known=new Contact[C.Slots];readonly bool[] recorded=new bool[C.Slots];
        readonly int[] strategic=new int[C.Slots], strategicIndex=new int[C.Slots], defenders;
        readonly float[] confidence=new float[C.Slots];
        int strategicCount;
        public readonly float[] Counts=new float[C.Types];
        public readonly int[] Fields;public readonly bool[] Extracted;public Vector2 Target;public bool HasTarget;
        int cursor,ageCursor;public int Ground,Air,Sea;public Vector2 SeaPosition;public float SeaSeen=-1000;
        public Intelligence(World world){w=world;s=w.S;Fields=new int[w.Map.Fields.Length];Extracted=new bool[Fields.Length];System.Array.Fill(Fields,-2);defenders=new int[s.GridN*s.GridN];}
        public void Sense(){
            // Only the visibility predicate sees an unobserved entity's position. Identity and stats enter memory after that gate.
            int n=Mathf.Min(C.AIObserve,s.Alive);
            for(int i=0;i<n;i++){if(cursor>=s.Alive)cursor=0;int id=s.Live[cursor++];ref Entity e=ref s.E[id];
                if(e.Team!=0||!w.Fog.Visible(1,e.P))continue;
                if(recorded[id]&&(known[id].Key!=s.Key(id)||known[id].Kind!=e.Kind))Forget(id);
                if(!recorded[id]){recorded[id]=true;
                    if(C.Building(e.Kind)||e.Kind==Kind.Commander){strategicIndex[id]=strategicCount;strategic[strategicCount++]=id;}}
                else if(C.S(known[id].Kind).Mask!=0)defenders[s.BucketAt(known[id].P)]--;
                if(C.S(e.Kind).Mask!=0)defenders[s.BucketAt(e.P)]++;
                Counts[(int)e.Kind]+=1-confidence[id];confidence[id]=1;
                known[id]=new Contact{Key=s.Key(id),Kind=e.Kind,P=e.P,Seen=w.Time};
                if(C.S(e.Kind).Domain==Domain.Naval){SeaPosition=e.P;SeaSeen=w.Time;}
            }
            // Decay memory in slices. Confirm an empty structure location only under current friendly vision.
            for(int i=0;i<C.AIObserve*2;i++){if(ageCursor>=known.Length)ageCursor=0;int id=ageCursor++;if(!recorded[id])continue;
                Contact c=known[id];float age=w.Time-c.Seen;
                if((!C.Building(c.Kind)&&age>C.MemorySeconds)||(C.Building(c.Kind)&&w.Fog.Visible(1,c.P)&&s.Resolve(c.Key)<0)){Forget(id);continue;}
                if(!C.Building(c.Kind)){float weight=Mathf.Clamp01((C.MemorySeconds-age)/(C.MemorySeconds*C.Doctrine.IntelDecay));
                    Counts[(int)c.Kind]+=weight-confidence[id];confidence[id]=weight;}}
            for(int i=0;i<Fields.Length;i++)if(w.Fog.Visible(1,w.Map.Fields[i].P)){Fields[i]=w.Map.Fields[i].Owner;Extracted[i]=w.Map.Fields[i].Extractor>=0;}
            Ground=Air=Sea=0;for(int k=0;k<C.FirstBuilding;k++){
                int count=Mathf.RoundToInt(Counts[k]);switch(C.S((Kind)k).Domain){case Domain.Air:Air+=count;break;case Domain.Naval:Sea+=count;break;default:Ground+=count;break;}}
        }
        void Forget(int id){Kind k=known[id].Kind;Counts[(int)k]-=confidence[id];confidence[id]=0;recorded[id]=false;
            if(C.S(k).Mask!=0)defenders[s.BucketAt(known[id].P)]--;
            if(C.Building(k)||k==Kind.Commander){int i=strategicIndex[id];strategic[i]=strategic[--strategicCount];strategicIndex[strategic[i]]=i;}}
        public bool Known(int id)=>recorded[id];
        public void ChooseTarget(float strength){
            float best=float.MinValue;HasTarget=false;
            // Strategic targets are rare. Snapshot only structures and the commander through stored contacts.
            for(int i=0;i<strategicCount;i++){
                Contact c=known[strategic[i]];int local=defenders[s.BucketAt(c.P)];
                float value=(c.Kind==Kind.Commander?(strength>=C.WaveMin*C.Doctrine.KillStrength?C.Doctrine.TargetCommander:C.Doctrine.TargetWeakCommander):c.Kind==Kind.Extractor?C.Doctrine.TargetExtractor:C.Doctrine.TargetFactory)-local*C.Doctrine.DefenderPenalty-Vector2.Distance(w.Map.Starts[1],c.P)/1000;
                if(value>best){best=value;Target=c.P;HasTarget=true;}
            }
        }
        public bool Dangerous(Vector2 p){
            return defenders[s.BucketAt(p)]>0;
        }
    }
}
