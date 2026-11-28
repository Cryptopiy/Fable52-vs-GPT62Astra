namespace WarStrategy
{
    public sealed partial class EnemyAI
    {
        /// <summary>World notification: an entity of any faction is about to be removed.</summary>
        public void OnEntityRemoved(int unit, int type, int faction)
        {
            if (faction != me || army == null) return;
            army.OnOwnUnitRemoved(unit);
        }

        /// <summary>World notification: a factory finished a unit.</summary>
        public void OnUnitProduced(int unit, int faction)
        {
            if (faction != me || army == null) return;
            army.Adopt(unit);
        }
    }
}
