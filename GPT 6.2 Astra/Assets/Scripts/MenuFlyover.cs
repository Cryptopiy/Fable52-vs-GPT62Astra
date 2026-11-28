using System;
using UnityEngine;

namespace WarStrategy
{
    internal sealed class MenuFlyover:IDisposable
    {
        readonly World w;readonly CameraRig rig;readonly BattleRenderer display;readonly Vector2 coast;float age;
        public MenuFlyover(Camera cam){
            var m=new BattleMap(C.Large,C.LargeSeed);w=new World(m,false){Judge=false};w.Fog.Reveal=true;var econ=new Economy(w);
            rig=new CameraRig(cam,w);var select=new Selection(w,rig,econ);float z=m.Size*.41f;coast=new Vector2(m.Bank(0,z),z);
            econ.DebugBuilding(Kind.GroundFactory,0,coast+new Vector2(46,58));econ.DebugBuilding(Kind.Storage,0,coast+new Vector2(70,37));
            int robot=w.Spawn(Kind.Commander,0,coast+new Vector2(20,20));w.S.E[robot].Heading=-32;
            for(int j=0;j<8;j++){int id=w.Spawn(j%3==0?Kind.Artillery:Kind.Tank,0,coast+new Vector2(16+j%3*9,38+j/3*11));w.S.E[id].Heading=-18;}
            for(int j=0;j<3;j++){int id=w.Spawn(j==0?Kind.Battleship:j==1?Kind.Destroyer:Kind.Cruiser,0,coast+new Vector2(-23-j*20,14+j*37));w.S.E[id].Heading=18+j*7;w.S.E[id].Moving=true;}
            display=new BattleRenderer(w,rig,select,econ);
        }
        public void Draw(ExpeditionLook look,float dt,bool fixedShot){
            age+=dt;float t=fixedShot?4:age;rig.Height=rig.TargetHeight=65;rig.Focus=coast;var cam=rig.Cam;cam.orthographic=false;cam.fieldOfView=46;cam.orthographicSize=84;
            Vector2 at=coast+new Vector2(-80+Mathf.Sin(t*.055f)*14,-82+Mathf.Sin(t*.039f)*11);
            Vector3 eye=new Vector3(at.x,25+Mathf.Sin(t*.046f)*2,at.y),target=new Vector3(coast.x+12,6.2f,coast.y+38);
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));look.Frame(65,t);display.UpdateFogTexture();display.Draw(1,true,t);
        }
        public void Dispose(){display.Dispose();rig.Cam.orthographic=true;}
    }
}
