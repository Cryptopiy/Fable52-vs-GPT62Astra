using System;
using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Blittable copy of a WeaponDef for Burst jobs.</summary>
    public struct WeaponStats
    {
        public float damage, reload, range, minRange, splash, speed;
        public byte damageType, kind, targets, enabled;
    }

    /// <summary>Blittable copy of a UnitDef for Burst jobs.</summary>
    public struct UnitStats
    {
        public float hp, speed, turnRate, radius, vision, acquire, altitude, value;
        public byte moveClass, targetClass, armor, airPriority, isBuilding;
        public byte attackMask;      // target classes this unit can hit with any weapon ("can it attack me?", W-29 rule 1)
        public WeaponStats a, b;
    }

    /// <summary>Config baked into native arrays once per match so jobs never touch managed data.</summary>
    public sealed class SimTables : IDisposable
    {
        public NativeArray<UnitStats> stats;       // indexed by UnitType
        public NativeArray<float> damageTable;     // [damageType * ArmorTypeCount + armor]

        public SimTables()
        {
            stats = new NativeArray<UnitStats>(Types.Count, Allocator.Persistent);
            for (int t = 0; t < Types.Count; t++)
            {
                UnitDef d = Config.Units[t];
                var s = new UnitStats
                {
                    hp = d.hp, speed = d.speed, turnRate = math.radians(d.turnRate), radius = d.radius, vision = d.vision, acquire = d.acquire,
                    altitude = d.altitude, value = d.cost, moveClass = (byte)d.move, targetClass = (byte)d.targetClass, armor = (byte)d.armor,
                    airPriority = (byte)d.airPriority, isBuilding = (byte)(Types.IsBuilding(t) ? 1 : 0),
                    a = Bake(d.weaponA), b = Bake(d.weaponB)
                };
                s.attackMask = (byte)(s.a.targets | s.b.targets);
                stats[t] = s;
            }
            damageTable = new NativeArray<float>(Config.DamageTypeCount * Config.ArmorTypeCount, Allocator.Persistent);
            for (int dt = 0; dt < Config.DamageTypeCount; dt++)
                for (int ar = 0; ar < Config.ArmorTypeCount; ar++)
                    damageTable[dt * Config.ArmorTypeCount + ar] = Config.DamageTable[dt, ar];
        }

        static WeaponStats Bake(WeaponDef w)
        {
            return new WeaponStats
            {
                damage = w.damage, reload = w.reload, range = w.range, minRange = w.minRange, splash = w.splash, speed = w.projectileSpeed,
                damageType = (byte)w.damageType, kind = (byte)w.kind, targets = (byte)(w.Enabled ? w.targets : TargetMask.None), enabled = (byte)(w.Enabled ? 1 : 0)
            };
        }

        public float Multiplier(DamageType dt, ArmorType armor) { return damageTable[(int)dt * Config.ArmorTypeCount + (int)armor]; }

        public void Dispose()
        {
            stats.Dispose();
            damageTable.Dispose();
        }
    }
}
