using UnityEngine;

namespace PokemonPicnic.Grid_
{
    /// <summary>
    /// Shared 2:1 isometric projection used by the restaurant world.
    /// A 64 x 32 pixel tile at 32 PPU occupies 2 x 1 world units.
    /// </summary>
    public static class IsometricGrid
    {
        public const int TilePixelWidth = 64;
        public const int TilePixelHeight = 32;
        public const int PixelsPerUnit = 32;
        public const float TileWidth = (float)TilePixelWidth / PixelsPerUnit;
        public const float TileHeight = (float)TilePixelHeight / PixelsPerUnit;
        public const int SortingOrdersPerWorldUnit = 100;

        /// <summary>Maps an integer grid coordinate to the centre of its world-space tile.</summary>
        public static Vector3 GridToWorld(int gx, int gy, float z = 0f)
        {
            float x = (gx - gy) * (TileWidth * 0.5f);
            float y = (gx + gy) * (TileHeight * 0.5f);
            return new Vector3(x, y, z);
        }

        public static Vector3 GridToWorld(Vector2Int grid, float z = 0f)
        {
            return GridToWorld(grid.x, grid.y, z);
        }

        /// <summary>Maps a world position to its fractional grid coordinate.</summary>
        public static Vector2 WorldToGridPosition(Vector3 world)
        {
            float gx = (world.x / (TileWidth * 0.5f) + world.y / (TileHeight * 0.5f)) * 0.5f;
            float gy = (world.y / (TileHeight * 0.5f) - world.x / (TileWidth * 0.5f)) * 0.5f;
            return new Vector2(gx, gy);
        }

        /// <summary>Maps a world position to the nearest integer grid coordinate.</summary>
        public static Vector2Int WorldToGrid(Vector3 world)
        {
            Vector2 grid = WorldToGridPosition(world);
            return new Vector2Int(Mathf.RoundToInt(grid.x), Mathf.RoundToInt(grid.y));
        }

        /// <summary>
        /// Produces a deterministic sprite order. Lower objects render in front of
        /// higher objects; callers can reserve a layer range with <paramref name="baseOrder"/>.
        /// </summary>
        public static int GetSortOrder(Vector3 world, int baseOrder = 0)
        {
            return baseOrder - Mathf.RoundToInt(world.y * SortingOrdersPerWorldUnit);
        }

        public static int GetSortOrder(Vector2Int grid, int baseOrder = 0)
        {
            return GetSortOrder(GridToWorld(grid), baseOrder);
        }
    }
}
