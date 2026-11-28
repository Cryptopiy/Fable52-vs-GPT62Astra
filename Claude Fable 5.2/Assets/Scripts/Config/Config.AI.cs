namespace WarStrategy
{
    /// <summary>Enemy AI tunables ("Normal" difficulty, W-64 .. W-80).</summary>
    public static partial class Config
    {
        public const string AiDifficultyName = "Normal";
        public const int AiSeed = 12345;                    // W-74

        // ---- decision rates in game seconds (W-73: human-plausible, 0.5 .. 2 s per subsystem)
        public const float AiPerceptionInterval = 1.0f;
        public const float AiEconomyInterval = 1.5f;
        public const float AiProductionInterval = 1.0f;
        public const float AiScoutInterval = 2.0f;
        public const float AiArmyInterval = 1.0f;
        public const float AiDefenceInterval = 0.5f;

        // ---- memory (W-65)
        public const float AiMemoryHalfLife = 90f;          // seconds until a remembered unit count has halved
        public const float AiBuildingMemorySeconds = 600f;  // remembered enemy buildings are dropped after this long unseen
        public const float AiDangerRadius = 420f;           // scouts keep this far from known defences

        // ---- economy (W-64)
        public const int AiScoutsEarly = 2;                 // Ground Scouts built first
        public const float AiStorageAtFill = 0.80f;         // build a Storage when the bank is this full
        public const int AiMaxStorages = 4;
        public const float AiSecondFactoryIncome = 22f;     // income per second that justifies another factory
        public const float AiAirFactoryIncome = 13f;        // = Main Robot income + two Extractors: air power (and the Air Recon) comes early
        public const float AiShipyardIncome = 26f;
        public const float AiBaseRadius = 260f;             // buildings are placed inside this distance of the start
        public const float AiSafeFieldRadius = 900f;        // the Main Robot walks this far for an Extractor without escort
        public const float AiOwnSideFactor = 0.95f;         // a field is "on our side" while its distance to our base is below this share of its distance to the enemy start
        public const int AiEscortMinUnits = 4;              // escorts (defence group) the Main Robot needs to leave the safe radius
        public const float AiFieldDangerLimit = 300f;       // known enemy value near a field above which the Main Robot stays away
        public const float AiFieldDangerRadius = 320f;
        public const float AiSecuredFieldOwnValue = 500f;   // own army value within AiSecuredFieldRadius that makes a far field "secured"
        public const float AiSecuredFieldRadius = 160f;
        public const float AiBadSiteSeconds = 180f;         // a site that could not be built is avoided this long
        public const float AiSiteApproachStep = 15f;        // the Main Robot getting this much closer to a site counts as progress
        public const float AiRobotRetreatHp = 0.5f;         // pulled back to the base below this HP share (W-69)
        public const float AiConstructionStallSeconds = 60f;// cancel and re-plan a site that makes no progress

        // ---- production (W-66)
        public const int AiQueueDepth = 4;                  // items kept queued per factory in normal operation
        public const int AiUrgentQueueDepth = 12;           // items queued per factory when a counter is urgent
        public const float AiCounterWeight = 1.6f;          // how strongly seen enemy units pull production to their counters
        public const float AiUrgentThreatValue = 2500f;     // remembered enemy value of one kind that triggers an urgent switch
        public const float AiAirUrgentCount = 6f;           // enemy aircraft seen with no AA of our own = priority AA
        public const float AiNoAaDemand = 1500f;            // extra Mobile AA value wanted while enemy aircraft are known and we have no AA at all
        public const float AiCoastBomberDemand = 1800f;     // extra value wanted while ships shell our coast (W-66)
        public const float AiCoastArtilleryDemand = 1200f;
        public const float AiCoastShipDemand = 900f;        // each for Cruisers and Destroyers
        public const float AiMinArmyBudget = 2500f;         // army value the baseline shares are applied to: max(this, own army x growth + extra)
        public const float AiArmyBudgetGrowth = 1.25f;
        public const float AiArmyBudgetExtra = 1200f;
        public const float AiCounterMinUnitValue = 400f;    // cheap enemy units count at least this much when they pull counters
        public const float AiBomberShareWithoutCover = 0.15f; // Bombers are almost dropped while the enemy has AA / Fighters and we have no escort
        public const float AiBomberDemandWithoutCover = 0.3f;
        public const float AiEscortFighterDemand = 400f;
        public const float AiNavyShareDestroyer = 0.08f;    // value shares of ships once a Shipyard exists
        public const float AiNavyShareCruiser = 0.06f;
        public const float AiNavyShareBattleship = 0.04f;

        /// <summary>One line of the counter table: seen enemy units of type "against" raise the demand for "with".</summary>
        public struct AiCounter
        {
            public UnitType against, with; public float weight;
            public AiCounter(UnitType against, UnitType with, float weight) { this.against = against; this.with = with; this.weight = weight; }
        }

        // The counter table (W-66; also printed in README "How the enemy AI thinks" and in the AI debug view).
        public static readonly AiCounter[] AiCounters =
        {
            new AiCounter(UnitType.Tank, UnitType.Infantry, 1.0f),
            new AiCounter(UnitType.Apc, UnitType.Tank, 1.0f),
            new AiCounter(UnitType.Infantry, UnitType.Apc, 1.0f),
            new AiCounter(UnitType.Scout, UnitType.Apc, 1.0f),
            new AiCounter(UnitType.Artillery, UnitType.Apc, 0.5f), new AiCounter(UnitType.Artillery, UnitType.Tank, 0.3f), new AiCounter(UnitType.Artillery, UnitType.Bomber, 0.2f),
            new AiCounter(UnitType.MobileAA, UnitType.Tank, 0.5f), new AiCounter(UnitType.MobileAA, UnitType.Apc, 0.5f),
            new AiCounter(UnitType.MainRobot, UnitType.Tank, 0.6f), new AiCounter(UnitType.MainRobot, UnitType.Artillery, 0.4f),
            new AiCounter(UnitType.Bomber, UnitType.MobileAA, 0.6f), new AiCounter(UnitType.Bomber, UnitType.Fighter, 0.4f),
            new AiCounter(UnitType.Fighter, UnitType.MobileAA, 0.5f), new AiCounter(UnitType.Fighter, UnitType.Fighter, 0.5f),
            new AiCounter(UnitType.AirRecon, UnitType.MobileAA, 0.5f), new AiCounter(UnitType.AirRecon, UnitType.Fighter, 0.5f),
            new AiCounter(UnitType.Cruiser, UnitType.Destroyer, 0.5f), new AiCounter(UnitType.Cruiser, UnitType.Bomber, 0.3f), new AiCounter(UnitType.Cruiser, UnitType.Battleship, 0.2f),
            new AiCounter(UnitType.Destroyer, UnitType.Bomber, 0.4f), new AiCounter(UnitType.Destroyer, UnitType.Destroyer, 0.3f), new AiCounter(UnitType.Destroyer, UnitType.Battleship, 0.3f),
            new AiCounter(UnitType.Battleship, UnitType.Bomber, 0.5f), new AiCounter(UnitType.Battleship, UnitType.Destroyer, 0.3f), new AiCounter(UnitType.Battleship, UnitType.Battleship, 0.2f),
        };

        // Value share of each type in the balanced army built while nothing has been seen (scouts + fast APCs included).
        public static readonly float[] AiBaseline =
        {
            /* MainRobot */ 0f, /* Tank */ 0.26f, /* Artillery */ 0.10f, /* Apc */ 0.20f, /* Infantry */ 0.22f, /* MobileAA */ 0.08f, /* Scout */ 0.02f,
            /* Fighter */ 0.05f, /* Bomber */ 0.05f, /* AirRecon */ 0.02f, /* Cruiser */ 0f, /* Destroyer */ 0f, /* Battleship */ 0f
        };

        // ---- army (W-67 .. W-69)
        public const int AiDefenceGroupSize = 8;            // units kept at the base
        public const int AiFieldGuardSize = 3;              // units guarding each Extractor
        public const int AiFieldGuardEvery = 3;             // only every Nth new ground unit goes to an open guard post, the rest feed the attack wave
        public const int AiFirstWaveSize = 10;              // minimum units of the first attack wave
        public const float AiWaveGrowth = 1.35f;            // each next wave must be this much bigger
        public const float AiAttackAdvantage = 1.25f;       // own wave value / known enemy value needed to attack
        public const float AiFirstWaveLatest = 600f;        // seconds: attack by then with whatever is ready (W-75: wave within 12 min)
        public const float AiRetreatRatio = 0.45f;          // retreat when the wave fell below this share of its start value
        public const float AiRegroupRadius = 160f;
        public const float AiDefenceResponseRadius = 700f;  // reserves react to attacks this close to our assets
        public const int AiMaxGroups = 64;
    }
}
