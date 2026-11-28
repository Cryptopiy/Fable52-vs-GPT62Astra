using System;
using UnityEngine;

namespace WarStrategy
{
    internal sealed class HangarDisplay:IDisposable
    {
        const int MountStart=C.Types*2,WheelKey=C.Types*4,ScaffoldKey=WheelKey+1;
        struct Motion {public int Key;public float Hull,Bearing,Roll,Wheel;}
        readonly Motion[] poses=new Motion[C.Slots];readonly World w;readonly Economy economy;readonly CameraRig rig;readonly OpticalPool fx;
        readonly Mesh[] bodies=new Mesh[C.Types],mounts=new Mesh[C.Types];readonly Mesh wheel,scaffold;readonly DisplayBatches batches;
        public HangarDisplay(World world,Economy econ,CameraRig camera,OpticalPool pool,Material[] sides,Bounds bounds){
            w=world;economy=econ;rig=camera;fx=pool;batches=new DisplayBatches(ScaffoldKey+1);
            for(int k=0;k<C.Types;k++){bodies[k]=Workshop.Body((Kind)k);mounts[k]=Workshop.Mount((Kind)k);for(int t=0;t<2;t++){
                batches.Bind(k+t*C.Types,bodies[k],sides[t],rig.Cam,bounds);batches.Bind(MountStart+k+t*C.Types,mounts[k],sides[t],rig.Cam,bounds);}}
            wheel=Workshop.Wheel();batches.Bind(WheelKey,wheel,sides[0],rig.Cam,bounds);var b=new MeshPen();
            for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2){var p=new Vector3(x,0,z);b.Rod(p,p+Vector3.up*1.5f,.035f,.035f,5,Finish.Stripe);
                for(int j=0;j<3;j++){float y=j*.49f;b.Rod(new Vector3(x,y,z),new Vector3(-x,y+.47f,z),.019f,.019f,4,Finish.Steel);
                    b.Rod(new Vector3(x,y,z),new Vector3(x,y+.47f,-z),.019f,.019f,4,Finish.Steel);}}
            scaffold=b.Finish("Erection gantry");batches.Bind(ScaffoldKey,scaffold,sides[0],rig.Cam,bounds);
        }
        public void Shadows(bool active)=>batches.Shadows(active);
        public void Unit(int id,in Entity e,Vector3 position,float time,float dt,float pixels){
            int k=(int)e.Kind,key=k+e.Team*C.Types;ref Motion pose=ref poses[id];int handle=w.S.Key(id);float hd=e.Heading;
            if(pose.Key!=handle){pose=new Motion{Key=handle,Hull=hd,Bearing=hd};}
            float delta=Mathf.DeltaAngle(pose.Hull,hd);
            pose.Hull=Mathf.MoveTowardsAngle(pose.Hull,hd,C.Visual.HullTurn*dt);ref readonly Spec spec=ref C.S(e.Kind);
            Quaternion yaw=Quaternion.Euler(0,pose.Hull,0),rotation=yaw;float activity=time+id*.83f;
            if(spec.Domain==Domain.Air){pose.Roll=Mathf.Lerp(pose.Roll,Mathf.Clamp(-delta*.85f,-C.Visual.AircraftBank,C.Visual.AircraftBank),Mathf.Clamp01(dt*6));
                rotation=yaw*Quaternion.Euler(0,0,pose.Roll);position.y+=Mathf.Sin(activity*.71f)*.33f;}
            if(spec.Domain==Domain.Naval){position.y+=Mathf.Sin(activity*.88f)*.35f;rotation=yaw*Quaternion.Euler(Mathf.Sin(activity*.73f)*1.8f,0,Mathf.Cos(activity)*2.65f);}
            Vector3 scale=Vector3.one;bool building=C.Building(e.Kind);Site site=building?economy.Sites[id]:null;
            if(building&&!e.Complete&&site!=null){scale.y=.10f+.90f*site.Progress;batches.Add(ScaffoldKey,position,yaw,new Vector3(spec.Radius,spec.Radius*.65f,spec.Radius));}
            batches.Add(key,position,rotation,scale);
            if(building){
                bool working=site!=null&&e.Complete&&(site.Count>0||e.Kind==Kind.Extractor);
                Vector3 pos=WorkshopPosition(e.Kind,spec.Radius,position,yaw,scale.y);
                var spin=working?Quaternion.Euler(0,activity*102,0):yaw;
                if(e.Kind==Kind.Shipyard&&working)pos+=yaw*Vector3.right*(Mathf.Sin(activity)*spec.Radius*.39f);
                batches.Add(MountStart+key,pos,spin,Vector3.one);
                if(working&&pixels>18){float phase=Mathf.Repeat(activity*.58f,1);
                    fx.Puff(Optic.Exhaust,position+yaw*new Vector3(-spec.Radius*.43f+phase,9+phase*5,-spec.Radius*.35f),.7f+phase*1.40f,1.25f,true);}
                if(e.HP<spec.HP*C.Visual.MediumHP){float life=Mathf.Repeat(activity*.52f,1);
                    var roof=position+new Vector3(spec.Radius*.16f,6,0);fx.Puff(Optic.Smoke,roof+new Vector3(life*2,life*8,0),2+life*2,1.35f,true);
                    if(e.HP<spec.HP*C.Visual.LowHP)fx.Puff(Optic.Fire,roof,2.4f+Mathf.Sin(activity*6)*.55f,1.65f,true);}
                return;
            }
            if(mounts[k]){int target=w.S.Resolve(e.Focus);float heading=hd;if(target>=0){Vector2 to=w.S.E[target].P-e.P;heading=Mathf.Atan2(to.x,to.y)*Mathf.Rad2Deg;}
                pose.Bearing=Mathf.MoveTowardsAngle(pose.Bearing,heading,dt*C.Visual.TurretSpeed);
                float z=spec.Domain==Domain.Naval?(e.Kind==Kind.Battleship?9.4f:e.Kind==Kind.Cruiser?7.3f:5.9f):0;
                batches.Add(MountStart+key,position+rotation*new Vector3(0,Workshop.MountY(e.Kind),z),Quaternion.Euler(0,pose.Bearing,0),Vector3.one);}
            if(Workshop.IsWheeled(e.Kind)&&pixels>(ExpeditionLook.High?C.Visual.HighWheelPixels:C.Visual.FastWheelPixels)){
                int n=Workshop.Axles(e.Kind);float width=Workshop.Width(e.Kind),len=Workshop.Length(e.Kind),rad=e.Kind==Kind.Scout?.73f:e.Kind==Kind.APC?.94f:.71f;
                if(e.Moving)pose.Wheel=Mathf.Repeat(pose.Wheel+dt*spec.Speed*Mathf.Rad2Deg/rad,360);
                Quaternion turn=yaw*Quaternion.Euler(pose.Wheel,0,0);
                for(int side=-1;side<=1;side+=2)for(int i=0;i<n;i++){Vector3 offset=new Vector3(side*width*.456f,rad,(i/(n-1f)-.5f)*len*.73f);
                    batches.Add(WheelKey,position+yaw*offset,turn,Vector3.one*rad);}}
        }
        static Vector3 WorkshopPosition(Kind k,float r,Vector3 p,Quaternion q,float heightScale){var n=Architecture.Mechanism(k,r);n.y*=heightScale;return p+q*n;}
        public int Submit()=>batches.Finish();
        public void Dispose(){batches.Dispose();foreach(var b in bodies)UnityEngine.Object.Destroy(b);foreach(var m in mounts)if(m)UnityEngine.Object.Destroy(m);UnityEngine.Object.Destroy(wheel);UnityEngine.Object.Destroy(scaffold);}
    }
}
