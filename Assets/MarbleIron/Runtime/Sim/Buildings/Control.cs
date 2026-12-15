using System;
using MarbleIron.Sim.Terrain;

namespace MarbleIron.Sim.Buildings
{
    /// <summary>
    /// Who holds each tile of the settlement map (D44). Normally all of it is yours; during a siege the
    /// besieging army holds the ground round its camp and whatever it takes in battle. On enemy ground you can't
    /// build, zone, lay roads or walls, or demolish, homes and fields don't grow, and buildings stop working.
    /// </summary>
    public sealed class ControlMap
    {
        private readonly TerrainMap _map;
        private readonly bool[] _enemy;

        public ControlMap(TerrainMap map)
        {
            _map = map ?? throw new ArgumentNullException(nameof(map));
            _enemy = new bool[map.Width * map.Height];
        }

        /// <summary>Tiles the enemy holds.</summary>
        public int EnemyCount { get; private set; }
        public int Revision { get; private set; }
        public int Width => _map.Width;
        public int Height => _map.Height;

        public bool EnemyHeld(int x, int y) => _map.InBounds(x, y) && _enemy[y * _map.Width + x];

        /// <summary>True if any tile of a square footprint is enemy ground.</summary>
        public bool AnyEnemy(int x, int y, int size)
        {
            if (EnemyCount == 0) return false;
            for (int ty = y; ty < y + size; ty++)
                for (int tx = x; tx < x + size; tx++)
                    if (EnemyHeld(tx, ty)) return true;
            return false;
        }

        public const string HeldReason = "The besiegers hold that ground";

        internal void Set(int x, int y, bool enemy)
        {
            if (!_map.InBounds(x, y)) return;
            int i = y * _map.Width + x;
            if (_enemy[i] == enemy) return;
            _enemy[i] = enemy;
            EnemyCount += enemy ? 1 : -1;
            Revision++;
        }

        internal void Clear()
        {
            if (EnemyCount == 0) return;
            Array.Clear(_enemy, 0, _enemy.Length);
            EnemyCount = 0;
            Revision++;
        }
    }
}
