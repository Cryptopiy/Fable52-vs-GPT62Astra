using UnityEngine;

namespace WarStrategy
{
    public enum Kind { Commander, Tank, Artillery, APC, Infantry, AA, Scout, Fighter, Bomber, Recon, Cruiser, Destroyer, Battleship, GroundFactory, AirFactory, Shipyard, Storage, Extractor }
    public enum Domain { Ground=1, Naval=2, Air=4 }
    public enum Armor { Heavy, Light, Infantry, Aircraft, Hull, Structure }
    public enum Weapon { Kinetic, SmallArms, Explosive, AntiAir, NavalGun, Missile, Bomb }
    public enum Order { Idle, Move, AttackMove, Attack, Guard, Patrol, Hold, Stop }
    public readonly struct Spec
    {
        public readonly string Name;
        public readonly Domain Domain;
        public readonly int Mask, HP, Cost;
        public readonly Armor Armor;
        public readonly Weapon Weapon;
        public readonly float Damage, Range, Minimum, Reload, Speed, Vision, Seconds, Radius, Splash;
        public Spec(string name, Domain domain, int mask, Armor armor, Weapon weapon, int hp, float damage, float range,
            float reload, float speed, float vision, int cost, float seconds, float radius, float splash=0, float minimum=0)
        { Name=name; Domain=domain; Mask=mask; Armor=armor; Weapon=weapon; HP=hp; Damage=damage; Range=range;
          Reload=reload; Speed=speed; Vision=vision; Cost=cost; Seconds=seconds; Radius=radius; Splash=splash; Minimum=minimum; }
    }
    public static class C
    {
        public const int Small=5000, Large=10000, SmallSeed=5005, LargeSeed=1010, AISeed=12345;
        public const int UnitCap=25000, BuildingCap=60, FactoryQueue=20, OrderQueue=24, PanelMax=10000;
        public const int Slots=(UnitCap+BuildingCap)*2, Types=18, FirstBuilding=13, Effects=1500, FlightSlots=24000;
        public const int StartingBank=3000, BaseCapacity=5000, StorageCapacity=5000, Income=24, Grant=10000;
        public const int NavCell=20, FogCell=10, Bucket=72, FlowSlots=28, PathBudget=6500, NavChunk=25;
        public const int SmallTrees=3000, SmallRocks=600, SmallFields=14, LargeFields=40, ForestSize=34;
        public const float Slope=35, CaptureRange=40, CaptureTime=4, BuildReach=80, BuildingSlope=23, FieldClearance=46;
        public const float Tick=.1f, Cruise=32, Acquisition=1.35f, Arrival=1.7f, FormationGap=9, Avoidance=.55f;
        public const int MaxTicks=12, TargetCandidates=90, SeekPhases=5, LocalSamples=9, SpawnBudget=240;
        public const float StatsPeriod=.25f, FogBudgetMs=1.5f, FogUpload=.14f, FogRefresh=.22f, AIPeriod=1, AISensePeriod=.6f;
        public const float MemorySeconds=150, FirstWaveEarliest=600, WaveInterval=85, RetreatHealth=.34f, ThreatMemory=16;
        public const float SimBudgetMs=6, HotkeyTap=.18f, FirstEconomy=.7f, FirstSense=.5f, FirstArmy=1.4f;
        public const int SimBatch=48;
        public const int RouteChunk=2048;public const float RouteBudgetMs=.75f,RouteRefresh=.4f;
        public const int AIObserve=1000, AIOrders=48, WaveMin=9, AAResponse=12;
        public const int SquadSize=16, LossesToRetreat=3;
        public const float RegroupTime=24, ScoutDetour=190;
        public const float Closest=5.5f, HomeHeight=188, ShadowDistance=160, BarHeight=270, FarDots=3.8f, TurnRate=70;
        public const float PanScale=.92f, ZoomRate=.20f, CameraSmooth=11, Edge=7, DoubleClick=.32f;
        public const float ImpactLife=.32f, WreckLife=4, ShellSpeed=165, ArtilleryFlight=2, BomberRun=76, BombRelease=18, CruiserAA=185;
        public const float BomberSearch=155, BonusThreshold=1.3f, ShellMinFlight=.12f, ShellMaxFlight=1.4f, SplashFalloff=.8f;
        public const float TargetLeash=1.25f, ReturnFireWindow=1, ArtilleryBackoff=12, IdleRadius=2;
        public const int ThreatPriority=4, BonusPriority=2, SpecialistPriority=16, ClusterCountCap=16;
        public const int SiteCandidates=135; public const float SiteSpacing=10, RobotClearance=23, DepositMargin=10, BuildApproach=18;
        public const int PerfSamples=32768, BenchmarkSettle=5, BenchmarkMeasure=10, BenchmarkClear=2;
        public const int BenchmarkStopFps=5, Playable=30, Comfort=60, Collapse=10;
        public static class Geography
        {
            public const float StartLatitude=.105f,StartInset=.041f,StartMaxInset=310,BaseTerrace=78,BaseClearing=190;
            public const float Coast=.088f,CoastWave=.025f,CoastDetail=.012f,CoastFrequency=12,CoastDetailFrequency=27,NorthCoast=.973f,NorthFrequency=13;
            public const float LakeX=.46f,LakeZ=.48f,LakeAspect=1.35f,LakeRadius=.090f,SecondLakeX=.67f,SecondLakeZ=.70f,SecondAspect=.9f,SecondRadius=.063f;
            public const float HillFrequency=8,DetailFrequency=23,HillBase=10,HillRise=90,DetailRise=12,RockThreshold=.64f,RockRise=290;
            public const float CliffMin=.645f,CliffMax=.685f,CliffRise=36,SeaDepth=48,SeaGrade=.22f,BeachGrade=.18f;
            public const float ShoreFieldStart=.17f,ShoreFieldSpacing=.27f,ShoreFieldInset=65,FieldSpacing=220,BaseFieldExclusion=810;
            public const float FieldMinX=.16f,FieldWidth=.68f,FieldMinZ=.1f,FieldHeight=.78f,FieldHomeX=90,FieldHomeZ=55;
            public const int FieldAttempts=500,RockCluster=8,TreeScatter=155,RockScatter=80;
            public const float TreeGap=10,RockGap=9,PropScale=.7f,PropVariation=.75f;
        }
        public static class Doctrine
        {
            public const int BomberContact=2,ShipContact=2,FighterContact=2,TankContact=3,ApcContact=3,InfantryContact=4,InitialScouts=2;
            public const float StorageTrigger=.83f,AirFactoryTime=68,FirstCaptureTime=17,ShipyardReserve=850,FactoryReserve=1000;
            public const int FactoryLimit=4,OrdinaryQueue=2,ScoutCandidates=12;
            public const float EstimateGround=.75f,EstimateAir=.4f,GuardRange=850,CoverRange=240,SurveyArrival=95,ArmyInterval=1.3f;
            public const float TargetCommander=130,TargetWeakCommander=55,TargetExtractor=100,TargetFactory=85,DefenderPenalty=3,KillStrength=1.5f;
            public const float AttackMemory=3,RetreatWindow=12,FieldGuard=24,IntelDecay=.65f;
            public const float OrderTolerance=16,RecentUnitHit=2;public const int SeaIncomeFields=2,AirCycle=3,CapitalShipCycle=5;
            public const int SurveyHomeInterval=4,SurveyColumns=11,SurveyRows=13,SurveyXStride=7,SurveyZStride=5;
            public const int FieldGuardEvery=7,AAGuardEvery=2,HoldEvery=5;
            public static readonly Vector2 FirstFactoryOffset=new Vector2(-48,-36);
            public static readonly Kind[] GroundMix={Kind.Tank,Kind.Infantry,Kind.APC,Kind.Infantry,Kind.Artillery,Kind.Tank,Kind.AA,Kind.APC};
        }
        public static class Movement
        {
            public const float LocalRoute=90,SlotApproach=45,NavSample=.46f,FormationDensity=.65f,Separation=.8f,DeploymentClearance=.84f;
            public const int FlowSlice=384;public const float SpawnGap=1.8f,SpawnBudgetMs=3;
        }
        public static class Art
        {
            public const float Overview=.32f,PropHorizon=1900,AircraftShadow=450;
            public const float NearPitch=34,FarPitch=87,NearScale=.68f,FarScale=.53f;
        }
        public static class Visual
        {
            public const int GrainSize=256,ControlMax=512,HighShadowPx=2048,FastShadowPx=1024,HighCascades=4,FastCascades=2;
            public const float HighShadowNear=210,HighShadowFar=690,FastShadowNear=95,FastShadowFar=215,ShadowHorizon=1250;
            public const float SunPitch=32,SunYaw=-42,SunPower=1.7f,SunShadow=.83f,PanResponse=10,CameraClearance=1.2f;
            public const float Bloom=.21f,BloomThreshold=1.05f,BloomScatter=.57f,Vignette=.175f,Exposure=-.12f,Contrast=7,Saturation=-3;
            public const float HighDetailPixels=10,FastDetailPixels=19,HighProps=1300,FastProps=700,ScatterZoom=150;
            public const float ScatterSpacing=3.8f,ScatterCoverage=.57f,ScatterMinimumHeight=3,HighRichProps=340,FastRichProps=165;
            public const float ShoreFoamDepth=2.5f,SurfPower=.65f,GrainReach=850,HighWheelPixels=13,FastWheelPixels=25;
            public const int HighFX=1500,FastFX=560,HighScatter=460,FastScatter=75,Scorches=180,PropVariants=12;
            public const float DecalLife=14,CloseFX=470,MediumHP=.62f,LowHP=.29f,TurretSpeed=125,HullTurn=65,AircraftBank=24;
            public const float Wind=.8f,Wave=.71f,FogSoftCells=1.65f,Haze=.14f,OreRange=760,IconBoost=1.12f;
            public static readonly Vector3 CascadeSplits=new Vector3(.10f,.27f,.57f);
            public static readonly Color32 Blue=new Color32(38,163,224,255),Red=new Color32(231,78,57,255);
            public static readonly Color32 Sun=new Color32(255,224,181,255),Sky=new Color32(137,167,188,255),Equator=new Color32(106,125,125,255),Ground=new Color32(61,66,55,255);
        }
        public static class Stress
        {
            public const float ViewFraction=.23f,NavalSpacing=15,GroundSpacing=9,AirSpacing=8,SliceMs=4;
            public const int MaxSeconds=350,SensorInterval=15;
        }
        public static readonly int[] Steps={100,500,1000,2000,5000,10000,20000,40000};
        public static readonly float[] Speeds={.25f,1,2,4,8};
        public static readonly Kind[] Mix={Kind.Tank,Kind.APC,Kind.Infantry,Kind.Artillery,Kind.AA,Kind.Scout,Kind.Fighter,Kind.Bomber,Kind.Recon,Kind.Cruiser,Kind.Destroyer,Kind.Battleship};
        const Domain G=Domain.Ground,A=Domain.Air,N=Domain.Naval;
        public static readonly Spec[] Stats={
            new Spec("Main Robot",G,3,Armor.Heavy,Weapon.Kinetic,4700,48,108,1.5f,19,440,0,0,6),
            new Spec("Tank",G,3,Armor.Heavy,Weapon.Explosive,660,76,120,1.8f,20,160,160,12,4.2f,9),
            new Spec("Self-Propelled Artillery",G,3,Armor.Light,Weapon.Explosive,225,108,310,4,16,175,215,15,4.7f,26,54),
            new Spec("APC",G,3,Armor.Light,Weapon.SmallArms,345,23,98,.38f,29,165,100,8,3.9f),
            new Spec("Infantry Robot",G,3,Armor.Infantry,Weapon.Kinetic,170,48,90,1.3f,18,145,50,5,2),
            new Spec("Mobile AA",G,4,Armor.Light,Weapon.AntiAir,295,65,195,1.05f,23,200,120,8,3.6f),
            new Spec("Ground Scout",G,1,Armor.Light,Weapon.SmallArms,75,3,48,2,41,510,30,4,2.5f),
            new Spec("Fighter",A,4,Armor.Aircraft,Weapon.AntiAir,345,70,196,.9f,94,290,180,12,4.6f),
            new Spec("Bomber",A,3,Armor.Aircraft,Weapon.Bomb,475,132,52,2.8f,63,245,240,16,6,13),
            new Spec("Air Recon",A,0,Armor.Aircraft,Weapon.SmallArms,95,0,0,1,125,800,65,6,3),
            new Spec("Cruiser",N,5,Armor.Hull,Weapon.Missile,1050,85,350,2.2f,16,300,280,21,7),
            new Spec("Destroyer",N,2,Armor.Hull,Weapon.NavalGun,820,78,165,1.6f,22,230,200,16,6.4f),
            new Spec("Battleship",N,2,Armor.Hull,Weapon.NavalGun,2050,165,245,2.4f,11,280,460,29,10),
            new Spec("Ground Factory",G,0,Armor.Structure,Weapon.SmallArms,1900,0,0,1,0,310,550,16,16),
            new Spec("Air Factory",G,0,Armor.Structure,Weapon.SmallArms,1500,0,0,1,0,300,640,20,17),
            new Spec("Shipyard",G,0,Armor.Structure,Weapon.SmallArms,1750,0,0,1,0,300,620,19,19),
            new Spec("Storage",G,0,Armor.Structure,Weapon.SmallArms,950,0,0,1,0,240,320,10,11),
            new Spec("Extractor",G,0,Armor.Structure,Weapon.SmallArms,820,0,0,1,0,250,240,9,10)
        };
        // Rows are weapon families. Columns match the Armor enum, including structures.
        public static readonly float[,] Mult={
            {2.8f,.50f,.35f,0,.75f,1.0f}, {.07f,.62f,2.9f,0,.18f,.40f},
            {.65f,2.8f,.24f,0,.85f,1.15f}, {0,0,0,1.6f,0,0},
            {1,1,1,0,1.25f,1}, {1.3f,1.4f,1.1f,1.1f,0,1.4f},
            {1.15f,1.55f,1.25f,0,1.4f,1.5f}
        };
        public static ref readonly Spec S(Kind k) => ref Stats[(int)k];
        public static bool Building(Kind k) => (int)k>=FirstBuilding;
        public static bool Factory(Kind k) => k==Kind.GroundFactory || k==Kind.AirFactory || k==Kind.Shipyard;
        public static Kind Producer(Kind k) => S(k).Domain==A ? Kind.AirFactory : S(k).Domain==N ? Kind.Shipyard : Kind.GroundFactory;
        public static bool CanHit(Kind a, Kind b) => (S(a).Mask & (int)S(b).Domain)!=0;
        public static Weapon WeaponFor(Kind a,Kind b)=>a==Kind.Cruiser&&S(b).Domain==Domain.Air?Weapon.AntiAir:S(a).Weapon;
        public static float RangeFor(Kind a,Kind b)=>a==Kind.Cruiser&&S(b).Domain==Domain.Air?CruiserAA:S(a).Range;
        public static float Bonus(Kind a,Kind b) => Mult[(int)WeaponFor(a,b),(int)S(b).Armor];
        public static float Golden(int n) => n*2.39996323f;
        public static Vector2 Disc(int n,float gap) { float angle=Golden(n), r=Mathf.Sqrt(n)*gap; return new Vector2(Mathf.Cos(angle)*r,Mathf.Sin(angle)*r); }
    }
}
