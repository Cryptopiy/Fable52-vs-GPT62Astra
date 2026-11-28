using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Per-unit decision step, run in parallel for all units every tick:
    /// validates and (staggered) acquires targets, decides whether a weapon fires this tick and computes the velocity
    /// the unit wants (order state machine, flow-field following, chase / return). It only writes its own slot.
    /// Split over ThinkJob.cs (orders, surface movement), ThinkJob.Targeting.cs and ThinkJob.Air.cs.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public partial struct ThinkJob : IJobParallelFor
    {
        // --- static tables
        [ReadOnly] public NativeArray<UnitStats> stats;
        [ReadOnly] public NativeArray<float> dmgTable;
        // --- world state (read for any unit)
        [ReadOnly] public NativeArray<byte> alive, type, faction, visMask;
        [ReadOnly] public NativeArray<ushort> gen;
        [ReadOnly] public NativeArray<float2> pos, vel;
        [ReadOnly] public NativeArray<float> hp, yaw;
        [ReadOnly] public NativeArray<int> tgtStart, tgtItems, colStart, colItems;
        // --- flow fields
        [ReadOnly] public NativeArray<byte> tilePool, fieldState;
        [ReadOnly] public NativeArray<int> sectorTile;
        [ReadOnly] public NativeArray<float2> dirTable, fieldGoal;
        [ReadOnly] public NativeArray<byte> costGround, costNaval;
        // --- own slot, read / write
        public NativeArray<byte> flags, events, order, shot;
        [ReadOnly] public NativeArray<byte> queueCount;
        public NativeArray<float2> slot, anchor, desiredVel;
        public NativeArray<int> fieldId, orderUnit, target, targetB;
        public NativeArray<ushort> orderUnitGen, targetGen, targetBGen;
        public NativeArray<float> cdA, cdB, acquireT, stuckT, bestDist, airTimer;
        // --- parameters
        public float dt, mapSize, invCell;
        public int tick, navRes, resShift, sectorsPerSide, sectorCount;
        public int tgtRes, tgtStride, capacity, colRes;
        public float tgtInv, colInv;
        public byte passiveMask;     // bit f: units of faction f never fire or chase (test panel)

        public void Execute(int i)
        {
            if (alive[i] == 0) return;
            UnitStats S = stats[type[i]];
            events[i] = 0;
            shot[i] = 0;
            if (S.isBuilding != 0) return;                       // buildings neither move nor shoot

            int f = faction[i];
            float2 p = pos[i];
            bool passive = (passiveMask & (1 << f)) != 0;
            cdA[i] = math.max(cdA[i] - dt, 0f);
            cdB[i] = math.max(cdB[i] - dt, 0f);

            int ord = order[i];
            bool chaseAllowed = !passive && (ord == (int)OrderType.None || ord == (int)OrderType.AttackMove ||
                                             ord == (int)OrderType.Patrol || ord == (int)OrderType.Guard);

            // ---- targets
            int prevTgt = target[i];
            int tgt = prevTgt;
            if (!TargetOk(tgt, targetGen[i], S.a, f))
            {
                // Target destroyed or lost: look for the next one almost at once instead of waiting a full interval.
                if (tgt >= 0) acquireT[i] = math.min(acquireT[i], 0.05f + 0.15f * MapMath.Hash01((uint)(i * 17 + tick)));
                tgt = -1;
            }
            int tgtB = targetB[i];
            if (!TargetOk(tgtB, targetBGen[i], S.b, f)) tgtB = -1;

            if (ord == (int)OrderType.Attack)
            {
                // Explicit attack: the ordered unit is the only target while it can be seen.
                int ou = orderUnit[i];
                if (TargetOk(ou, orderUnitGen[i], S.a, f)) { tgt = ou; slot[i] = pos[ou]; }
                else tgt = -1;
            }
            else if (!passive && S.a.enabled != 0)
            {
                acquireT[i] -= dt;
                if (acquireT[i] <= 0f)
                {
                    // Jittered interval keeps the searches of a whole army spread over many ticks.
                    float jitter = 0.85f + 0.3f * MapMath.Hash01((uint)(i * 31 + tick));
                    acquireT[i] = (tgt >= 0 ? Config.RetargetInterval : Config.AcquireInterval) * jitter;
                    float range = chaseAllowed ? math.max(S.acquire, S.a.range) : S.a.range;
                    int best = Acquire(i, p, S, S.a, range, f);
                    if (best >= 0) tgt = best;
                    else if (tgt >= 0 && TargetDistance(p, tgt) > range) tgt = -1;
                }
            }
            if (passive) { tgt = -1; tgtB = -1; }
            // A new target needs a moment of aiming. This also keeps a whole group from firing one synchronised
            // volley at the same enemy and wasting most of it.
            if (tgt >= 0 && tgt != prevTgt)
                cdA[i] = math.max(cdA[i], MapMath.Hash01((uint)(i * 2654435 + tick * 97)) * math.min(S.a.reload, 0.8f));

            if (S.b.enabled != 0 && !passive && (tgtB < 0 || TargetDistance(p, tgtB) > S.b.range))
            {
                // Secondary weapon (Cruiser AA): scans on the same staggered rhythm, never moves the ship.
                tgtB = ((tick + i) % 8 == 0) ? Acquire(i, p, S, S.b, S.b.range, f) : -1;
            }

            target[i] = tgt; targetGen[i] = tgt >= 0 ? gen[tgt] : (ushort)0;
            targetB[i] = tgtB; targetBGen[i] = tgtB >= 0 ? gen[tgtB] : (ushort)0;

            // ---- fire
            // W-28: on a plain Move order a unit does not fight while it is under way; it returns fire when stationary.
            bool moveOnly = ord == (int)OrderType.Move || ord == (int)OrderType.Build;
            bool holdFire = moveOnly && math.lengthsq(vel[i]) > 0.25f;
            if (holdFire) tgtB = -1;
            byte fired = 0;
            if (!holdFire && (S.moveClass != (byte)MoveClass.Air || S.a.kind != (byte)ShotKind.Bomb))
            {
                if (tgt >= 0 && cdA[i] <= 0f && S.a.enabled != 0)
                {
                    float d = TargetDistance(p, tgt);
                    if (d <= S.a.range && d >= S.a.minRange) { fired |= 1; cdA[i] += S.a.reload; }
                }
            }
            if (tgtB >= 0 && cdB[i] <= 0f && TargetDistance(p, tgtB) <= S.b.range) { fired |= 2; cdB[i] += S.b.reload; }

            // ---- movement
            byte fl = flags[i];
            byte ev = 0;
            float2 want;
            if (S.moveClass == (byte)MoveClass.Air) want = ThinkAir(i, p, S, ord, tgt, chaseAllowed, ref fl, ref ev, ref fired);
            else want = ThinkSurface(i, p, S, ord, tgt, chaseAllowed, ref fl, ref ev);

            if (math.lengthsq(want) < 0.0004f) fl |= UF.Stationary; else fl = (byte)(fl & ~UF.Stationary);
            desiredVel[i] = want;
            flags[i] = fl;
            events[i] = ev;
            shot[i] = fired;
        }

        // ------------------------------------------------------------------ surface units (ground + naval)

        float2 ThinkSurface(int i, float2 p, in UnitStats S, int ord, int tgt, bool chaseAllowed, ref byte fl, ref byte ev)
        {
            bool engaging = (fl & UF.Engaging) != 0;
            float leash = S.acquire * Config.LeashFactor;

            switch ((OrderType)ord)
            {
                case OrderType.Hold:
                    return float2.zero;

                case OrderType.Move:
                case OrderType.Build:
                {
                    float2 want = FollowField(i, p, S, ref fl, ref ev, out bool arrived);
                    if (arrived) FinishMove(i, p, ord, ref fl, ref ev);
                    return want;
                }

                case OrderType.AttackMove:
                case OrderType.Patrol:
                {
                    if (tgt >= 0 && chaseAllowed)
                    {
                        if (!engaging) { fl |= UF.Engaging; anchor[i] = p; stuckT[i] = 0f; bestDist[i] = float.MaxValue; }
                        if (math.distance(p, anchor[i]) <= leash && !ChaseStuck(i, p, tgt)) return Engage(p, S, tgt);
                        DropTarget(i);
                    }
                    if (engaging)
                    {
                        // Back to the route: re-evaluate how to reach the slot from wherever the fight ended.
                        fl = (byte)(fl & ~(UF.Engaging | UF.DirectSeek));
                        stuckT[i] = 0f; bestDist[i] = float.MaxValue;
                    }
                    float2 want = FollowField(i, p, S, ref fl, ref ev, out bool arrived);
                    if (arrived) FinishMove(i, p, ord, ref fl, ref ev);
                    return want;
                }

                case OrderType.Attack:
                {
                    if (tgt < 0)
                    {
                        // Target dead or lost in the fog: finish at the last place it was seen.
                        int ou = orderUnit[i];
                        bool stillThere = ou >= 0 && alive[ou] != 0 && gen[ou] == orderUnitGen[i];
                        if (!stillThere || math.distance(p, slot[i]) < 18f) { FinishMove(i, p, ord, ref fl, ref ev); return float2.zero; }
                        return FollowField(i, p, S, ref fl, ref ev, out _);
                    }
                    float d = TargetDistance(p, tgt);
                    float direct = math.max(S.a.range * 1.25f, 70f);
                    if (d <= direct) return Engage(p, S, tgt);
                    // Far away: follow the field; ask for a fresh one when the target has moved away from its goal.
                    int fid = fieldId[i];
                    if ((tick + i) % 20 == 0 && (fid < 0 || math.distance(fieldGoal[fid], pos[tgt]) > 45f)) ev |= UE.NeedChase;
                    fl = (byte)(fl & ~UF.DirectSeek);
                    return FollowField(i, p, S, ref fl, ref ev, out _);
                }

                case OrderType.Guard:
                {
                    int ward = orderUnit[i];
                    float2 home = anchor[i];
                    if (ward >= 0)
                    {
                        if (alive[ward] == 0 || gen[ward] != orderUnitGen[i]) { BecomeIdle(i, p, ref fl); return float2.zero; }
                        home = pos[ward];
                        anchor[i] = home;
                    }
                    if (tgt >= 0 && chaseAllowed)
                    {
                        if (math.distance(p, home) <= leash && !ChaseStuck(i, p, tgt)) { fl |= UF.Engaging; return Engage(p, S, tgt); }
                        DropTarget(i);
                    }
                    fl = (byte)(fl & ~UF.Engaging);
                    float keep = ward >= 0 ? Config.GuardFollowDistance + stats[type[ward]].radius : 1.5f;
                    float dh = math.distance(p, home);
                    if (dh <= keep) { stuckT[i] = 0f; bestDist[i] = float.MaxValue; return float2.zero; }
                    if (ward >= 0 && dh > 90f)
                    {
                        // Ward is far: use a flow field to its position, refreshed while it keeps moving.
                        int fid = fieldId[i];
                        if ((tick + i) % 20 == 0 && (fid < 0 || math.distance(fieldGoal[fid], home) > 45f)) ev |= UE.NeedChase;
                        slot[i] = home;
                        fl = (byte)(fl & ~UF.DirectSeek);
                        return FollowField(i, p, S, ref fl, ref ev, out _);
                    }
                    return SeekPoint(i, p, S, home, keep * 0.8f);
                }

                default:    // OrderType.None: idle at the anchor
                {
                    if (tgt >= 0 && chaseAllowed)
                    {
                        if (!engaging) { fl |= UF.Engaging; stuckT[i] = 0f; bestDist[i] = float.MaxValue; }
                        if (math.distance(p, anchor[i]) <= leash && !ChaseStuck(i, p, tgt)) return Engage(p, S, tgt);
                        DropTarget(i);
                    }
                    if (engaging) { fl = (byte)(fl & ~UF.Engaging); stuckT[i] = 0f; bestDist[i] = float.MaxValue; }
                    return SeekPoint(i, p, S, anchor[i], 1.5f);
                }
            }
        }

        /// <summary>Moves into firing position: closer than 92 % of the range, never inside the minimum range.</summary>
        float2 Engage(float2 p, in UnitStats S, int tgt)
        {
            float2 to = pos[tgt] - p;
            float len = math.length(to);
            if (len < 0.01f) return float2.zero;
            float d = len - stats[type[tgt]].radius;
            if (d > S.a.range * 0.92f) return to / len * S.speed;
            if (d < S.a.minRange * 1.1f) return -to / len * S.speed;
            return float2.zero;
        }

        /// <summary>A chase that makes no progress for a while (target behind a lake or wall) is given up.</summary>
        bool ChaseStuck(int i, float2 p, int tgt)
        {
            float d = math.distance(p, pos[tgt]);
            if (d < bestDist[i] - 0.25f || vel[i].x * vel[i].x + vel[i].y * vel[i].y > 1f || d <= stats[type[i]].a.range)
            { bestDist[i] = math.min(bestDist[i], d); stuckT[i] = 0f; return false; }
            stuckT[i] += dt;
            return stuckT[i] > Config.StuckSeconds;
        }

        void DropTarget(int i)
        {
            target[i] = -1;
            acquireT[i] = 2.5f;                 // do not immediately pick the same unreachable target again
            stuckT[i] = 0f; bestDist[i] = float.MaxValue;
        }

        void BecomeIdle(int i, float2 p, ref byte fl)
        {
            order[i] = (byte)OrderType.None;
            anchor[i] = p; slot[i] = p;
            fieldId[i] = -1;
            fl = (byte)(fl & ~(UF.Arrived | UF.Engaging | UF.DirectSeek));
            stuckT[i] = 0f; bestDist[i] = float.MaxValue;
        }

        /// <summary>Current order is complete: continue with the queue (managed code) or become idle right here.</summary>
        void FinishMove(int i, float2 p, int ord, ref byte fl, ref byte ev)
        {
            if (ord == (int)OrderType.Build) { fl |= UF.Arrived; return; }     // the builder stays at the site
            if (queueCount[i] > 0 || ord == (int)OrderType.Patrol) { fl |= UF.Arrived; ev |= UE.OrderDone; return; }
            BecomeIdle(i, p, ref fl);
        }

        /// <summary>Straight-line steering to a nearby point with the same stuck rule as slot seeking.</summary>
        float2 SeekPoint(int i, float2 p, in UnitStats S, float2 goal, float tolerance)
        {
            float2 to = goal - p;
            float d = math.length(to);
            if (d <= tolerance) { stuckT[i] = 0f; bestDist[i] = float.MaxValue; return float2.zero; }
            if (d < bestDist[i] - 0.05f) { bestDist[i] = d; stuckT[i] = 0f; }
            else
            {
                stuckT[i] += dt;
                if (stuckT[i] > Config.StuckSeconds)
                {
                    // Cannot get back (obstacle in the way): this is the new home (W-52: never jitter in place).
                    anchor[i] = p; stuckT[i] = 0f; bestDist[i] = float.MaxValue;
                    return float2.zero;
                }
            }
            return to / d * math.min(S.speed, d * 4f);
        }

        /// <summary>
        /// Follows the shared flow field of the current order towards the group destination and switches to a
        /// straight approach of the personal slot once the unit is as close to the destination as its slot is.
        /// </summary>
        float2 FollowField(int i, float2 p, in UnitStats S, ref byte fl, ref byte ev, out bool arrived)
        {
            arrived = false;
            if ((fl & UF.Arrived) != 0) return SeekPoint(i, p, S, slot[i], 1.5f);

            float2 s = slot[i];
            float ds = math.distance(p, s);
            if (ds <= Config.ArrivalSlack) { arrived = true; return float2.zero; }

            int fid = fieldId[i];
            bool direct = (fl & UF.DirectSeek) != 0 || fid < 0;
            if (!direct)
            {
                byte st = fieldState[fid];
                if (st == FlowFieldSystem.StateDead) { slot[i] = p; arrived = true; return float2.zero; }
                if (st != FlowFieldSystem.StateReady) return float2.zero;            // path still being computed
                float2 g = fieldGoal[fid];
                if (ds < 24f || math.distance(p, g) <= math.distance(s, g) + 12f) direct = true;
                else
                {
                    int cx = math.clamp((int)(p.x * invCell), 0, navRes - 1), cz = math.clamp((int)(p.y * invCell), 0, navRes - 1);
                    int cell = cz * navRes + cx;
                    int tile = sectorTile[fid * sectorCount + (cz >> 5) * sectorsPerSide + (cx >> 5)];
                    byte dir = tile < 0 ? FlowDir.None : tilePool[tile * 1024 + ((cz & 31) << 5) + (cx & 31)];
                    if (dir == FlowDir.Goal) direct = true;
                    else if (dir == FlowDir.None)
                    {
                        // Outside the corridor (pushed away, or the route changed). Ask for an extension when standing
                        // on passable ground; a unit inside an obstacle is first pushed out by the move job.
                        bool free = (S.moveClass == (byte)MoveClass.Naval ? costNaval[cell] : costGround[cell]) != 0;
                        if (free && (tick + i) % 4 == 0) ev |= UE.NeedPath;
                        return float2.zero;
                    }
                    else return dirTable[dir] * S.speed;
                }
                fl |= UF.DirectSeek;
                bestDist[i] = float.MaxValue; stuckT[i] = 0f;
            }

            if (ds < bestDist[i] - 0.05f) { bestDist[i] = ds; stuckT[i] = 0f; }
            else
            {
                stuckT[i] += dt;
                if (stuckT[i] > Config.StuckSeconds) { slot[i] = p; arrived = true; return float2.zero; }   // settle (W-52)
            }
            return (s - p) / ds * math.min(S.speed, ds * 4f);
        }
    }
}
