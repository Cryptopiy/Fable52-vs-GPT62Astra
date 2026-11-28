using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>A validated building site.</summary>
    public struct Footprint
    {
        public int x0, z0, x1, z1;   // nav cells, inclusive
        public float2 centre;
        public float height;         // ground level the building stands on
        public int field;            // Extractor: field index, otherwise -1
        public float2 exit;          // where produced units appear
    }

    public sealed partial class BuildingSystem
    {
        const float MaxRise = 4f;    // "flat enough": height difference allowed under a footprint, metres

        /// <summary>
        /// Placement rules (W-37): flat ground, not on obstacles, not on water (Shipyard: must straddle the shore),
        /// not in unexplored fog, not overlapping buildings or fields (Extractor: exactly on a field the faction owns).
        /// The same function validates the player's ghost, the AI's sites and the test panel.
        /// </summary>
        public bool CanPlace(UnitType type, int faction, float2 pos, bool checkFog, out Footprint fp, out string reason)
        {
            fp = default;
            fp.field = -1;
            MapData map = world.map;
            UnitDef def = Config.Def(type);
            int N = map.navRes, w = def.footX, h = def.footZ;

            if (world.buildingCount[faction] >= Config.MaxBuildingsPerFaction) { reason = "Building cap reached (" + Config.MaxBuildingsPerFaction + ")"; return false; }

            int x0, z0;
            if (type == UnitType.Extractor)
            {
                int fi = world.fields.FieldAt(pos, 30f);
                if (fi < 0) { reason = "Cannot build here: an Extractor needs a resource field"; return false; }
                FieldSystem.Field f = world.fields.all[fi];
                if (f.owner != faction) { reason = "Cannot build here: capture the field first"; return false; }
                if (world.fields.HasLiveExtractor(f)) { reason = "Cannot build here: the field already has an Extractor"; return false; }
                fp.field = fi;
                x0 = map.CellX(f.pos.x) - w / 2;
                z0 = map.CellZ(f.pos.y) - h / 2;
            }
            else
            {
                x0 = (int)math.round(pos.x * map.invCell - w * 0.5f);
                z0 = (int)math.round(pos.y * map.invCell - h * 0.5f);
            }
            int x1 = x0 + w - 1, z1 = z0 + h - 1;
            if (x0 < 3 || z0 < 3 || x1 > N - 4 || z1 > N - 4) { reason = "Cannot build here: outside the map"; return false; }
            fp.x0 = x0; fp.z0 = z0; fp.x1 = x1; fp.z1 = z1;
            fp.centre = new float2((x0 + w * 0.5f) * map.cell, (z0 + h * 0.5f) * map.cell);

            // Other buildings (one cell of clearance). Checked against the list because nav edits are applied a few frames late.
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                if (x0 <= b.x1 + 1 && x1 >= b.x0 - 1 && z0 <= b.z1 + 1 && z1 >= b.z0 - 1) { reason = "Cannot build here: too close to another building"; return false; }
            }
            if (type != UnitType.Extractor)
            {
                float keep = math.max(w, h) * 0.5f * map.cell + 16f;
                if (world.fields.FieldAt(fp.centre, keep) >= 0) { reason = "Cannot build here: resource field"; return false; }
            }

            bool shipyard = type == UnitType.Shipyard;
            int land = 0, water = 0;
            float lo = float.MaxValue, hi = float.MinValue, sum = 0f;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    byte fl = map.navGround[z * N + x];
                    if ((fl & (NavFlag.Slope)) != 0) { reason = "Cannot build here: ground too steep"; return false; }
                    if ((fl & (NavFlag.Tree | NavFlag.Rock)) != 0) { reason = "Cannot build here: trees or rocks in the way"; return false; }
                    if ((fl & (NavFlag.Building | NavFlag.Sealed | NavFlag.Edge)) != 0) { reason = "Cannot build here: blocked"; return false; }
                    if ((fl & NavFlag.Water) != 0)
                    {
                        if (!shipyard) { reason = "Cannot build here: water"; return false; }
                        water++;
                        continue;
                    }
                    land++;
                    int hiIdx = z * map.hRes + x;
                    for (int k = 0; k < 4; k++)
                    {
                        float hh = map.heights[hiIdx + (k & 1) + (k >> 1) * map.hRes];
                        lo = math.min(lo, hh); hi = math.max(hi, hh);
                    }
                    sum += map.heights[hiIdx];
                }
            if (land > 0 && hi - lo > MaxRise) { reason = "Cannot build here: ground not flat enough"; return false; }
            fp.height = land > 0 ? math.max(sum / land, 0.4f) : 0.4f;

            if (shipyard)
            {
                int total = w * h;
                if (water * 5 < total || land * 4 < total) { reason = "Cannot build here: a Shipyard must straddle the shore (part land, part water)"; return false; }
                if (!FindNavalExit(fp, out fp.exit)) { reason = "Cannot build here: no navigable water next to the Shipyard"; return false; }
            }
            else if (type == UnitType.AirFactory) fp.exit = fp.centre;
            else fp.exit = GroundExit(fp);

            if (checkFog && !(faction == Types.Player && world.fog.revealPlayer))
            {
                // W-37: never inside unexplored fog (centre and the four corners must have been seen).
                FogSystem fog = world.fog;
                float2 a = new float2(x0 * map.cell, z0 * map.cell), c = new float2((x1 + 1) * map.cell, (z1 + 1) * map.cell);
                bool ok = fog.IsExplored(faction, fp.centre) && fog.IsExplored(faction, a) && fog.IsExplored(faction, c) &&
                          fog.IsExplored(faction, new float2(a.x, c.y)) && fog.IsExplored(faction, new float2(c.x, a.y));
                if (!ok) { reason = "Cannot build here: unexplored territory"; return false; }
            }
            reason = null;
            return true;
        }

        /// <summary>Nearest navigable cell outside the footprint that belongs to a real body of water.</summary>
        bool FindNavalExit(in Footprint fp, out float2 exit)
        {
            MapData map = world.map;
            NavLayer L = world.nav.naval;
            int N = map.navRes;
            int cx = (fp.x0 + fp.x1 + 1) / 2, cz = (fp.z0 + fp.z1 + 1) / 2;
            const int reach = 18;        // 88 m
            float best = float.MaxValue; exit = fp.centre;
            for (int z = math.max(1, cz - reach); z <= math.min(N - 2, cz + reach); z++)
                for (int x = math.max(1, cx - reach); x <= math.min(N - 2, cx + reach); x++)
                {
                    if (x >= fp.x0 - 1 && x <= fp.x1 + 1 && z >= fp.z0 - 1 && z <= fp.z1 + 1) continue;
                    int c = z * N + x;
                    if (L.cost[c] == 0) continue;
                    int comp = L.ComponentOfCell(c);
                    if (comp == 0 || L.compSize[comp] < 300) continue;
                    float d = math.distancesq(new float2(x, z), new float2(cx, cz));
                    if (d < best) { best = d; exit = map.CellCenter(x, z); }
                }
            return best < float.MaxValue;
        }

        /// <summary>Exit of a land factory: just outside the footprint on the side facing the middle of the map.</summary>
        float2 GroundExit(in Footprint fp)
        {
            MapData map = world.map;
            float2 dir = math.normalizesafe(map.Center - fp.centre, new float2(1f, 0f));
            float half = (fp.x1 - fp.x0 + 1) * map.cell * 0.5f;
            float2 p = fp.centre + dir * (half * 1.45f + 10f);
            int cell = world.nav.NearestPassableCell(NavSystem.Ground, p, 0);
            return cell >= 0 ? map.CellCenter(cell) : p;
        }

        /// <summary>
        /// Test panel: a building at the nearest valid site to the clicked point (spiral search), free and finished.
        /// </summary>
        public Building SpawnNear(UnitType type, int faction, float2 pos, out string reason)
        {
            Footprint fp;
            reason = null;
            float step = world.map.cell * 2f;
            for (int ring = 0; ring <= 40; ring++)
            {
                for (int k = 0; k < math.max(1, ring * 8); k++)
                {
                    float a = k * (math.PI * 2f / math.max(1, ring * 8));
                    float2 p = pos + new float2(math.cos(a), math.sin(a)) * (ring * step);
                    if (!world.map.InMap(p)) continue;
                    string why;
                    if (CanPlace(type, faction, p, false, out fp, out why)) return Create(type, faction, fp, true);
                    if (ring == 0) reason = why;
                }
                // An Extractor only fits on its field: no point in searching further away.
                if (type == UnitType.Extractor) break;
            }
            if (reason == null) reason = "Cannot build here";
            return null;
        }
    }
}
