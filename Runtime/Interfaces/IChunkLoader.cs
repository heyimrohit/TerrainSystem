using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using System;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Asset bundle loading interface
    /// </summary>
    public interface IChunkLoader
    {
        // Async loading
        void LoadChunkAsync(ChunkCoord coord, Action<ChunkAssets> onComplete, Action<string> onError);
        void UnloadChunk(ChunkCoord coord, bool unloadAllAssets);

        // Cache management
        bool IsBundleCached(ChunkCoord coord);
        void ClearCache();

        // Statistics
        LoaderStats GetStats();
    }
}