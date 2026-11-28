using Unity.Mathematics;

namespace WarStrategy
{
    public sealed partial class World
    {
        /// <summary>Set when a spawn was refused by the W-35 cap; the HUD shows "Unit cap reached" and clears it.</summary>
        public bool capReached;
        readonly bool[] robotDestroyed = new bool[Types.FactionCount];

        public UnitDef DefOf(int unit) { return Config.Units[units.type[unit]]; }

        /// <summary>Resting height of a unit type at a position (terrain, water surface or cruise altitude).</summary>
        public float RestHeight(UnitDef d, float2 p)
        {
            if (d.move == MoveClass.Air) return math.max(map.Height(p), Config.WaterLevel) + d.altitude;
            if (d.move == MoveClass.Naval) return Config.WaterLevel;
            return map.Height(p);
        }

        /// <summary>
        /// Creates a unit. Returns -1 (and raises capReached) when the faction already has MaxUnitsPerFaction units.
        /// </summary>
        public int SpawnUnit(UnitType type, int faction, float2 p, float yaw, bool countBuilt = true)
        {
            if (unitCount[faction] >= Config.MaxUnitsPerFaction) { capReached = true; return -1; }
            UnitDef d = Config.Def(type);
            int i = units.Create(type, faction, p, RestHeight(d, p), yaw, d.hp);
            if (i < 0) { capReached = true; return -1; }
            unitCount[faction]++;
            typeCount[faction, (int)type]++;
            if (countBuilt) stats.built[faction]++;
            return i;
        }

        /// <summary>Raw building entity (BuildingSystem adds the footprint, queue and economy bookkeeping).</summary>
        public int SpawnBuildingEntity(UnitType type, int faction, float2 centre, float y, bool underConstruction)
        {
            UnitDef d = Config.Def(type);
            int i = units.Create(type, faction, centre, y, 0f, underConstruction ? d.hp * 0.1f : d.hp);
            if (i < 0) return -1;
            if (underConstruction) units.flags[i] |= UF.Construction;
            buildingCount[faction]++;
            typeCount[faction, (int)type]++;
            return i;
        }

        /// <summary>Removes a unit or building from the match. `effects` = show wreck / explosion.</summary>
        public void KillUnit(int i, bool effects)
        {
            if (!units.IsAlive(i)) return;
            int t = units.type[i], f = units.faction[i];
            if (effects && deathEvents.Count < 2048)
            {
                deathEvents.Add(new DeathEvent
                {
                    type = (byte)t, faction = (byte)f, yaw = units.yaw[i], vel = units.vel[i],
                    pos = new float3(units.pos[i].x, units.height[i], units.pos[i].y)
                });
            }
            if (Types.IsBuilding(t))
            {
                buildings.OnDestroyed(i);
                buildingCount[f]--;
                stats.buildingsLost[f]++;
            }
            else
            {
                unitCount[f]--;
                if (effects) stats.lost[f]++;
            }
            typeCount[f, t]--;
            if (mainRobot[f] == i) { mainRobot[f] = -1; robotDestroyed[f] = true; }
            ai.OnEntityRemoved(i, t, f);
            units.Free(i);
            CheckVictory();
        }

        /// <summary>
        /// W-15: a faction loses when its Main Robot is destroyed or when it has no units and no buildings left.
        /// If both lose in the same tick the player loses ("if the player's Main Robot dies the player loses").
        /// </summary>
        void CheckVictory()
        {
            if (!victoryEnabled || winner >= 0) return;
            bool playerLost = robotDestroyed[Types.Player] || (unitCount[Types.Player] == 0 && buildingCount[Types.Player] == 0);
            bool enemyLost = robotDestroyed[Types.Enemy] || (unitCount[Types.Enemy] == 0 && buildingCount[Types.Enemy] == 0);
            if (playerLost) winner = Types.Enemy;
            else if (enemyLost) winner = Types.Player;
            if (winner >= 0)
                Log.Info("Match over at " + Time.ToString("F1") + " s: " + (winner == Types.Player ? "VICTORY" : "DEFEAT") +
                         " (built " + stats.built[0] + "/" + stats.built[1] + ", lost " + stats.lost[0] + "/" + stats.lost[1] + ")");
        }

        /// <summary>Forgets earlier losses (self-tests and the benchmark clear the map while victory is switched off).</summary>
        public void ResetVictoryState()
        {
            robotDestroyed[0] = false; robotDestroyed[1] = false;
            winner = -1;
        }

        /// <summary>
        /// Test panel / benchmark helper: removes units of the factions in `factionMask` (bit 0 = player, bit 1 = enemy).
        /// Buildings stay. Main Robots are only removed when includeRobots is true.
        /// </summary>
        public int ClearUnits(int factionMask, bool includeRobots, bool effects)
        {
            int removed = 0;
            for (int i = 0; i < units.highWater; i++)
            {
                if (units.alive[i] == 0) continue;
                int t = units.type[i];
                if (Types.IsBuilding(t) || (factionMask & (1 << units.faction[i])) == 0) continue;
                if (t == (int)UnitType.MainRobot && !includeRobots) continue;
                KillUnit(i, effects);
                removed++;
            }
            if (!effects) projectileCount[0] = 0;
            return removed;
        }

        /// <summary>Changes the owner of an entity (a re-captured Extractor, W-40).</summary>
        public void TransferEntity(int i, int newFaction)
        {
            int old = units.faction[i], t = units.type[i];
            if (old == newFaction) return;
            typeCount[old, t]--; typeCount[newFaction, t]++;
            if (Types.IsBuilding(t)) { buildingCount[old]--; buildingCount[newFaction]++; }
            else { unitCount[old]--; unitCount[newFaction]++; }
            units.faction[i] = (byte)newFaction;
            units.selected[i] = 0;
            units.visMask[i] = (byte)(1 << newFaction);
        }

        /// <summary>Number of living units of a faction that are currently moving (F1 overlay).</summary>
        public void CountMoving(out int moving, out int idle)
        {
            moving = 0; idle = 0;
            for (int i = 0; i < units.highWater; i++)
            {
                if (units.alive[i] == 0 || Types.IsBuilding(units.type[i])) continue;
                if ((units.flags[i] & UF.Stationary) != 0) idle++; else moving++;
            }
        }
    }
}
