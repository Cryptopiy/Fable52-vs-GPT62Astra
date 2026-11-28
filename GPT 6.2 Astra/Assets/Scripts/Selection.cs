using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WarStrategy
{
    public sealed class Selection
    {
        readonly World w;readonly Entities s;readonly CameraRig rig;readonly Economy economy;
        public readonly bool[] Chosen=new bool[C.Slots];public readonly int[] Ids=new int[C.Slots];
        readonly int[] indices=new int[C.Slots];readonly int[][] groups=new int[9][];readonly int[] lengths=new int[9];
        public readonly int[] Kinds=new int[C.Types];public int Count;public bool Dragging,HasOrder;public Vector2 Origin,Pointer;
        public int Version {get;private set;}
        int inspected=-1;
        readonly int[] regions=new int[32];readonly Domain[] domains=new Domain[32];readonly Vector2[] accessible=new Vector2[32];
        public int Inspected {get{int id=s.Resolve(inspected);return id>=0&&w.Fog.Display(s.E[id].P)?id:-1;}}
        public Order Mode;public int Build=-1,Spawn=-1;public int SpawnTeam,SpawnCount=1;
        float lastClick,lastGroupTime,aDown,sDown;int lastGroup=-1,lastKind=-1;
        public Action<Kind,int,Vector2,int> SpawnAt; public bool Blocked;
        readonly float[] distances=new float[C.Slots];readonly int[] sorted=new int[C.Slots];
        public Selection(World world,CameraRig camera,Economy econ){w=world;s=w.S;rig=camera;economy=econ;
            for(int i=0;i<groups.Length;i++)groups[i]=new int[C.UnitCap+C.BuildingCap];w.Removing+=Remove;}
        public void Clear(){Version++;inspected=-1;for(int i=0;i<Count;i++)Chosen[Ids[i]]=false;Count=0;Array.Clear(Kinds,0,Kinds.Length);}
        public void Add(int id){if(id<0||Chosen[id]||s.E[id].Team!=0)return;Version++;Chosen[id]=true;indices[id]=Count;Ids[Count++]=id;Kinds[(int)s.E[id].Kind]++;}
        public void Remove(int id){if(!Chosen[id])return;Version++;Chosen[id]=false;int i=indices[id];Ids[i]=Ids[--Count];indices[Ids[i]]=i;Kinds[(int)s.E[id].Kind]--;}
        void Toggle(int id,bool shift){if(shift&&Chosen[id])Remove(id);else Add(id);}
        public void AllCombat(){Clear();for(int i=0;i<s.Alive;i++){int id=s.Live[i];Kind k=s.E[id].Kind;if(s.E[id].Team==0&&!C.Building(k)&&k!=Kind.Commander&&C.S(k).Mask!=0)Add(id);}}
        public void Box(Rect rect,bool shift,int type=-1){
            if(!shift)Clear();
            // Cache the view projection once. The native WorldToScreenPoint transition is costly for large selections.
            Matrix4x4 vp=rig.Cam.projectionMatrix*rig.Cam.worldToCameraMatrix;float sx=Screen.width*.5f,sy=Screen.height*.5f;
            for(int i=0;i<s.Alive;i++){int id=s.Live[i];ref Entity e=ref s.E[id];
                if(e.Team!=0||C.Building(e.Kind)||(type>=0&&(int)e.Kind!=type))continue;
                Vector3 v=vp.MultiplyPoint(new Vector3(e.P.x,w.Altitude(e),e.P.y));
                if(rect.Contains(new Vector2((1+v.x)*sx,(1+v.y)*sy)))Toggle(id,shift);}
        }
        public int Pick(Vector2 screen,int faction=-1){
            Vector2 ground=rig.Ground(screen);float rad=Mathf.Max(35,rig.Cam.orthographicSize*32/Screen.height+C.Cruise*2);
            int n=s.GridN,lo=s.BucketAt(ground-Vector2.one*rad),hi=s.BucketAt(ground+Vector2.one*rad),best=-1;float score=float.MaxValue;
            for(int t=0;t<2;t++){if(faction>=0&&t!=faction)continue;
                for(int z=lo/n;z<=hi/n;z++)for(int x=lo%n;x<=hi%n;x++)
                    for(int id=s.Head(z*n+x,t);id>=0;id=s.E[id].NextLink){ref Entity e=ref s.E[id];
                        if(t==1&&!w.Fog.Display(e.P))continue;Vector3 q=rig.Cam.WorldToScreenPoint(new Vector3(e.P.x,w.Altitude(e)+C.S(e.Kind).Radius*.35f,e.P.y));
                        float d=Vector2.Distance(screen,new Vector2(q.x,q.y));float hit=Mathf.Max(9,C.S(e.Kind).Radius*Screen.height/(2*rig.Cam.orthographicSize));
                        if(q.z>0&&d<=hit&&d<score){best=id;score=d;}}
            }return best;
        }
        public void Group(int g,bool assign,float time){
            if(assign){lengths[g]=Count;for(int i=0;i<Count;i++)groups[g][i]=s.Key(Ids[i]);return;}
            Clear();Vector2 centre=default;for(int i=0;i<lengths[g];i++){int id=s.Resolve(groups[g][i]);if(id<0)continue;Add(id);centre+=s.E[id].P;}
            if(Count>0&&lastGroup==g&&time-lastGroupTime<C.DoubleClick)rig.Focus=centre/Count;lastGroup=g;lastGroupTime=time;
        }
        public void Issue(Order mode,Vector2 point,int target=-1,bool append=false){
            Version++;
            bool shore=false;int destination=w.Map.Cell(point);
            int count=0;for(int i=0;i<Count;i++){int id=Ids[i];if(C.Building(s.E[id].Kind))continue;
                if(C.S(s.E[id].Kind).Domain==Domain.Naval&&(!w.Map.Pass(destination,Domain.Naval)||w.Map.Component[1][destination]!=w.Map.Component[1][w.Map.Cell(s.E[id].P)]))shore=true;
                sorted[count]=id;distances[count++]=(s.E[id].P-point).sqrMagnitude;}
            if(count>1)Array.Sort(distances,sorted,0,count);
            int cached=0;
            for(int i=0;i<count;i++){int id=sorted[i];var cmd=new Instruction(mode,point,s.Key(target));
                if(mode!=Order.Hold&&mode!=Order.Stop&&mode!=Order.Attack&&count>1)cmd.Offset=C.Disc(i,C.FormationGap*C.Movement.FormationDensity);
                Domain d=C.S(s.E[id].Kind).Domain;
                if(d!=Domain.Air&&target<0&&mode!=Order.Stop&&mode!=Order.Hold){
                    int[] components=w.Map.Component[d==Domain.Naval?1:0];int region=components[w.Map.Cell(s.E[id].P)];
                    if(!w.Map.Pass(destination,d)||components[destination]!=region){
                        int j=0;while(j<cached&&(regions[j]!=region||domains[j]!=d))j++;
                        if(j==cached&&cached<regions.Length){int near=w.Map.Nearest(point,d,region);
                            regions[j]=region;domains[j]=d;accessible[j]=near<0?s.E[id].P:w.Map.Center(near);cached++;}
                        if(j<cached)cmd.Point=accessible[j];}
                    Vector2 slot=w.Map.Clamp(cmd.Point+cmd.Offset);int cell=w.Map.Cell(slot);
                    if(!w.Map.Pass(cell,d)||components[cell]!=region){int near=w.Map.Nearest(slot,d,region);
                        if(near>=0)cmd.Offset=w.Map.Center(near)-cmd.Point;}}
                if(mode==Order.Hold||mode==Order.Stop)cmd.Point=s.E[id].P;s.Give(id,cmd,append);}
            if(shore&&mode!=Order.Hold&&mode!=Order.Stop)w.Tell("Ship destination unreachable · routing to the nearest connected water");
        }
        public void Arm(Order o){Build=Spawn=-1;Mode=o;HasOrder=o!=Order.Stop&&o!=Order.Hold;
            if(!HasOrder)Issue(o,default); }
        public bool Cancel(){bool had=HasOrder||Build>=0||Spawn>=0||Dragging;Build=Spawn=-1;HasOrder=Dragging=false;return had;}
        public void Handle(bool over,bool textFocus){
            var k=Keyboard.current;var m=Mouse.current;if(k==null||m==null)return;
            Pointer=m.position.ReadValue();bool shift=k.shiftKey.isPressed,ctrl=k.ctrlKey.isPressed;
            if(!textFocus){if(ctrl&&k.aKey.wasPressedThisFrame)AllCombat();
                else if(Count>0){if(k.mKey.wasPressedThisFrame)Arm(Order.Move);if(k.aKey.wasPressedThisFrame)aDown=Time.unscaledTime;
                    if(k.aKey.wasReleasedThisFrame&&!ctrl&&Time.unscaledTime-aDown<C.HotkeyTap)Arm(Order.AttackMove);
                    if(k.sKey.wasPressedThisFrame)sDown=Time.unscaledTime;if(k.sKey.wasReleasedThisFrame&&Time.unscaledTime-sDown<C.HotkeyTap)Arm(Order.Stop);if(k.gKey.wasPressedThisFrame)Arm(Order.Guard);
                    if(k.pKey.wasPressedThisFrame)Arm(Order.Patrol);if(k.hKey.wasPressedThisFrame)Arm(Order.Hold);}
                for(int i=0;i<9;i++)if(k[(Key)((int)Key.Digit1+i)].wasPressedThisFrame)Group(i,ctrl,Time.unscaledTime);}
            if(over&&!Dragging)return;
            if(m.rightButton.wasPressedThisFrame){if(Cancel())return;int id=Pick(Pointer);Vector2 p=rig.Ground(Pointer);
                if(Count==1&&C.Factory(s.E[Ids[0]].Kind)){economy.Sites[Ids[0]].Rally=p;w.Tell("Rally point set");return;}
                if(id>=0&&s.E[id].Team==1)Issue(Order.Attack,s.E[id].P,id,shift);
                else if(id>=0)Issue(Order.Guard,s.E[id].P,id,shift);else Issue(Order.Move,p,-1,shift);return;}
            if(m.leftButton.wasPressedThisFrame&&!over){
                Vector2 p=rig.Ground(Pointer);
                if(Spawn>=0){SpawnAt?.Invoke((Kind)Spawn,SpawnTeam,p,SpawnCount);return;}
                if(Build>=0){if(economy.Request((Kind)Build,0,p))Build=-1;return;}
                if(HasOrder){int target=Pick(Pointer);if(Mode==Order.Guard&&target>=0&&s.E[target].Team!=0)target=-1;
                    Issue(Mode,p,target,shift);HasOrder=false;return;}Origin=Pointer;Dragging=true;
            }
            if(Dragging&&m.leftButton.wasReleasedThisFrame){Dragging=false;if(over)return;
                if((Pointer-Origin).sqrMagnitude>25){Box(Rect.MinMaxRect(Mathf.Min(Origin.x,Pointer.x),Mathf.Min(Origin.y,Pointer.y),Mathf.Max(Origin.x,Pointer.x),Mathf.Max(Origin.y,Pointer.y)),shift);return;}
                int id=Pick(Pointer,0);if(!shift)Clear();if(id<0){if(!shift){int enemy=Pick(Pointer,1);if(enemy>=0)inspected=s.Key(enemy);}return;}
                int kind=(int)s.E[id].Kind;
                if(lastKind==kind&&Time.unscaledTime-lastClick<C.DoubleClick&&!C.Building(s.E[id].Kind))Box(new Rect(0,0,Screen.width,Screen.height),shift,kind);
                else Toggle(id,shift);lastClick=Time.unscaledTime;lastKind=kind;
            }
        }
    }
}
