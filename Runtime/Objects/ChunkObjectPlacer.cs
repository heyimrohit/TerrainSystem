using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using Aetheriaum.TerrainSystem.Interfaces;
using Aetheriaum.TerrainSystem.Objects;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Objects
{
    /// <summary>
    /// Handles placement of all objects in a terrain chunk.
    /// Responsibilities:
    /// - Spawn manual objects (buildings, rocks, props)
    /// - Delegate vegetation spawning to VegetationScatterer
    /// - Handle boundary objects (prevent duplicates)
    /// - Integrate with object pooling system
    /// - Clear objects when chunk unloads
    /// </summary>
    public class ChunkObjectPlacer : IChunkObjectPlacer
    {
        private readonly TerrainObjectPool _objectPool;
        private readonly VegetationScatterer _vegetationScatterer;
        private readonly IChunkManager _chunkManager;
        private readonly LayerMask _terrainLayer;
        private readonly bool _debugMode;

        // Boundary threshold (objects within this distance from edge are considered boundary objects)
        private const float BOUNDARY_THRESHOLD = 0.5f;

        // Statistics
        private int _totalObjectsPlaced;
        private int _totalVegetationPlaced;
        private int _boundaryObjectsSkipped;

        public ChunkObjectPlacer(
            TerrainObjectPool objectPool,
            VegetationScatterer vegetationScatterer,
            IChunkManager chunkManager,
            LayerMask terrainLayer,
            bool debugMode = false)
        {
            _objectPool = objectPool ?? throw new ArgumentNullException(nameof(objectPool));
            _vegetationScatterer = vegetationScatterer ?? throw new ArgumentNullException(nameof(vegetationScatterer));
            _chunkManager = chunkManager ?? throw new ArgumentNullException(nameof(chunkManager));
            _terrainLayer = terrainLayer;
            _debugMode = debugMode;

            LogDebug("ChunkObjectPlacer initialized");
        }

        #region Public API

        /// <summary>
        /// Place all objects in a chunk based on placement data
        /// </summary>
        public void PlaceObjects(Chunk chunk, PlacementData data)
        {
            if (chunk == null || data == null)
            {
                Debug.LogError("Cannot place objects: null chunk or data");
                return;
            }

            LogDebug($"Placing objects in chunk {chunk.ChunkId}");

            try
            {
                // 1. Spawn manual objects (buildings, rocks, props)
                SpawnManualObjects(chunk, data.ManualObjects);

                // 2. Spawn vegetation (trees, bushes)
                SpawnVegetation(chunk, data.Vegetation);

                // 3. Spawn grass patches (handled differently - usually GPU instanced)
                SpawnGrassPatches(chunk, data.GrassPatches);

                LogDebug($"Finished placing objects in chunk {chunk.ChunkId}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error placing objects in chunk {chunk.ChunkId}: {ex}");
            }
        }

        /// <summary>
        /// Clear all objects from a chunk and return them to pools
        /// </summary>
        public void ClearChunkObjects(Chunk chunk)
        {
            if (chunk == null) return;

            LogDebug($"Clearing objects from chunk {chunk.ChunkId}");

            // Return placed objects to pool
            _objectPool.ReturnAll(chunk.PlacedObjects);

            // Return vegetation to pool
            _objectPool.ReturnAll(chunk.VegetationInstances);

            // Clear the chunk's lists
            chunk.ClearAllObjects();

            LogDebug($"Cleared chunk {chunk.ChunkId}");
        }

        #endregion

        #region Manual Object Spawning

        /// <summary>
        /// Spawn manually placed objects (buildings, rocks, quest items, etc.)
        /// </summary>
        public void SpawnManualObjects(Chunk chunk, ManualObject[] manualObjects)
        {
            if (manualObjects == null || manualObjects.Length == 0)
            {
                LogDebug("No manual objects to spawn");
                return;
            }

            LogDebug($"Spawning {manualObjects.Length} manual objects");

            var chunkCorner = chunk.Coordinate.ToWorldCorner();
            int spawned = 0;
            int skipped = 0;

            foreach (var obj in manualObjects)
            {
                // Check if object is on chunk boundary
                if (IsObjectOnBoundary(obj.position))
                {
                    // Only spawn if this chunk should own it (lower coordinates)
                    if (!ShouldSpawnBoundaryObject(chunk, obj.position))
                    {
                        skipped++;
                        _boundaryObjectsSkipped++;
                        continue;
                    }
                }

                // Calculate world position (object position is local to chunk)
                var worldPosition = chunkCorner + obj.position;

                // Spawn the object
                var instance = SpawnManualObject(obj, worldPosition, chunk);
                if (instance != null)
                {
                    chunk.AddPlacedObject(instance);
                    spawned++;
                    _totalObjectsPlaced++;
                }
            }

            LogDebug($"Spawned {spawned} manual objects, skipped {skipped} boundary objects");
        }

        private GameObject SpawnManualObject(ManualObject objData, Vector3 worldPosition, Chunk chunk)
        {
            if (!_objectPool.HasPrefab(objData.prefab))
            {
                Debug.LogWarning($"Prefab not registered: {objData.prefab}");
                return null;
            }

            var obj = _objectPool.Get(objData.prefab);
            if (obj == null)
            {
                Debug.LogError($"Failed to get object from pool: {objData.prefab}");
                return null;
            }

            // Setup transform
            var poolable = obj.GetComponent<PoolableGameObject>();
            if (poolable != null)
            {
                poolable.SetupInWorld(
                    worldPosition,
                    objData.GetRotation(),
                    objData.scale,
                    chunk.Transform
                );
            }
            else
            {
                obj.transform.SetParent(chunk.Transform);
                obj.transform.position = worldPosition;
                obj.transform.rotation = objData.GetRotation();
                obj.transform.localScale = objData.scale;
            }

            // Setup interaction if needed
            SetupObjectInteraction(obj, objData);

            return obj;
        }

        private void SetupObjectInteraction(GameObject obj, ManualObject objData)
        {
            // Add interaction component based on type
            switch (objData.interactionType)
            {
                case InteractionType.Collectible:
                    // Add collectible component (Phase 7)
                    break;

                case InteractionType.Interactable:
                    // Add interactable component (Phase 7)
                    break;

                case InteractionType.Destructible:
                    // Add destructible component (Phase 7)
                    break;

                case InteractionType.QuestTrigger:
                    // Add quest trigger component (Phase 7)
                    break;
            }
        }

        #endregion

        #region Vegetation Spawning

        /// <summary>
        /// Spawn vegetation using density-based scattering
        /// </summary>
        public void SpawnVegetation(Chunk chunk, VegetationRule[] vegetationRules)
        {
            if (vegetationRules == null || vegetationRules.Length == 0)
            {
                LogDebug("No vegetation rules to process");
                return;
            }

            LogDebug($"Processing {vegetationRules.Length} vegetation rules");

            foreach (var rule in vegetationRules)
            {
                // Load density map if specified
                Texture2D densityMap = null;
                if (!string.IsNullOrEmpty(rule.densityMap))
                {
                    densityMap = LoadDensityMap(chunk, rule.densityMap);
                }

                // Scatter vegetation
                var instances = _vegetationScatterer.ScatterVegetation(rule, chunk, densityMap);

                // Track instances
                foreach (var instance in instances)
                {
                    chunk.AddVegetation(instance);
                }

                _totalVegetationPlaced += instances.Count;

                LogDebug($"Spawned {instances.Count} instances of {rule.type}");
            }
        }

        private Texture2D LoadDensityMap(Chunk chunk, string densityMapName)
        {
            // Density maps should be loaded from the chunk's asset bundle
            // For now, return null (will be implemented when asset loading is complete)
            // In production, this would be: chunk.LoadedAssets.GetDensityMap(densityMapName);
            return null;
        }

        #endregion

        #region Grass Spawning

        /// <summary>
        /// Spawn grass patches (typically GPU instanced)
        /// </summary>
        public void SpawnGrassPatches(Chunk chunk, GrassPatch[] grassPatches)
        {
            if (grassPatches == null || grassPatches.Length == 0)
            {
                LogDebug("No grass patches to spawn");
                return;
            }

            LogDebug($"Processing {grassPatches.Length} grass patches");

            foreach (var patch in grassPatches)
            {
                Texture2D densityMap = null;
                if (!string.IsNullOrEmpty(patch.densityMap))
                {
                    densityMap = LoadDensityMap(chunk, patch.densityMap);
                }

                // Scatter grass using vegetation scatterer
                var instances = _vegetationScatterer.ScatterGrass(patch, chunk, densityMap);

                // In production, grass would use GPU instancing or a shader-based system
                // For now, we'll track the instances
                foreach (var instance in instances)
                {
                    chunk.AddVegetation(instance);
                }
            }
        }

        #endregion

        #region Boundary Handling

        /// <summary>
        /// Check if an object position is on a chunk boundary
        /// </summary>
        private bool IsObjectOnBoundary(Vector3 localPosition)
        {
            var chunkSize = ChunkCoord.CHUNK_SIZE;

            // Check X boundaries
            if (localPosition.x < BOUNDARY_THRESHOLD ||
                localPosition.x > chunkSize - BOUNDARY_THRESHOLD)
            {
                return true;
            }

            // Check Z boundaries
            if (localPosition.z < BOUNDARY_THRESHOLD ||
                localPosition.z > chunkSize - BOUNDARY_THRESHOLD)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Determine if this chunk should spawn a boundary object
        /// Rule: Lower coordinate chunk always spawns the object
        /// </summary>
        private bool ShouldSpawnBoundaryObject(Chunk chunk, Vector3 localPosition)
        {
            var coord = chunk.Coordinate;
            var chunkSize = ChunkCoord.CHUNK_SIZE;

            // Check X boundary
            if (localPosition.x < BOUNDARY_THRESHOLD)
            {
                // On -X boundary, check if there's a neighbor with lower X
                var neighborCoord = new ChunkCoord(coord.x - 1, coord.y, coord.z);
                if (neighborCoord.IsValid() && _chunkManager.IsChunkLoaded(neighborCoord))
                {
                    return false; // Let the neighbor spawn it
                }
            }
            else if (localPosition.x > chunkSize - BOUNDARY_THRESHOLD)
            {
                // On +X boundary, this chunk should spawn it
                return true;
            }

            // Check Z boundary
            if (localPosition.z < BOUNDARY_THRESHOLD)
            {
                // On -Z boundary, check if there's a neighbor with lower Z
                var neighborCoord = new ChunkCoord(coord.x, coord.y, coord.z - 1);
                if (neighborCoord.IsValid() && _chunkManager.IsChunkLoaded(neighborCoord))
                {
                    return false; // Let the neighbor spawn it
                }
            }
            else if (localPosition.z > chunkSize - BOUNDARY_THRESHOLD)
            {
                // On +Z boundary, this chunk should spawn it
                return true;
            }

            return true; // Not on a boundary, or we're the lower chunk
        }

        #endregion

        #region Pool Interface

        public GameObject GetFromPool(string prefabName)
        {
            return _objectPool.Get(prefabName);
        }

        public void ReturnToPool(GameObject obj)
        {
            _objectPool.Return(obj);
        }

        #endregion

        #region Statistics

        public ObjectPlacementStats GetStats()
        {
            return new ObjectPlacementStats
            {
                TotalObjectsPlaced = _totalObjectsPlaced,
                TotalVegetationPlaced = _totalVegetationPlaced,
                BoundaryObjectsSkipped = _boundaryObjectsSkipped
            };
        }

        #endregion

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[ChunkObjectPlacer] {message}");
            }
        }
    }

    /// <summary>
    /// Statistics for object placement
    /// </summary>
    [System.Serializable]
    public struct ObjectPlacementStats
    {
        public int TotalObjectsPlaced;
        public int TotalVegetationPlaced;
        public int BoundaryObjectsSkipped;

        public override string ToString()
        {
            return $"Object Placement Stats:\n" +
                   $"  Manual Objects: {TotalObjectsPlaced}\n" +
                   $"  Vegetation: {TotalVegetationPlaced}\n" +
                   $"  Boundary Skipped: {BoundaryObjectsSkipped}";
        }
    }
}