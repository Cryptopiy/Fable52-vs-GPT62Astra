using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Resource bank of both factions (W-26, W-41, W-43). Income comes from finished Extractors standing on fields the
    /// faction owns, plus a small reactor income of the Main Robot. Income above the capacity is lost ("FULL").
    /// </summary>
    public sealed class Economy
    {
        readonly World world;
        public readonly float[] bank = new float[Types.FactionCount];
        public readonly int[] capacity = new int[Types.FactionCount];
        public readonly float[] incomePerSecond = new float[Types.FactionCount];
        public readonly float[] totalIncome = new float[Types.FactionCount];
        public readonly float[] totalSpent = new float[Types.FactionCount];
        public readonly bool[] full = new bool[Types.FactionCount];
        public readonly int[] extractors = new int[Types.FactionCount];     // producing Extractors
        public readonly int[] storages = new int[Types.FactionCount];       // finished Storages

        public Economy(World world)
        {
            this.world = world;
            for (int f = 0; f < Types.FactionCount; f++)
            {
                bank[f] = Config.StartResources;
                capacity[f] = Config.BaseBankCapacity;
            }
        }

        public bool CanAfford(int faction, int cost) { return bank[faction] >= cost; }

        public bool TrySpend(int faction, int cost)
        {
            if (bank[faction] < cost) return false;
            bank[faction] -= cost;
            totalSpent[faction] += cost;
            return true;
        }

        /// <summary>Full refund of a cancelled construction or production item (W-42). Never clamped: it is the player's money.</summary>
        public void Refund(int faction, int cost)
        {
            bank[faction] += cost;
            totalSpent[faction] -= cost;
        }

        /// <summary>
        /// Test panel "Add resources": a test tool, so the full amount is credited even above the capacity
        /// (the HUD then shows FULL and normal income is lost until the bank is spent down).
        /// </summary>
        public void Grant(int faction, int amount)
        {
            bank[faction] += amount;
        }

        /// <summary>Capacity follows the finished Storages; when it shrinks, resources above it are lost at once (W-43).</summary>
        public void RecomputeCapacity()
        {
            for (int f = 0; f < Types.FactionCount; f++)
            {
                int old = capacity[f];
                capacity[f] = Config.BaseBankCapacity + storages[f] * Config.StorageCapacity;
                if (capacity[f] < old && bank[f] > capacity[f]) bank[f] = capacity[f];
            }
        }

        public void Tick()
        {
            for (int f = 0; f < Types.FactionCount; f++)
            {
                float rate = extractors[f] * Config.ExtractorIncome + (world.mainRobot[f] >= 0 ? Config.MainRobotIncome : 0f);
                incomePerSecond[f] = rate;
                float gain = rate * Config.SimDt;
                float room = capacity[f] - bank[f];
                if (gain > room)
                {
                    // The bank never overflows silently: the surplus is lost and the HUD shows FULL.
                    gain = math.max(0f, room);
                    full[f] = true;
                }
                else full[f] = bank[f] + gain >= capacity[f] - 0.01f;
                bank[f] += gain;
                totalIncome[f] += gain;
            }
        }
    }
}
