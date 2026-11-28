namespace WarStrategy
{
    /// <summary>One weapon of a unit. damage == 0 means "no weapon in this slot".</summary>
    public struct WeaponDef
    {
        public float damage;           // per shot, before the armor multiplier
        public float reload;           // seconds between shots
        public float range;            // metres, measured to the target's edge
        public float minRange;         // cannot fire closer than this
        public float splash;           // splash radius in metres (0 = single target)
        public float projectileSpeed;  // m/s (ignored by Hitscan)
        public DamageType damageType;
        public ShotKind kind;
        public TargetMask targets;     // target classes this weapon is allowed to hit (W-20)
        public bool Enabled { get { return damage > 0f; } }
    }

    public sealed class UnitDef
    {
        public UnitType type;
        public string name;
        public MoveClass move;
        public TargetClass targetClass;
        public ArmorType armor;
        public float hp;
        public float speed;        // m/s
        public float turnRate;     // degrees per second
        public float radius;       // collision / separation radius, metres
        public float vision;       // fog-of-war radius, metres
        public float acquire;      // auto-acquisition range, metres
        public int cost;
        public float buildTime;    // seconds (production time for units, construction time for buildings)
        public WeaponDef weaponA;
        public WeaponDef weaponB;
        public float altitude;     // cruise altitude above ground (aircraft)
        public int airPriority;    // how much AA / fighters want to shoot this aircraft (W-29)
        public int footX, footZ;   // building footprint in nav cells
        public string role;        // one-line description for tooltips
    }

    public static partial class Config
    {
        // ------------------------------------------------------------------ weapons (helper constructors)
        const TargetMask Surface = TargetMask.Ground | TargetMask.Naval;

        static WeaponDef Gun(float dmg, float reload, float range, DamageType dt, TargetMask targets)
        { return new WeaponDef { damage = dmg, reload = reload, range = range, damageType = dt, kind = ShotKind.Hitscan, targets = targets }; }

        static WeaponDef Proj(ShotKind kind, float dmg, float reload, float range, float minRange, float splash, float speed, DamageType dt, TargetMask targets)
        { return new WeaponDef { damage = dmg, reload = reload, range = range, minRange = minRange, splash = splash, projectileSpeed = speed, damageType = dt, kind = kind, targets = targets }; }

        // ------------------------------------------------------------------ unit and building stats (W-20, W-22, W-34, W-36)
        // Mandatory relations satisfied by these numbers:
        //   cost   Scout < Infantry < APC < Tank < Battleship, Destroyer < Battleship, AirRecon < Fighter
        //   hp     Artillery < Tank; Battleship has most HP / damage / cost of all ships
        //   range  Artillery (320) > Tank, APC, Infantry, Main Robot and >= 2 x Tank (120)
        //   speed  AirRecon fastest, Scout fastest ground unit, Battleship slowest ship
        //   vision AirRecon (700) >= 1.5 x Scout (450) >= 2 x Tank (200); every other unit < Scout
        //   Main Robot HP = 7.5 x Tank HP against tank shells (required: 5..10)
        public static readonly UnitDef[] Units =
        {
            new UnitDef { type = UnitType.MainRobot, name = "Main Robot", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Commander,
                hp = 5250, speed = 10, turnRate = 180, radius = 4.5f, vision = 320, acquire = 190, cost = 0, buildTime = 0,
                weaponA = Proj(ShotKind.Shell, 60, 0.6f, 130, 0, 3, 220, DamageType.Explosive, Surface),
                role = "Commander. Builds all buildings. Losing it loses the match." },
            new UnitDef { type = UnitType.Tank, name = "Tank", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Heavy,
                hp = 700, speed = 20, turnRate = 120, radius = 3.6f, vision = 200, acquire = 180, cost = 400, buildTime = 20,
                weaponA = Proj(ShotKind.Shell, 80, 2.5f, 120, 0, 4.5f, 200, DamageType.Explosive, Surface),
                role = "Heavy armor, splash cannon. Strong vs APC, weak vs Infantry Robot." },
            new UnitDef { type = UnitType.Artillery, name = "Artillery", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Light,
                hp = 220, speed = 13, turnRate = 90, radius = 3.4f, vision = 220, acquire = 340, cost = 500, buildTime = 24,
                weaponA = Proj(ShotKind.Arc, 140, 6f, 320, 60, 14, 95, DamageType.Explosive, Surface),
                role = "Longest range, indirect area fire, minimum range, fragile." },
            new UnitDef { type = UnitType.Apc, name = "APC", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Medium,
                hp = 320, speed = 24, turnRate = 150, radius = 3.0f, vision = 220, acquire = 150, cost = 200, buildTime = 12,
                weaponA = Gun(5, 0.2f, 90, DamageType.SmallArms, Surface),
                role = "Machine guns, medium armor. Strong vs Infantry Robot, weak vs Tank." },
            new UnitDef { type = UnitType.Infantry, name = "Infantry Robot", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Infantry,
                hp = 125, speed = 9, turnRate = 360, radius = 1.4f, vision = 180, acquire = 130, cost = 100, buildTime = 8,
                weaponA = Proj(ShotKind.Shell, 26, 2.0f, 75, 0, 0, 110, DamageType.AntiArmor, Surface),
                role = "Cheapest combat unit, anti-tank grenades. Strong vs Tank, weak vs APC." },
            new UnitDef { type = UnitType.MobileAA, name = "Mobile AA", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Light,
                hp = 260, speed = 22, turnRate = 150, radius = 3.0f, vision = 280, acquire = 240, cost = 250, buildTime = 14,
                weaponA = Gun(14, 0.25f, 170, DamageType.AntiAir, TargetMask.Air),
                role = "The only ground unit that can shoot aircraft. Air targets only." },
            new UnitDef { type = UnitType.Scout, name = "Ground Scout", move = MoveClass.Ground, targetClass = TargetClass.Ground, armor = ArmorType.Light,
                hp = 60, speed = 30, turnRate = 240, radius = 1.8f, vision = 450, acquire = 110, cost = 50, buildTime = 6,
                weaponA = Gun(3, 0.5f, 60, DamageType.SmallArms, TargetMask.Ground),
                role = "Cheapest and weakest unit, fast, largest ground vision. Captures fields." },
            new UnitDef { type = UnitType.Fighter, name = "Fighter", move = MoveClass.Air, targetClass = TargetClass.Air, armor = ArmorType.Aircraft,
                hp = 220, speed = 90, turnRate = 100, radius = 4.0f, vision = 400, acquire = 320, cost = 400, buildTime = 18, altitude = 70, airPriority = 2,
                weaponA = Gun(16, 0.2f, 150, DamageType.AntiAir, TargetMask.Air),
                role = "Interceptor. Air targets only. Strong vs Bomber." },
            new UnitDef { type = UnitType.Bomber, name = "Bomber", move = MoveClass.Air, targetClass = TargetClass.Air, armor = ArmorType.Aircraft,
                hp = 380, speed = 60, turnRate = 60, radius = 5.5f, vision = 350, acquire = 260, cost = 600, buildTime = 26, altitude = 85, airPriority = 3,
                weaponA = Proj(ShotKind.Bomb, 220, 3.5f, 40, 0, 16, 0, DamageType.Bomb, Surface),
                role = "Bombing runs on ground units, ships and buildings. Cannot attack aircraft." },
            new UnitDef { type = UnitType.AirRecon, name = "Air Recon", move = MoveClass.Air, targetClass = TargetClass.Air, armor = ArmorType.Aircraft,
                hp = 120, speed = 130, turnRate = 70, radius = 3.0f, vision = 700, acquire = 0, cost = 120, buildTime = 10, altitude = 100, airPriority = 1,
                role = "Fastest unit, huge vision, unarmed." },
            new UnitDef { type = UnitType.Cruiser, name = "Cruiser", move = MoveClass.Naval, targetClass = TargetClass.Naval, armor = ArmorType.Ship,
                hp = 1800, speed = 13, turnRate = 40, radius = 11f, vision = 400, acquire = 500, cost = 900, buildTime = 36,
                weaponA = Proj(ShotKind.Missile, 260, 7f, 480, 80, 10, 110, DamageType.Missile, TargetMask.Ground),
                weaponB = Gun(12, 0.2f, 200, DamageType.AntiAir, TargetMask.Air),
                role = "AA guns and long-range missiles vs land targets. Cannot attack ships." },
            new UnitDef { type = UnitType.Destroyer, name = "Destroyer", move = MoveClass.Naval, targetClass = TargetClass.Naval, armor = ArmorType.Ship,
                hp = 1400, speed = 16, turnRate = 50, radius = 9f, vision = 350, acquire = 300, cost = 700, buildTime = 30,
                weaponA = Proj(ShotKind.Shell, 90, 2.0f, 220, 0, 0, 240, DamageType.NavalGun, TargetMask.Naval),
                role = "Ship hunter. Naval targets only." },
            new UnitDef { type = UnitType.Battleship, name = "Battleship", move = MoveClass.Naval, targetClass = TargetClass.Naval, armor = ArmorType.Ship,
                hp = 4200, speed = 10, turnRate = 25, radius = 15f, vision = 400, acquire = 400, cost = 1600, buildTime = 50,
                weaponA = Proj(ShotKind.Shell, 300, 3.0f, 320, 0, 6, 240, DamageType.NavalGun, TargetMask.Naval),
                role = "Biggest ship: most HP, damage and cost, longest naval range. Naval targets only." },

            new UnitDef { type = UnitType.GroundFactory, name = "Ground Factory", move = MoveClass.Static, targetClass = TargetClass.Ground, armor = ArmorType.Structure,
                hp = 2500, radius = 18f, vision = 320, cost = 800, buildTime = 30, footX = 8, footZ = 8,
                role = "Produces Tank, Artillery, APC, Infantry Robot, Mobile AA, Ground Scout." },
            new UnitDef { type = UnitType.AirFactory, name = "Air Factory", move = MoveClass.Static, targetClass = TargetClass.Ground, armor = ArmorType.Structure,
                hp = 2200, radius = 18f, vision = 320, cost = 1000, buildTime = 35, footX = 8, footZ = 8,
                role = "Produces Fighter, Bomber, Air Recon." },
            new UnitDef { type = UnitType.Shipyard, name = "Shipyard", move = MoveClass.Static, targetClass = TargetClass.Ground, armor = ArmorType.Structure,
                hp = 2800, radius = 18f, vision = 320, cost = 1100, buildTime = 40, footX = 8, footZ = 8,
                role = "Must touch water. Produces Cruiser, Destroyer, Battleship." },
            new UnitDef { type = UnitType.Storage, name = "Storage", move = MoveClass.Static, targetClass = TargetClass.Ground, armor = ArmorType.Structure,
                hp = 1200, radius = 9f, vision = 250, cost = 400, buildTime = 15, footX = 4, footZ = 4,
                role = "Raises the bank capacity." },
            new UnitDef { type = UnitType.Extractor, name = "Extractor", move = MoveClass.Static, targetClass = TargetClass.Ground, armor = ArmorType.Structure,
                hp = 900, radius = 7f, vision = 250, cost = 300, buildTime = 12, footX = 3, footZ = 3,
                role = "Only on a captured resource field. Produces income." },
        };

        public static UnitDef Def(UnitType t) { return Units[(int)t]; }
        public static UnitDef Def(int t) { return Units[t]; }

        // What each factory can produce (W-36) and the hotkeys of the production / build buttons.
        public static readonly UnitType[] GroundFactoryProducts = { UnitType.Tank, UnitType.Artillery, UnitType.Apc, UnitType.Infantry, UnitType.MobileAA, UnitType.Scout };
        public static readonly UnitType[] AirFactoryProducts = { UnitType.Fighter, UnitType.Bomber, UnitType.AirRecon };
        public static readonly UnitType[] ShipyardProducts = { UnitType.Cruiser, UnitType.Destroyer, UnitType.Battleship };
        public static readonly UnitType[] Buildables = { UnitType.GroundFactory, UnitType.AirFactory, UnitType.Shipyard, UnitType.Storage, UnitType.Extractor };
        public static readonly string[] SlotHotkeys = { "Z", "X", "C", "V", "B", "N" };

        public static UnitType[] ProductsOf(UnitType factory)
        {
            switch (factory)
            {
                case UnitType.GroundFactory: return GroundFactoryProducts;
                case UnitType.AirFactory: return AirFactoryProducts;
                case UnitType.Shipyard: return ShipyardProducts;
                default: return System.Array.Empty<UnitType>();
            }
        }

        // ------------------------------------------------------------------ damage type x armor type (W-24)
        // Rows: DamageType (AntiArmor, SmallArms, Explosive, AntiAir, NavalGun, Missile, Bomb)
        // Cols: ArmorType  (Infantry, Light, Medium, Heavy, Commander, Structure, Aircraft, Ship)
        // The W-21 cycle lives in the first three rows:
        //   Tank (Explosive) -> APC (Medium) x1.60      APC (SmallArms) -> Tank (Heavy) x0.25
        //   APC (SmallArms) -> Infantry x1.75           Infantry (AntiArmor) -> APC (Medium) x0.60
        //   Infantry (AntiArmor) -> Tank (Heavy) x2.00  Tank (Explosive) -> Infantry x0.18
        public static readonly float[,] DamageTable =
        {
            /* AntiArmor */ { 0.50f, 0.75f, 0.60f, 2.00f, 1.00f, 0.75f, 0.50f, 0.50f },
            /* SmallArms */ { 1.75f, 1.25f, 1.00f, 0.25f, 0.40f, 0.30f, 0.50f, 0.30f },
            /* Explosive */ { 0.18f, 1.00f, 1.60f, 1.00f, 1.00f, 1.25f, 0.50f, 0.60f },
            /* AntiAir   */ { 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 0.25f, 1.00f, 0.25f },
            /* NavalGun  */ { 0.50f, 0.75f, 0.75f, 0.75f, 0.75f, 1.00f, 0.50f, 1.00f },
            /* Missile   */ { 0.50f, 1.00f, 1.00f, 1.00f, 0.80f, 1.50f, 0.50f, 0.50f },
            /* Bomb      */ { 0.60f, 1.00f, 1.00f, 1.00f, 0.80f, 1.50f, 0.50f, 1.25f },
        };
        public const int DamageTypeCount = 7;
        public const int ArmorTypeCount = 8;

        /// <summary>A multiplier at or above this counts as a "damage bonus" for target selection (W-29 rule 2).</summary>
        public const float CounterBonusThreshold = 1.25f;
    }
}
