using Unity.Mathematics;

namespace WarStrategy
{
    public partial struct ThinkJob
    {
        /// <summary>
        /// Aircraft never stop (W-25): the returned velocity is only a heading wish, the move job flies at cruise speed
        /// with a limited turn rate. Idle aircraft circle their anchor, bombers fly bombing runs, fighters pursue.
        /// </summary>
        float2 ThinkAir(int i, float2 p, in UnitStats S, int ord, int tgt, bool chaseAllowed, ref byte fl, ref byte ev, ref byte fired)
        {
            float2 fwd = new float2(math.cos(yaw[i]), math.sin(yaw[i]));
            float turnRadius = S.speed / math.max(S.turnRate, 0.01f);
            float loiterR = math.max(Config.LoiterRadius, turnRadius * 1.15f);
            float arriveR = turnRadius * 1.2f + 10f;
            float leash = S.acquire * Config.LeashFactor + 150f;
            bool engaging = (fl & UF.Engaging) != 0;

            // Straight egress after a bomb drop, or to open up distance for the next run.
            if (airTimer[i] > 0f) { airTimer[i] -= dt; return fwd * S.speed; }

            switch ((OrderType)ord)
            {
                case OrderType.Attack:
                {
                    if (tgt < 0)
                    {
                        int ou = orderUnit[i];
                        bool stillThere = ou >= 0 && alive[ou] != 0 && gen[ou] == orderUnitGen[i];
                        if (!stillThere || math.distance(p, slot[i]) < arriveR) { anchor[i] = p; FinishMove(i, p, ord, ref fl, ref ev); return fwd * S.speed; }
                        return Toward(p, slot[i], S.speed, fwd);
                    }
                    return AirAttack(i, p, S, tgt, fwd, turnRadius, ref fired);
                }

                case OrderType.Move:
                case OrderType.Build:
                case OrderType.AttackMove:
                case OrderType.Patrol:
                {
                    bool fights = ord == (int)OrderType.AttackMove || ord == (int)OrderType.Patrol;
                    if (fights && tgt >= 0 && chaseAllowed)
                    {
                        if (!engaging) { fl |= UF.Engaging; anchor[i] = p; }
                        if (math.distance(p, anchor[i]) <= leash) return AirAttack(i, p, S, tgt, fwd, turnRadius, ref fired);
                        target[i] = -1; acquireT[i] = 2.5f;
                    }
                    fl = (byte)(fl & ~UF.Engaging);
                    if ((fl & UF.Arrived) != 0) return Loiter(p, slot[i], loiterR, S.speed);
                    if (math.distance(p, slot[i]) <= arriveR)
                    {
                        float2 at = slot[i];
                        FinishMove(i, p, ord, ref fl, ref ev);
                        // FinishMove parks idle units at their position; aircraft circle the ordered point instead.
                        if (order[i] == (byte)OrderType.None) { anchor[i] = at; slot[i] = at; }
                        return Loiter(p, at, loiterR, S.speed);
                    }
                    return Toward(p, slot[i], S.speed, fwd);
                }

                case OrderType.Guard:
                {
                    int ward = orderUnit[i];
                    float2 home = anchor[i];
                    if (ward >= 0)
                    {
                        if (alive[ward] == 0 || gen[ward] != orderUnitGen[i]) { BecomeIdle(i, p, ref fl); return fwd * S.speed; }
                        home = pos[ward];
                        anchor[i] = home;
                    }
                    if (tgt >= 0 && chaseAllowed)
                    {
                        if (math.distance(p, home) <= leash) { fl |= UF.Engaging; return AirAttack(i, p, S, tgt, fwd, turnRadius, ref fired); }
                        target[i] = -1; acquireT[i] = 2.5f;
                    }
                    fl = (byte)(fl & ~UF.Engaging);
                    return Loiter(p, home, loiterR, S.speed);
                }

                case OrderType.Hold:
                    return Loiter(p, anchor[i], loiterR, S.speed);

                default:
                {
                    if (tgt >= 0 && chaseAllowed)
                    {
                        if (math.distance(p, anchor[i]) <= leash) { fl |= UF.Engaging; return AirAttack(i, p, S, tgt, fwd, turnRadius, ref fired); }
                        target[i] = -1; acquireT[i] = 2.5f;
                    }
                    fl = (byte)(fl & ~UF.Engaging);
                    return Loiter(p, anchor[i], loiterR, S.speed);
                }
            }
        }

        static float2 Toward(float2 p, float2 goal, float speed, float2 fwd)
        {
            float2 to = goal - p;
            float d = math.length(to);
            return d > 0.01f ? to / d * speed : fwd * speed;
        }

        /// <summary>Circle a point counter-clockwise, spiralling onto the circle from inside or outside.</summary>
        static float2 Loiter(float2 p, float2 c, float radius, float speed)
        {
            float2 r = p - c;
            float d = math.length(r);
            if (d > radius * 1.8f) return -r / d * speed;
            float2 rhat = d > 0.01f ? r / d : new float2(1f, 0f);
            float2 dir = new float2(-rhat.y, rhat.x) + rhat * ((radius - d) / radius);
            return math.normalize(dir) * speed;
        }

        float2 AirAttack(int i, float2 p, in UnitStats S, int tgt, float2 fwd, float turnRadius, ref byte fired)
        {
            float2 tp = pos[tgt];
            float2 to = tp - p;
            float dist = math.length(to);
            if (S.a.kind != (byte)ShotKind.Bomb) return dist > 0.01f ? to / dist * S.speed : fwd * S.speed;   // fighter: pure pursuit

            // Bombing run (W-20 table): release when the bomb's predicted impact point is on the target, then fly on.
            float2 v = fwd * S.speed;
            float2 impact = p + v * Config.BombFallTime;
            float tolerance = math.max(10f, stats[type[tgt]].radius * 0.8f);
            if (cdA[i] <= 0f && math.distance(impact, tp) <= tolerance)
            {
                fired |= 1;
                cdA[i] = S.a.reload;
                airTimer[i] = 2.0f;
                return v;
            }
            // Target inside the turning circle and off the nose: an aircraft would orbit it forever, so extend first.
            float cosOff = dist > 0.1f ? math.dot(fwd, to / dist) : 1f;
            if (dist < turnRadius * 2.4f && cosOff < 0.6f) { airTimer[i] = 1.6f; return v; }
            return dist > 0.01f ? to / dist * S.speed : v;
        }
    }
}
