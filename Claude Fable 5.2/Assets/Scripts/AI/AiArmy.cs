using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    public enum GroupRole : byte { Defence, FieldGuard, Wave, Scout, Naval, Air }
    public enum GroupState : byte { Forming, Guarding, Marching, Retreating, Responding }

    /// <summary>A set of AI units with one role and one shared order (W-67).</summary>
    public sealed class AiGroup
    {
        public int id;
        public GroupRole role;
        public GroupState state;
        public readonly List<int> units = new List<int>();
        public float2 target, centroid;
        public string targetName = "";
        public float value, startValue, orderTime = -1000f;
        public int field = -1;              // FieldGuard: the guarded field
        public int ward = -1;               // unit currently guarded (Guard order)
    }

    /// <summary>
    /// Army management (W-67, W-68): every AI unit belongs to a group with a role. Defence and field-guard groups use
    /// Guard orders, waves use attack-move, scouts are driven by AiScouting, ships and aircraft have their own groups.
    /// AiArmy.cs = groups and posts; AiArmy.Offence.cs = waves, strategic targets, navy and air force.
    /// </summary>
    public sealed partial class AiArmy : AiModule
    {
        readonly EnemyAI ai;
        readonly World world;
        public readonly List<AiGroup> groups = new List<AiGroup>();
        public readonly AiGroup defence, scouts, naval, air;
        public AiGroup forming;                              // the wave being assembled at the rally point
        public readonly List<AiGroup> waves = new List<AiGroup>();
        public float2 rally;
        int nextId = 1;
        int adoptCursor, guardTurn;
        readonly List<int> tmp = new List<int>(256);
        public int wavesLaunched;
        public float firstWaveTime = -1f;

        public AiArmy(EnemyAI ai)
        {
            this.ai = ai;
            world = ai.world;
            name = "Army";
            interval = Config.AiArmyInterval;
            defence = NewGroup(GroupRole.Defence, GroupState.Guarding);
            scouts = NewGroup(GroupRole.Scout, GroupState.Marching);
            naval = NewGroup(GroupRole.Naval, GroupState.Guarding);
            air = NewGroup(GroupRole.Air, GroupState.Guarding);
            forming = NewGroup(GroupRole.Wave, GroupState.Forming);
            // The army gathers a little in front of the base, on the way to the middle of the map.
            float2 basePos = world.map.starts[ai.me];
            float2 dir = math.normalizesafe(world.map.Center - basePos, new float2(1f, 0f));
            int cell = world.nav.NearestPassableCell(NavSystem.Ground, basePos + dir * 230f, world.nav.ComponentAt(NavSystem.Ground, basePos));
            rally = cell >= 0 ? world.map.CellCenter(cell) : basePos;
        }

        AiGroup NewGroup(GroupRole role, GroupState state)
        {
            var g = new AiGroup { id = nextId++, role = role, state = state };
            groups.Add(g);
            return g;
        }

        void Join(AiGroup g, int unit)
        {
            world.units.aiGroup[unit] = (ushort)g.id;
            g.units.Add(unit);
        }

        /// <summary>Moves a unit into the scout group (AiScouting drives it from now on).</summary>
        public void MakeScout(int unit)
        {
            Join(scouts, unit);
        }

        public void OnOwnUnitRemoved(int unit)
        {
            // Lists are cleaned lazily in Refresh (the aiGroup tag is reset when the slot is reused).
            world.units.aiGroup[unit] = 0;
        }

        /// <summary>Puts a new own unit (produced, or spawned by the test panel) into a group (W-59: spawned units obey the AI).</summary>
        public void Adopt(int unit)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(unit) || u.faction[unit] != ai.me || u.aiGroup[unit] != 0) return;
            UnitType t = (UnitType)u.type[unit];
            if (t == UnitType.MainRobot || Types.IsBuilding(t)) return;
            UnitDef d = Config.Def(t);
            if ((t == UnitType.Scout || t == UnitType.AirRecon) && scouts.units.Count < 6) { Join(scouts, unit); return; }
            if (d.move == MoveClass.Naval) { Join(naval, unit); naval.orderTime = -1000f; return; }
            if (d.move == MoveClass.Air) { Join(air, unit); air.orderTime = -1000f; return; }

            // Ground: base defence first (with AA when aircraft have been seen), then field guards, then the wave.
            bool airThreat = ai.memory.threatAir > 0f;
            int defenceAA = 0;
            for (int k = 0; k < defence.units.Count; k++) if (u.type[defence.units[k]] == (byte)UnitType.MobileAA) defenceAA++;
            if (defence.units.Count < Config.AiDefenceGroupSize || (t == UnitType.MobileAA && airThreat && defenceAA < 3))
            { Join(defence, unit); defence.orderTime = -1000f; return; }

            // Guard posts fill up slowly: with many Extractors they would otherwise swallow every new unit and the
            // attack wave would never reach its size (W-75).
            AiGroup guard = FieldGuardNeedingUnits();
            if (guard != null && t != UnitType.Artillery && guardTurn++ % Config.AiFieldGuardEvery == 0) { Join(guard, unit); guard.orderTime = -1000f; return; }
            Join(forming, unit);
            forming.orderTime = -1000f;
        }

        AiGroup FieldGuardNeedingUnits()
        {
            int me = ai.me;
            // One guard group per own Extractor.
            for (int i = 0; i < world.fields.all.Length; i++)
            {
                FieldSystem.Field f = world.fields.all[i];
                if (f.owner != me || !world.fields.HasLiveExtractor(f)) continue;
                AiGroup g = null;
                for (int k = 0; k < groups.Count; k++) if (groups[k].role == GroupRole.FieldGuard && groups[k].field == i) { g = groups[k]; break; }
                if (g == null)
                {
                    if (groups.Count >= Config.AiMaxGroups) continue;
                    g = NewGroup(GroupRole.FieldGuard, GroupState.Guarding);
                    g.field = i;
                }
                if (g.units.Count < Config.AiFieldGuardSize) return g;
            }
            return null;
        }

        /// <summary>Drops dead / foreign members and recomputes centroid and value of a group.</summary>
        void Refresh(AiGroup g)
        {
            UnitStore u = world.units;
            float2 sum = float2.zero; float value = 0f;
            for (int k = g.units.Count - 1; k >= 0; k--)
            {
                int i = g.units[k];
                if (i >= u.highWater || u.alive[i] == 0 || u.faction[i] != ai.me || u.aiGroup[i] != g.id)
                {
                    g.units[k] = g.units[g.units.Count - 1];
                    g.units.RemoveAt(g.units.Count - 1);
                    continue;
                }
                sum += u.pos[i];
                value += Config.Units[u.type[i]].cost;
            }
            g.value = value;
            if (g.units.Count > 0) g.centroid = sum / g.units.Count;
        }

        void MoveAll(AiGroup from, AiGroup to)
        {
            for (int k = 0; k < from.units.Count; k++) Join(to, from.units[k]);
            from.units.Clear();
            to.orderTime = -1000f;
        }

        public override void Step()
        {
            UnitStore u = world.units;
            int me = ai.me;

            // Adopt units nobody assigned yet (spawn tool, transferred units), a bounded chunk per step (W-72).
            int scan = math.min(u.highWater, 3000);
            for (int k = 0; k < scan; k++)
            {
                if (adoptCursor >= u.highWater) adoptCursor = 0;
                int i = adoptCursor++;
                if (u.alive[i] != 0 && u.faction[i] == me && u.aiGroup[i] == 0) Adopt(i);
            }

            for (int g = groups.Count - 1; g >= 0; g--)
            {
                AiGroup grp = groups[g];
                Refresh(grp);
                if (grp.role == GroupRole.FieldGuard)
                {
                    FieldSystem.Field f = world.fields.all[grp.field];
                    if (f.owner != me || !world.fields.HasLiveExtractor(f))
                    {
                        // Extractor lost: its guards join the forming wave (they will help to take it back).
                        MoveAll(grp, forming);
                        groups.RemoveAt(g);
                    }
                }
            }

            GuardPosts();
            UpdateWaves();
            UpdateNavy();
            UpdateAirForce();

            status = groups.Count + " groups | defence " + defence.units.Count + ", wave forming " + forming.units.Count +
                     ", active waves " + waves.Count + ", navy " + naval.units.Count + ", air " + air.units.Count + ", scouts " + scouts.units.Count;
        }

        /// <summary>Defence escorts the Main Robot, field guards guard their Extractor (Guard orders, W-67).</summary>
        void GuardPosts()
        {
            UnitStore u = world.units;
            float now = world.Time;
            int robot = world.mainRobot[ai.me];
            if (defence.state == GroupState.Guarding && defence.units.Count > 0 && robot >= 0 &&
                (defence.ward != robot || now - defence.orderTime > 20f))
            {
                world.orders.GuardUnit(defence.units, robot, false);
                defence.ward = robot; defence.orderTime = now; defence.targetName = "escort Main Robot";
            }
            for (int g = 0; g < groups.Count; g++)
            {
                AiGroup grp = groups[g];
                if (grp.role != GroupRole.FieldGuard || grp.state != GroupState.Guarding || grp.units.Count == 0) continue;
                FieldSystem.Field f = world.fields.all[grp.field];
                if (grp.ward == f.extractor && now - grp.orderTime < 20f) continue;
                world.orders.GuardUnit(grp.units, f.extractor, false);
                grp.ward = f.extractor; grp.orderTime = now; grp.targetName = "guard Extractor";
            }
        }

        /// <summary>Called by AiDefence: move a group to an attacked place with attack-move.</summary>
        public void Respond(AiGroup g, float2 where)
        {
            if (g.units.Count == 0) return;
            float now = world.Time;
            if (g.state == GroupState.Responding && math.distance(g.target, where) < 120f && now - g.orderTime < 6f) return;
            world.orders.Move(g.units, where, false, OrderType.AttackMove);
            g.state = GroupState.Responding; g.target = where; g.orderTime = now; g.ward = -1; g.targetName = "defend";
        }

        /// <summary>Called by AiDefence when the alarm is over: groups go back to their normal duty.</summary>
        public void StandDown(AiGroup g)
        {
            if (g.state != GroupState.Responding) return;
            g.state = g == forming ? GroupState.Forming : GroupState.Guarding;
            g.orderTime = -1000f; g.ward = -1;
        }
    }
}
