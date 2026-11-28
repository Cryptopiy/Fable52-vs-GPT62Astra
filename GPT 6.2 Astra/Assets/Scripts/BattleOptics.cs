using System;
using UnityEngine;

namespace WarStrategy
{
    internal sealed class BattleOptics:IDisposable
    {
        struct Mark {public Vector2 P;public float Time,Size;}
        readonly Mark[] scorch=new Mark[C.Visual.Scorches];int markCount,write;
        readonly World w;readonly CameraRig rig;readonly OpticalPool pool;
        public BattleOptics(World world,CameraRig camera,OpticalPool fx){w=world;rig=camera;pool=fx;w.Guns.VisualImpact+=Impact;}
        void Impact(Burst b){if(!b.Wreck||C.S(b.Kind).Domain==Domain.Naval||w.Map.Height(b.P)<0)return;
            scorch[write]=new Mark{P=b.P,Time=w.Time,Size=C.S(b.Kind).Radius*1.7f};write=(write+1)%scorch.Length;markCount=Math.Min(scorch.Length,markCount+1);}
        static Vector3 At(Vector2 p,float y)=>new Vector3(p.x,y,p.y);
        bool Visible(Vector2 p,float clip)=>Mathf.Abs(p.x-rig.Focus.x)<clip&&Mathf.Abs(p.y-rig.Focus.y)<clip&&w.Fog.Display(p);
        static Vector3 Point(in Shot s,float t,Weapon weapon){
            Vector2 p=Vector2.Lerp(s.A,s.B,t);float y=Mathf.Lerp(s.FromH,s.ToH,t);
            if(s.Kind==Kind.Artillery)y+=Mathf.Sin(t*Mathf.PI)*45;
            else if(weapon==Weapon.Bomb)y=Mathf.Lerp(s.FromH,s.ToH,t*t);return At(p,y);}
        public void Draw(float clip){
            bool close=rig.Height<C.Visual.CloseFX;int stride=Math.Max(1,(w.Guns.ShotCount+w.Guns.BurstCount)/Math.Max(1,ExpeditionLook.FxLimit/(close?5:2)));
            for(int i=0;i<w.Guns.ShotCount;i+=stride){ref Shot s=ref w.Guns.Shots[i];float t=Mathf.Clamp01(1-s.Remaining/s.Duration);int target=w.S.Resolve(s.Target);
                Weapon kind=target>=0?C.WeaponFor(s.Kind,w.S.E[target].Kind):C.S(s.Kind).Weapon;Vector3 p=Point(s,t,kind);if(!Visible(new Vector2(p.x,p.z),clip))continue;
                if(!close){pool.Puff(Optic.Flash,p,Mathf.Max(1.1f,rig.Cam.orthographicSize/550));continue;}
                bool missile=kind==Weapon.Missile||kind==Weapon.AntiAir,light=kind==Weapon.SmallArms;
                Vector3 back=Point(s,Mathf.Max(0,t-(light?.075f:missile?.20f:.12f)),kind);
                if(t<.37f){Vector3 muzzle=Point(s,0,kind);Vector3 dir=(Point(s,.12f,kind)-muzzle).normalized;muzzle+=dir*C.S(s.Kind).Radius*.75f;
                    pool.Puff(Optic.Flash,muzzle,light?.84f:2.1f);pool.Trail(Optic.Tracer,muzzle,muzzle+dir*(light?2:4),light?.13f:.41f);}
                if(kind==Weapon.Bomb){pool.Puff(Optic.Smoke,p,.58f,1.45f);pool.Trail(Optic.Tracer,back,p,.15f);}
                else {pool.Trail(Optic.Tracer,back,p,light?.115f:missile?.25f:.33f);
                    if(missile||s.Kind==Kind.Artillery){for(int j=1;j<=3;j++){float phase=Mathf.Max(0,t-j*.055f);pool.Puff(Optic.Exhaust,Point(s,phase,kind),.40f+j*.29f);}}
                    if(!light)pool.Puff(Optic.Spark,p,.72f);}
            }
            for(int i=0;i<w.Guns.BurstCount;i+=stride){ref Burst b=ref w.Guns.Bursts[i];if(!Visible(b.P,clip))continue;
                float h=w.Map.Height(b.P),ground=Mathf.Max(0,h),fraction=b.Age/b.Life;
                Vector3 p=At(b.P,b.Wreck?ground:Mathf.Max(ground,b.Altitude));float r=b.Wreck?C.S(b.Kind).Radius:2.6f;
                if(!close){pool.Puff(Optic.Flash,p,r*(1-fraction*.65f));continue;}
                if(b.Wreck){
                    bool falling=C.S(b.Kind).Domain==Domain.Air;float hit=falling?.31f:0;if(falling&&fraction<hit){pool.Puff(Optic.Smoke,p+Vector3.up*C.Cruise*(1-fraction/hit),r*.60f);continue;}
                    float age=(fraction-hit)/(1-hit);if(age<.23f){pool.Puff(Optic.Fire,p+Vector3.up*r*.86f,r*(1.05f+age*2.7f));pool.Puff(Optic.Flash,p+Vector3.up*r*1.28f,r*(1.0f-age*3));
                        pool.Ground(Optic.Shock,p,0,r*(.8f+7*age),r*(.8f+7*age));
                        for(int j=0;j<5;j++){Vector2 v=C.Disc(j+1,r*.47f);Vector3 d=new Vector3(v.x,Mathf.Sin(age*9+j)*r*.53f+1,v.y);pool.Trail(Optic.Tracer,p+d*(1+age*10),p+d*(1.3f+age*10),.12f);}}
                    for(int j=0;j<3;j++){float life=Mathf.Repeat(age*2.9f+j*.333f,1);float strength=1-Mathf.SmoothStep(.62f,1,age);
                        pool.Puff(h<0?Optic.Splash:Optic.Smoke,p+new Vector3(life*r*.66f,life*r*2.65f+r*.29f,life*r*.36f),r*(.34f+life*.73f)*Mathf.Max(.03f,strength));}
                    if(h>=0&&age<.76f)pool.Puff(Optic.Fire,p+Vector3.up*r*.68f,r*.46f*(1-age),1.5f);
                }else if(h<0&&p.y<5){pool.Puff(Optic.Splash,p+Vector3.up*(.4f+fraction*3),r*(.47f+fraction*.64f),1.65f);
                    pool.Ground(Optic.Shock,p,0,r*(.4f+fraction*1.3f),r*(.4f+fraction*1.3f));}
                else if(b.Metal){pool.Puff(Optic.Spark,p,r*(1-fraction)*1.36f);pool.Trail(Optic.Tracer,p,p+new Vector3(2.1f,2.7f,-.7f)*(1-fraction),.16f);}
                else if(p.y>ground+7){pool.Puff(Optic.Smoke,p,r*(.6f+fraction));pool.Puff(Optic.Flash,p,r*(1-fraction));}
                else{pool.Puff(Optic.Dust,p+Vector3.up*fraction*1.9f,r*(.52f+fraction),.76f);pool.Puff(Optic.Flash,p,r*.67f*(1-fraction));}
            }
            if(close)for(int i=0;i<markCount;i++){var m=scorch[i];float f=1-(w.Time-m.Time)/C.Visual.DecalLife;if(f<=0||!Visible(m.P,clip))continue;
                pool.Ground(Optic.Scorch,At(m.P,0),i*71,m.Size*Mathf.Min(1,f*3),m.Size*.76f*Mathf.Min(1,f*3));}
        }
        public void Dispose(){w.Guns.VisualImpact-=Impact;}
    }
}
