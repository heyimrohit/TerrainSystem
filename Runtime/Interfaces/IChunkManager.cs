using Aetheriaum.TerrainSystem.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Chunk management interface
    /// </summary>
    public interface IChunkManager
    {
        // Chunk lifecycle
        Chunk GetOrCreateChunk(ChunkCoord coord);
        void UnloadChunk(ChunkCoord coord);

        // Chunk lookup
        Chunk GetChunk(ChunkCoord coord);
        Chunk GetChunkAtWorldPosition(Vector3 worldPos);
        bool IsChunkLoaded(ChunkCoord coord);

        // Neighbor queries
        List<Chunk> GetNeighborChunks(ChunkCoord coord);
        List<Chunk> GetHorizontalNeighbors(ChunkCoord coord);

        // Area queries
        List<Chunk> GetChunksInRadius(Vector3 centerPos, float radiusInChunks);
        List<Chunk> GetChunksByState(ChunkState state);

        // Statistics
        ChunkManagerStats GetStats();

        // Cleanup
        void UnloadAll();

        // Events
        event Action<Chunk> ChunkCreated;
        event Action<Chunk> ChunkDestroyed;
        event Action<Chunk, ChunkState, ChunkState> ChunkStateChanged;
    }
}