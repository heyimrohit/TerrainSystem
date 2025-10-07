using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Object placement interface
    /// </summary>
    public interface IChunkObjectPlacer
    {
        void PlaceObjects(Chunk chunk, PlacementData data);
        void ClearChunkObjects(Chunk chunk);

        // Object pooling
        GameObject GetFromPool(string prefabName);
        void ReturnToPool(GameObject obj);
    }
}