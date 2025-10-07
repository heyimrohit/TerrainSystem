using System;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Core
{
    /// <summary>
    /// 3D chunk coordinate in the world grid.
    /// Supports ground level (y=0), underground (y<0), and aerial (y>0) layers.
    /// </summary>
    [System.Serializable]
    public struct ChunkCoord : IEquatable<ChunkCoord>
    {
        public int x;
        public int y; // Vertical layer
        public int z;

        // Constants
        public const int CHUNK_SIZE = 32; // meters
        public const int WORLD_SIZE = 2000; // 2km
        public const int CHUNKS_PER_AXIS = WORLD_SIZE / CHUNK_SIZE; // 64 chunks

        public ChunkCoord(int x, int y, int z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
        }

        /// <summary>
        /// Convert world position to chunk coordinate
        /// </summary>
        public static ChunkCoord FromWorldPosition(Vector3 worldPosition)
        {
            // Use Floor for proper negative coordinate handling
            int chunkX = Mathf.FloorToInt(worldPosition.x / CHUNK_SIZE);
            int chunkY = Mathf.FloorToInt(worldPosition.y / CHUNK_SIZE);
            int chunkZ = Mathf.FloorToInt(worldPosition.z / CHUNK_SIZE);

            // Clamp to valid world bounds
            chunkX = Mathf.Clamp(chunkX, 0, CHUNKS_PER_AXIS - 1);
            chunkY = Mathf.Clamp(chunkY, -2, 2);
            chunkZ = Mathf.Clamp(chunkZ, 0, CHUNKS_PER_AXIS - 1);

            return new ChunkCoord(chunkX, chunkY, chunkZ);
        }

        /// <summary>
        /// Get world position of chunk center
        /// </summary>
        public Vector3 ToWorldPosition()
        {
            return new Vector3(
                x * CHUNK_SIZE + CHUNK_SIZE * 0.5f,
                y * CHUNK_SIZE + CHUNK_SIZE * 0.5f,
                z * CHUNK_SIZE + CHUNK_SIZE * 0.5f
            );
        }

        /// <summary>
        /// Get world position of chunk corner (0,0,0)
        /// </summary>
        public Vector3 ToWorldCorner()
        {
            return new Vector3(x * CHUNK_SIZE, y * CHUNK_SIZE, z * CHUNK_SIZE);
        }

        /// <summary>
        /// Check if chunk is within valid world bounds
        /// </summary>
        public bool IsValid()
        {
            return x >= 0 && x < CHUNKS_PER_AXIS &&
                   z >= 0 && z < CHUNKS_PER_AXIS &&
                   y >= -2 && y <= 2; // Support 2 layers underground, 2 above
        }

        /// <summary>
        /// Get all 6 neighboring chunk coordinates (±X, ±Y, ±Z)
        /// </summary>
        public ChunkCoord[] GetNeighbors()
        {
            return new ChunkCoord[]
            {
                new ChunkCoord(x + 1, y, z),     // +X
                new ChunkCoord(x - 1, y, z),     // -X
                new ChunkCoord(x, y + 1, z),     // +Y
                new ChunkCoord(x, y - 1, z),     // -Y
                new ChunkCoord(x, y, z + 1),     // +Z
                new ChunkCoord(x, y, z - 1)      // -Z
            };
        }

        /// <summary>
        /// Get horizontal neighbors only (ground level connections)
        /// </summary>
        public ChunkCoord[] GetHorizontalNeighbors()
        {
            return new ChunkCoord[]
            {
                new ChunkCoord(x + 1, y, z),     // +X
                new ChunkCoord(x - 1, y, z),     // -X
                new ChunkCoord(x, y, z + 1),     // +Z
                new ChunkCoord(x, y, z - 1)      // -Z
            };
        }

        /// <summary>
        /// Calculate 2D distance (ignoring Y) to another chunk
        /// </summary>
        public float HorizontalDistanceTo(ChunkCoord other)
        {
            int dx = x - other.x;
            int dz = z - other.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// Calculate 3D distance to another chunk
        /// </summary>
        public float DistanceTo(ChunkCoord other)
        {
            int dx = x - other.x;
            int dy = y - other.y;
            int dz = z - other.z;
            return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>
        /// Generate unique bundle name for this chunk
        /// Format: chunk_X_Y_Z.bundle
        /// </summary>
        public string GetBundleName()
        {
            return $"chunk_{x}_{y}_{z}.bundle";
        }

        /// <summary>
        /// Generate unique ID for this chunk
        /// </summary>
        public string GetChunkId()
        {
            return $"{x}_{y}_{z}";
        }

        public override string ToString()
        {
            return $"Chunk({x}, {y}, {z})";
        }

        public override int GetHashCode()
        {
            // Perfect hash for chunk coordinates
            return (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
        }

        public override bool Equals(object obj)
        {
            return obj is ChunkCoord coord && Equals(coord);
        }

        public bool Equals(ChunkCoord other)
        {
            return x == other.x && y == other.y && z == other.z;
        }

        public static bool operator ==(ChunkCoord a, ChunkCoord b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(ChunkCoord a, ChunkCoord b)
        {
            return !a.Equals(b);
        }

        // Useful static properties
        public static ChunkCoord Zero => new ChunkCoord(0, 0, 0);
        public static ChunkCoord Invalid => new ChunkCoord(-1, -1, -1);
    }
}