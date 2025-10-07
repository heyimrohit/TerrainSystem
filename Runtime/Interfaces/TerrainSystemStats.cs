using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Statistics for the entire terrain system
    /// </summary>
    [System.Serializable]
    public struct TerrainSystemStats
    {
        public int LoadedChunks;
        public int ReadyChunks;
        public int LoadingChunks;
        public float TotalMemoryMB;
        public float AvgLoadTimeMS;
        public int ChunksLoadedThisFrame;
        public int ChunksUnloadedThisFrame;
        public Vector3 StreamingTargetPosition;
        public int ViewDistanceChunks;

        public override string ToString()
        {
            return $"Terrain System Stats:\n" +
                   $"  Loaded/Ready: {LoadedChunks}/{ReadyChunks}\n" +
                   $"  Loading: {LoadingChunks}\n" +
                   $"  Memory: {TotalMemoryMB:F2} MB\n" +
                   $"  Avg Load Time: {AvgLoadTimeMS:F2} ms\n" +
                   $"  This Frame: +{ChunksLoadedThisFrame} -{ChunksUnloadedThisFrame}\n" +
                   $"  View Distance: {ViewDistanceChunks} chunks";
        }
    }
}