using Aetheriaum.TerrainSystem.Core;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// LOD management interface
    /// </summary>
    public interface ITerrainLODManager
    {
        void UpdateChunkLODs(Vector3 viewerPosition);
        void SetChunkLOD(Chunk chunk, int lod);
        int CalculateLOD(Chunk chunk, Vector3 viewerPosition);
    }

}