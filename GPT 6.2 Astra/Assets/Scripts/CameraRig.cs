using UnityEngine;
using UnityEngine.InputSystem;

namespace WarStrategy
{
    public sealed class CameraRig
    {
        public Camera Cam;public World W;public Vector2 Focus;public float Height,TargetHeight,Yaw=0;public bool Free;
        float aHeld,sHeld;Vector2 panVelocity;
        public void SnapFocus(Vector2 p){Focus=p;panVelocity=Vector2.zero;}
        public CameraRig(Camera cam,World world){Cam=cam;W=world;Cam.orthographic=true;Cam.nearClipPlane=.12f;Cam.farClipPlane=48000;
            Focus=world.Map.Starts[0];Height=TargetHeight=C.HomeHeight;Apply();}
        public float Maximum=>W.Map.Size*1.04f*Mathf.Max(1,1/Mathf.Max(.5f,Cam.aspect));
        public void Home(){int id=W.S.Commanders[0];if(id<0)return;SnapFocus(W.S.E[id].P);
            Height=Mathf.Min(Height,C.HomeHeight);TargetHeight=Mathf.Min(TargetHeight,C.HomeHeight);}
        public void Update(float dt,bool blocks,bool pointer,bool commands){
            var k=Keyboard.current;var m=Mouse.current;if(k==null||m==null)return;
            float x=0,z=0;bool shift=k.shiftKey.isPressed;Vector2 pos=m.position.ReadValue();
            if(k.homeKey.wasPressedThisFrame)Home();
            aHeld=k.aKey.isPressed?aHeld+dt:0;sHeld=k.sKey.isPressed?sHeld+dt:0;
            if(k.leftArrowKey.isPressed||k.aKey.isPressed&&(!commands||aHeld>=C.HotkeyTap)&&!k.ctrlKey.isPressed)x--;if(k.rightArrowKey.isPressed||k.dKey.isPressed)x++;
            if(k.upArrowKey.isPressed||k.wKey.isPressed)z++;if(k.downArrowKey.isPressed||k.sKey.isPressed&&(!commands||sHeld>=C.HotkeyTap))z--;
            // The HUD occupies the top and bottom edges. Edge pan still works there while its controls retain their clicks.
            if(pointer&&pos.x>=0&&pos.y>=0&&pos.x<=Screen.width&&pos.y<=Screen.height){
                if(pos.x<C.Edge)x--;if(pos.x>Screen.width-C.Edge)x++;if(pos.y<C.Edge)z--;if(pos.y>Screen.height-C.Edge)z++;}
            Yaw+=((k.eKey.isPressed?1:0)-(k.qKey.isPressed?1:0))*C.TurnRate*dt;
            float rad=Yaw*Mathf.Deg2Rad;Vector2 right=new Vector2(Mathf.Cos(rad),-Mathf.Sin(rad)),forward=new Vector2(Mathf.Sin(rad),Mathf.Cos(rad));
            Vector2 desired=(right*x+forward*z)*Height*C.PanScale*(shift?2:1);
            panVelocity=Vector2.Lerp(panVelocity,desired,1-Mathf.Exp(-C.Visual.PanResponse*dt));Focus+=panVelocity*dt;
            if(!blocks){float wheel=m.scroll.ReadValue().y;if(wheel!=0)TargetHeight*=Mathf.Exp(-Mathf.Sign(wheel)*C.ZoomRate);
                if(m.middleButton.isPressed){Vector2 d=m.delta.ReadValue();Focus-=(right*d.x+forward*d.y)*2*Cam.orthographicSize/Mathf.Max(1,Screen.height);}}
            TargetHeight=Mathf.Clamp(TargetHeight,C.Closest,Maximum);Height=Mathf.Lerp(Height,TargetHeight,1-Mathf.Exp(-C.CameraSmooth*dt));Apply();
        }
        public void Apply(){
            Focus=W.Map.Clamp(Focus);float wide=Mathf.InverseLerp(C.HomeHeight,Maximum,Height);
            if(!Free)Focus=Vector2.Lerp(Focus,Vector2.one*(W.Map.Size*.5f),Mathf.SmoothStep(0,1,Mathf.InverseLerp(.72f,1,wide)));
            float tilt=Mathf.Lerp(C.Art.NearPitch,C.Art.FarPitch,Mathf.Sqrt(wide)),ang=Yaw*Mathf.Deg2Rad;
            Vector3 target=new Vector3(Focus.x,Mathf.Max(0,W.Map.Height(Focus)),Focus.y);
            float back=Height/Mathf.Tan(tilt*Mathf.Deg2Rad);Vector3 at=target+new Vector3(-Mathf.Sin(ang)*back,Height,-Mathf.Cos(ang)*back);
            Vector2 footprint=new Vector2(at.x,at.z);float ground=W.Map.Height(footprint),ceiling=ground+C.Visual.CameraClearance;
            if(Height<45){byte prop=W.Map.Woods[W.Map.Cell(footprint)];if(prop>0)ceiling=Mathf.Max(ceiling,ground+(prop==1?17:11));
                for(int i=0;i<W.S.BuildingCount;i++){ref Entity b=ref W.S.E[W.S.Buildings[i]];float r=C.S(b.Kind).Radius+2;
                    if((footprint-b.P).sqrMagnitude<r*r)ceiling=Mathf.Max(ceiling,W.Map.Height(b.P)+20);}}
            at.y=Mathf.Max(at.y,ceiling);Cam.transform.SetPositionAndRotation(at,Quaternion.LookRotation(target-at));
            Cam.orthographicSize=Height*Mathf.Lerp(C.Art.NearScale,C.Art.FarScale,wide);
        }
        public Vector2 Ground(Vector2 screen){
            Ray ray=Cam.ScreenPointToRay(screen);float t=-ray.origin.y/ray.direction.y;
            for(int i=0;i<6;i++){Vector3 p=ray.GetPoint(t);float h=Mathf.Max(0,W.Map.Height(new Vector2(p.x,p.z)));t=(h-ray.origin.y)/ray.direction.y;}
            Vector3 q=ray.GetPoint(t);return W.Map.Clamp(new Vector2(q.x,q.z));
        }
    }
}
