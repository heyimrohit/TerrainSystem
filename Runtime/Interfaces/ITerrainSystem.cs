using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.CoreSystem.Architecture.Interface;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Main terrain streaming system interface
    /// </summary>
    public interface ITerrainSystem : IService
    {
        // Streaming control
        void SetStreamingTarget(Transform target);
        void UpdateStreaming();
        void PauseStreaming();
        void ResumeStreaming();

        // Chunk access
        Chunk GetChunkAtPosition(Vector3 worldPosition);
        bool IsPositionLoaded(Vector3 worldPosition);

        // Configuration
        void SetViewDistance(int chunkRadius);
        int GetViewDistance();

        // Statistics
        TerrainSystemStats GetSystemStats();
    }
}