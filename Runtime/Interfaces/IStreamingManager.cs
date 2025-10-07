using Aetheriaum.TerrainSystem.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Streaming management interface
    /// </summary>
    public interface IStreamingManager
    {
        // Target tracking
        void SetTarget(Transform target);
        Transform GetTarget();

        // Update
        void Update();

        // Configuration
        void SetViewDistance(int chunkRadius);
        void SetUnloadDistance(int chunkRadius);
        void SetMaxChunksPerFrame(int maxChunks);

        // Control
        void Pause();
        void Resume();
        bool IsPaused { get; }

        // Queries
        List<ChunkCoord> GetChunksToLoad();
        List<ChunkCoord> GetChunksToUnload();

        // Events
        event Action<ChunkCoord> ChunkLoadRequested;
        event Action<ChunkCoord> ChunkUnloadRequested;
    }
}