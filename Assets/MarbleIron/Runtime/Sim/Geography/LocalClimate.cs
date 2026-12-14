using System;

namespace MarbleIron.Sim.Geography
{
    /// <summary>
    /// The climate of the settlement's cell on the world map (D32), handed to the local map so the settlement takes
    /// its biome (owner, 2026-12-14): the biome thins or thickens the forest, shifts soil fertility and stone,
    /// and shifts crop and herd yields (Food.Climate). Presentation tints the ground by it.
    /// All effects are PROVISIONAL first guesses. Null anywhere means "no world map": the local map is generated
    /// exactly as before, so its pinned hash is unchanged.
    /// </summary>
    public sealed class LocalClimate
    {
        /// <summary>The land cover of the settlement's cell on the world map.</summary>
        public MapTerrain Biome { get; }
        /// <summary>0 (cold north) to 100 (hot south), from the world map.</summary>
        public int Temperature { get; }
        /// <summary>0 (desert) to 100 (wet), from the world map.</summary>
        public int Moisture { get; }

        public LocalClimate(MapTerrain biome, int temperature, int moisture)
        {
            if (WorldMap.IsWaterKind(biome)) biome = MapTerrain.Plains;
            Biome = biome;
            Temperature = Math.Max(0, Math.Min(100, temperature));
            Moisture = Math.Max(0, Math.Min(100, moisture));
        }

        /// <summary>The climate of a world map cell.</summary>
        public static LocalClimate At(WorldMap map, int x, int y) =>
            new LocalClimate(map.Terrain(x, y), map.Temperature(x, y), map.Moisture(x, y));

        /// <summary>Added to every land tile's fertility (before clamping to 0–100).</summary>
        public int FertilityOffset
        {
            get
            {
                int b = Biome switch
                {
                    MapTerrain.Plains => 8,
                    MapTerrain.Forest => -3,
                    MapTerrain.Scrub => -12,
                    MapTerrain.Hills => -8,
                    MapTerrain.Mountains => -12,
                    MapTerrain.Desert => -35,
                    MapTerrain.Wetland => 4,
                    _ => 0,
                };
                return b + (Moisture - 50) / 5;
            }
        }

        /// <summary>
        /// Trees on a land tile (0–4) after the biome: denser in forest, thinner on grassland and scrub, and in
        /// desert only by fresh water (an oasis or a river's green strip).
        /// </summary>
        public int AdjustTrees(int trees, int tilesToFreshWater)
        {
            switch (Biome)
            {
                case MapTerrain.Forest: return trees + 1;
                case MapTerrain.Grassland: return trees - 1;
                case MapTerrain.Scrub: return trees - 2;
                case MapTerrain.Desert: return tilesToFreshWater <= 3 ? Math.Min(trees, 2) : 0;
                default: return trees;
            }
        }

        /// <summary>True where bare stony ground is commoner than usual: hills, scrub, mountains and desert.</summary>
        public bool Stony => Biome == MapTerrain.Hills || Biome == MapTerrain.Scrub || Biome == MapTerrain.Mountains || Biome == MapTerrain.Desert;

        public string Describe()
        {
            string temp = Temperature < 40 ? "cool" : Temperature < 62 ? "mild" : "hot";
            string wet = Moisture < 25 ? "arid" : Moisture < 45 ? "dry" : Moisture < 65 ? "temperate" : "wet";
            return WorldMap.TerrainName(Biome) + ", " + temp + " and " + wet;
        }
    }
}
