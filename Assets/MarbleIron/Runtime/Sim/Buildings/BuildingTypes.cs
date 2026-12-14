using System;
using System.Collections.Generic;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>Which kind of housing a building type is (D23): houses for low-density zones, apartments for dense ones.</summary>
    public enum HousingDensity : byte { None = 0, Low = 1, Dense = 2 }

    /// <summary>
    /// What the simulation needs to know about a kind of building: its id (the model's name), the side of
    /// its square footprint in tiles, and its category. Work package 1.4 (first slice): placement only.
    /// Production, housing and construction costs arrive with 1.5–1.8.
    /// </summary>
    public sealed class BuildingType
    {
        public string Id { get; }
        /// <summary>Side of the square footprint, in tiles (1, 2 or 3).</summary>
        public int Footprint { get; }
        /// <summary>The art catalogue's category: residential, apartment, agriculture, industrial, civic.</summary>
        public string Category { get; }
        /// <summary>Housing kind, from the category: residential = houses (low), apartment = apartments (dense).</summary>
        public HousingDensity Density { get; }
        /// <summary>Housing level 1–4 from the model name's <c>_L#_</c> part; 0 for anything that isn't housing.</summary>
        public int Level { get; }
        public bool IsHousing => Density != HousingDensity.None;

        public BuildingType(string id, int footprint, string category)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Building type needs an id", nameof(id));
            if (footprint < 1 || footprint > 8) throw new ArgumentOutOfRangeException(nameof(footprint));
            Id = id; Footprint = footprint; Category = category ?? "";
            Density = Category == "residential" ? HousingDensity.Low : Category == "apartment" ? HousingDensity.Dense : HousingDensity.None;
            Level = Density == HousingDensity.None ? 0 : ParseLevel(id);
        }

        /// <summary>"res_2x2_L3_B_LCourt" → 3. Housing without a level in its name counts as level 1.</summary>
        public static int ParseLevel(string id)
        {
            foreach (var part in id.Split('_'))
                if (part.Length == 2 && part[0] == 'L' && part[1] >= '1' && part[1] <= '9') return part[1] - '0';
            return 1;
        }

        public override string ToString() => $"{Id} ({Footprint}×{Footprint})";
    }

    /// <summary>The building types this world knows, by id. Registered once when the world is created.</summary>
    public sealed class BuildingTypes
    {
        private readonly Dictionary<string, BuildingType> _byId = new Dictionary<string, BuildingType>(StringComparer.Ordinal);
        private readonly List<BuildingType> _all = new List<BuildingType>();

        public IReadOnlyList<BuildingType> All => _all;
        public int Count => _all.Count;

        public void Register(BuildingType type)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            if (_byId.ContainsKey(type.Id)) throw new ArgumentException("Building type registered twice: " + type.Id);
            _byId.Add(type.Id, type);
            _all.Add(type);
        }

        public bool TryGet(string id, out BuildingType type)
        {
            type = null;
            return id != null && _byId.TryGetValue(id, out type);
        }
    }
}
