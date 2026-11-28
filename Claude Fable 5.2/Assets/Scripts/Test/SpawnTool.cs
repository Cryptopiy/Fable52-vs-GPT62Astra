using System.Collections.Generic;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Spawn tool of the test panel (W-59): any of the 12 buildable unit types or 5 buildings, for either faction,
    /// up to 10 000 units per click, instantly and for free. Units are laid out in a compact blob of valid cells
    /// around the clicked point (land for ground units, water for ships, anywhere for aircraft); the creation is
    /// spread over a few frames so that thousands of units never cause a long hitch. The W-35 caps are respected.
    /// </summary>
    public sealed class SpawnTool
    {
        sealed class Batch
        {
            public UnitType type;
            public int faction, next;
            public float yaw;
            public readonly List<float2> slots = new List<float2>();
        }

        readonly World world;
        readonly Queue<Batch> queue = new Queue<Batch>();
        readonly Stack<Batch> pool = new Stack<Batch>();
        readonly int[] pending = new int[Types.FactionCount];
        public bool Busy { get { return queue.Count > 0; } }

        public SpawnTool(World world) { this.world = world; }

        static string FactionName(int f) { return f == Types.Player ? "Player" : "Enemy"; }

        /// <summary>Queues a spawn. Returns false when nothing can be spawned; `message` explains what happened.</summary>
        public bool Request(UnitType type, int faction, int count, float2 at, out string message)
        {
            MapData map = world.map;
            at = map.ClampToMap(at, map.cell * 2f);
            UnitDef def = Config.Def(type);
            if (Types.IsBuilding(type)) return SpawnBuilding(type, faction, at, out message);

            count = math.clamp(count, 1, Config.SpawnMaxPerClick);
            int room = Config.MaxUnitsPerFaction - world.unitCount[faction] - pending[faction];
            if (room <= 0)
            {
                world.capReached = true;
                message = "Unit cap reached (" + Config.MaxUnitsPerFaction + " per faction)";
                Log.Info("Test panel: spawn refused, " + FactionName(faction) + " is at the unit cap");
                return false;
            }
            int wanted = count;
            count = math.min(count, room);

            Batch b = pool.Count > 0 ? pool.Pop() : new Batch();
            b.slots.Clear(); b.type = type; b.faction = faction; b.next = 0;
            float2 toCentre = map.Center - at;
            b.yaw = math.atan2(toCentre.y, toCentre.x);
            if (def.move == MoveClass.Air) SlotFinder.FindAir(map, at, count, def.radius * 5f, b.slots);
            else
            {
                bool naval = def.move == MoveClass.Naval;
                if (naval && !map.IsWater(at))
                {
                    pool.Push(b);
                    message = "Ships can only be spawned on water";
                    Log.Info("Test panel: " + def.name + " not spawned, the clicked point is on land");
                    return false;
                }
                // Invalid point for this type (water for ground units, shallows for ships): the nearest valid area is used.
                int layer = naval ? NavSystem.Naval : NavSystem.Ground;
                int cell = world.nav.NearestPassableCell(layer, at, 0);
                if (cell >= 0) world.nav.slots.Find(layer, cell, at, count, def.radius * Config.SlotSpacingFactor, b.slots);
            }
            if (b.slots.Count == 0)
            {
                pool.Push(b);
                message = "No room to spawn " + def.name + " here";
                return false;
            }
            pending[faction] += b.slots.Count;
            queue.Enqueue(b);
            message = "Spawning " + b.slots.Count + " x " + def.name + " for " + FactionName(faction);
            if (b.slots.Count < wanted)
            {
                message += wanted > room ? " (unit cap reached)" : " (no more room)";
                if (wanted > room) world.capReached = true;
            }
            Log.Info("Test panel: spawn " + b.slots.Count + " x " + def.name + " for " + FactionName(faction) + " at (" + (int)at.x + ", " + (int)at.y + ")" +
                     (b.slots.Count < wanted ? ", requested " + wanted : ""));
            return true;
        }

        bool SpawnBuilding(UnitType type, int faction, float2 at, out string message)
        {
            if (type == UnitType.Extractor)
            {
                // The tool also hands over the field, otherwise the Extractor could not exist there.
                int fi = world.fields.FieldAt(at, 45f);
                if (fi >= 0 && !world.fields.HasLiveExtractor(world.fields.all[fi])) world.fields.all[fi].owner = faction;
            }
            string reason;
            Building b = world.buildings.SpawnNear(type, faction, at, out reason);
            if (b == null)
            {
                message = reason;
                Log.Info("Test panel: " + Config.Def(type).name + " not spawned: " + reason);
                return false;
            }
            message = "Spawned " + Config.Def(type).name + " for " + FactionName(faction);
            Log.Info("Test panel: spawn " + Config.Def(type).name + " for " + FactionName(faction) + " at (" + (int)b.centre.x + ", " + (int)b.centre.y + ")");
            return true;
        }

        /// <summary>Creates up to Config.SpawnPerFrame queued units. Called once per frame.</summary>
        public void Update()
        {
            int budget = Config.SpawnPerFrame;
            while (budget > 0 && queue.Count > 0)
            {
                Batch b = queue.Peek();
                while (budget > 0 && b.next < b.slots.Count)
                {
                    world.SpawnUnit(b.type, b.faction, b.slots[b.next++], b.yaw);
                    pending[b.faction]--;
                    budget--;
                }
                if (b.next >= b.slots.Count) { queue.Dequeue(); pool.Push(b); }
            }
        }
    }
}
