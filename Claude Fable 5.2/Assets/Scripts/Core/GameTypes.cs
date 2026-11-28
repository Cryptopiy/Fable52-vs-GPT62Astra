using System;

namespace WarStrategy
{
    /// <summary>All entity types. Units first (0..12), then buildings (13..17). Order is used as array index everywhere.</summary>
    public enum UnitType : byte
    {
        MainRobot = 0, Tank = 1, Artillery = 2, Apc = 3, Infantry = 4, MobileAA = 5, Scout = 6,
        Fighter = 7, Bomber = 8, AirRecon = 9,
        Cruiser = 10, Destroyer = 11, Battleship = 12,
        GroundFactory = 13, AirFactory = 14, Shipyard = 15, Storage = 16, Extractor = 17
    }

    public static class Types
    {
        public const int UnitCount = 13;          // movable unit types
        public const int BuildingCount = 5;
        public const int Count = 18;
        public const int FirstBuilding = 13;
        public const int FactionCount = 2;
        public const int Player = 0;              // faction A (human, blue)
        public const int Enemy = 1;               // faction B (AI, red)

        public static bool IsBuilding(int type) { return type >= FirstBuilding; }
        public static bool IsBuilding(UnitType type) { return (int)type >= FirstBuilding; }
    }

    public enum MoveClass : byte { Ground = 0, Naval = 1, Air = 2, Static = 3 }

    /// <summary>What a unit counts as when somebody shoots at it.</summary>
    public enum TargetClass : byte { Ground = 0, Naval = 1, Air = 2 }

    [Flags]
    public enum TargetMask : byte { None = 0, Ground = 1, Naval = 2, Air = 4 }

    public enum ArmorType : byte { Infantry = 0, Light = 1, Medium = 2, Heavy = 3, Commander = 4, Structure = 5, Aircraft = 6, Ship = 7 }

    public enum DamageType : byte { AntiArmor = 0, SmallArms = 1, Explosive = 2, AntiAir = 3, NavalGun = 4, Missile = 5, Bomb = 6 }

    /// <summary>How a weapon delivers its damage.</summary>
    public enum ShotKind : byte
    {
        Hitscan = 0,   // instant hit, tracer effect only
        Shell = 1,     // fast straight projectile, optional splash
        Arc = 2,       // indirect ballistic arc aimed at a ground point
        Missile = 3,   // guided to the point where the target was at launch
        Bomb = 4       // dropped while flying over the target
    }

    public enum OrderType : byte
    {
        None = 0,        // idle: hold the anchor position, auto-acquire
        Move = 1,        // go, do not stop to fight
        AttackMove = 2,  // go, fight everything on the way
        Attack = 3,      // attack one specific unit
        Guard = 4,       // follow/defend a unit or stay near a position
        Patrol = 5,      // back and forth between points
        Hold = 6,        // never move, fire only at what is in range
        Build = 7        // Main Robot only: go to a site and construct
    }
}
