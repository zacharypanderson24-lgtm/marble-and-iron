using MarbleIron.Core;
using MarbleIron.Sim.Buildings;
using MarbleIron.Sim.Economy;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim
{
    /// <summary>
    /// All persistent simulation state for one campaign. Presentation reads it (and its change stamps)
    /// but never writes it: changes go through <see cref="ICommand"/>s and scheduled tasks.
    /// </summary>
    public sealed class World
    {
        /// <summary>The campaign seed. Every procedural result is derived from it.</summary>
        public ulong Seed { get; }

        /// <summary>The day the next tick will simulate.</summary>
        public GameDate Date { get; internal set; }

        /// <summary>Number of ticks simulated. Presentation compares it to see whether anything changed.</summary>
        public long Revision { get; internal set; }

        /// <summary>The local map of the player's settlement. Null only in bare test worlds.</summary>
        public TerrainMap Terrain { get; }

        /// <summary>The kinds of building that can be placed. Registered by whoever creates the world (the art catalogue in Unity).</summary>
        public BuildingTypes BuildingTypes { get; } = new BuildingTypes();

        /// <summary>Buildings on the local map. Null only in bare test worlds without terrain.</summary>
        public BuildingRegistry Buildings { get; }

        /// <summary>Roads on the local map. Null only in bare test worlds without terrain.</summary>
        public RoadMap Roads { get; }

        /// <summary>Walls, gates, towers and ditches (D36). Null only in bare test worlds without terrain.</summary>
        public WallMap Walls { get; }

        /// <summary>What each tile is zoned for. Null only in bare test worlds without terrain.</summary>
        public ZoneMap Zones { get; }

        /// <summary>Farmland and quarry ground worked from farmhouses and quarries. Null only in bare test worlds without terrain.</summary>
        public Farmland Farmland { get; }

        /// <summary>Homes growing on zoned land. Null only in bare test worlds without terrain.</summary>
        public Housing Housing { get; }

        /// <summary>People by class, their demand for homes, and the monthly history. Null only in bare test worlds without terrain.</summary>
        public Population Population { get; }

        /// <summary>Who works where: places at every workplace filled from the population by class (D53). Null only in bare test worlds without terrain.</summary>
        public Jobs Jobs { get; }

        /// <summary>Aqueduct tiles (D50). Null only in bare test worlds without terrain.</summary>
        public AqueductMap Aqueducts { get; }

        /// <summary>Spring houses, aqueducts, cisterns and fountains: the Roman water supply (D50). Null only in bare test worlds without terrain.</summary>
        public WaterSupply Water { get; }

        /// <summary>Fountains, markets, temples and the rest reaching homes; goods handed out and taxes (D47). Null only in bare test worlds without terrain.</summary>
        public Services Services { get; }

        /// <summary>Ores, stone, marble, clay and salt in the ground (D27). Null only in bare test worlds without terrain.</summary>
        public DepositMap Deposits { get; }

        /// <summary>Mines and quarries digging deposits into the stockpile. Null only in bare test worlds without terrain.</summary>
        public Extraction Extraction { get; }

        /// <summary>Lumberyards felling trees into lumber (D29). Null only in bare test worlds without terrain.</summary>
        public Forestry Forestry { get; }

        /// <summary>Workshops turning one good into another, starting with sawmills (D29). Null only in bare test worlds without terrain.</summary>
        public Workshops Workshops { get; }

        /// <summary>Crops, herds, fishing and the food people eat (D28). Null only in bare test worlds without terrain.</summary>
        public Food.FoodSupply Food { get; }

        /// <summary>What the settlement knows and is researching (D34). Null only in bare test worlds without terrain.</summary>
        public Tech.Research Research { get; }

        /// <summary>Formations, recruitment, pay and the siege train (D33). Null only in bare test worlds without terrain.</summary>
        public Military.Army Army { get; }

        /// <summary>Important people: the council, governors and generals (D42). Null only in bare test worlds without terrain.</summary>
        public People.Court Court { get; }

        /// <summary>The raid or siege being fought now, or null (D37). While it lasts the city's days stand still.</summary>
        public Combat.Battle Battle { get; internal set; }

        /// <summary>Who holds each tile: yours, or the besiegers' during a siege (D45). Null only without a map.</summary>
        public ControlMap Control { get; }

        /// <summary>The army besieging the settlement now, or null (D45).</summary>
        public Combat.Siege Siege { get; internal set; }
        /// <summary>Why the last siege ended, for a message; null if none has.</summary>
        public string LastSiegeEnded { get; internal set; }

        /// <summary>Armies sent against other settlements (D39). Null without an army.</summary>
        public Military.Expeditions Expeditions { get; }
        /// <summary>The greater world map around the settlement (D32). Null only in bare test worlds.</summary>
        public Geography.WorldMap Map { get; }

        /// <summary>Settlements and realms on the world map (D35). Null when there is no world map.</summary>
        public Geography.WorldPolitics Politics { get; }

        /// <summary>Rival realms that go to war, march on you, trade and ally by their personalities (D51). Null without a world map or a local map.</summary>
        public Geography.RivalRealms Rivals { get; }
        /// <summary>The settlements of your realm: their orders, contentment and governors' loyalty (D52). Null without a world map.</summary>
        public Geography.Provinces Provinces { get; }

        /// <summary>How much of each kind of resource the settlement can keep (D38). Null only in bare test worlds without terrain.</summary>
        public Storage Storage { get; }
        /// <summary>Markets, caravans, ships and trade routes (D40, D41). Null without terrain or a world map.</summary>
        public Trade.TradeSystem Trade { get; }

        /// <summary>Road tiles ordered and not laid yet (packed y &lt;&lt; 32 | x), so a building ordered beside them is accepted (D48).</summary>
        internal System.Collections.Generic.HashSet<long> PlannedRoads { get; } = new System.Collections.Generic.HashSet<long>();
        /// <summary>Aqueduct tiles ordered and not laid yet, so a fountain or cistern ordered beside them is accepted (D50).</summary>
        internal System.Collections.Generic.HashSet<long> PlannedAqueducts { get; } = new System.Collections.Generic.HashSet<long>();

        /// <summary>
        /// A building is at work: a road touches it (D48) and the besiegers hold none of its ground (D45, D50).
        /// Farms, herds, fishing, mines, workshops and services all stop on lost ground until it is retaken.
        /// </summary>
        public bool Usable(Buildings.Building b) =>
            Roads != null && Roads.Touches(b) && (Control == null || !Control.AnyEnemy(b.Origin.X, b.Origin.Y, b.Footprint));

        /// <summary>The settlement's stores of every resource. Never null.</summary>
        public Stockpile Stockpile { get; } = new Stockpile();

        public World(ulong seed, TerrainMap terrain = null, Geography.WorldMap map = null)
        {
            Seed = seed;
            Date = GameDate.Start;
            Terrain = terrain;
            Map = map;
            if (map != null)
            {
                Politics = Geography.WorldPoliticsGenerator.Generate(seed, map);
                Provinces = new Geography.Provinces(this);
            }
            if (terrain != null)
            {
                Roads = new RoadMap(terrain);
                Buildings = new BuildingRegistry(terrain, Roads);
                Walls = new WallMap(terrain);
                Control = new ControlMap(terrain);
                Buildings.Control = Control;
                Buildings.Walls = Walls;
                Aqueducts = new AqueductMap(terrain);
                Buildings.Aqueducts = Aqueducts;
                Zones = new ZoneMap(terrain);
                Housing = new Housing(this);
                Farmland = new Farmland(this);
                Population = new Population(this);
                Jobs = new Jobs(this);
                Water = new WaterSupply(this);
                Services = new Services(this);
                Deposits = DepositGenerator.Generate(seed, terrain);
                Extraction = new Extraction(this);
                Forestry = new Forestry(this);
                Workshops = new Workshops(this);
                Storage = new Storage(this);
                Food = new Food.FoodSupply(this);
                Research = new Tech.Research(this);
                Army = new Military.Army(this);
                Court = new People.Court(this);
                if (map != null) Trade = new Trade.TradeSystem(this);
                Expeditions = new Military.Expeditions(this);
                if (map != null) Rivals = new Geography.RivalRealms(this);
            }
        }

        /// <summary>A random stream for one subsystem, derived only from the seed and the stream id.</summary>
        public Pcg32 Random(ulong stream) => new Pcg32(Seed, stream);
    }
}
