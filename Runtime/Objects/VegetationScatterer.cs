using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using Aetheriaum.TerrainSystem.Objects;
using System.Collections.Generic;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Objects
{
    public class VegetationScatterer
    {
        private readonly TerrainObjectPool _objectPool;
        private readonly LayerMask _terrainLayer;
        private readonly bool _debugMode;

        private const int POISSON_SAMPLES = 30;
        private const float POISSON_MIN_DISTANCE = 2f;

        public VegetationScatterer(TerrainObjectPool objectPool, LayerMask terrainLayer, bool debugMode = false)
        {
            _objectPool = objectPool;
            _terrainLayer = terrainLayer;
            _debugMode = debugMode;
        }

        public List<GameObject> ScatterVegetation(VegetationRule rule, Chunk chunk, Texture2D densityMap = null)
        {
            if (rule == null || chunk == null)
            {
                Debug.LogError("Cannot scatter vegetation: null rule or chunk");
                return new List<GameObject>();
            }

            if (!_objectPool.HasPrefab(rule.type))
            {
                Debug.LogWarning($"Vegetation prefab not registered: {rule.type}");
                return new List<GameObject>();
            }

            LogDebug($"Scattering {rule.count} instances of {rule.type} in chunk {chunk.ChunkId}");

            var spawnedObjects = new List<GameObject>();
            var chunkBounds = chunk.GetBounds();

            var spawnPoints = GenerateSpawnPoints(rule, chunk, chunkBounds, densityMap);

            LogDebug($"Generated {spawnPoints.Count} valid spawn points");

            foreach (var spawnPoint in spawnPoints)
            {
                var obj = SpawnVegetationInstance(rule, spawnPoint, chunk);
                if (obj != null)
                {
                    spawnedObjects.Add(obj);
                }
            }

            LogDebug($"Successfully spawned {spawnedObjects.Count}/{rule.count} vegetation instances");

            return spawnedObjects;
        }

        private List<VegetationSpawnPoint> GenerateSpawnPoints(VegetationRule rule, Chunk chunk, Bounds chunkBounds, Texture2D densityMap)
        {
            var spawnPoints = new List<VegetationSpawnPoint>();
            var attempts = 0;
            var maxAttempts = rule.count * 10;

            var chunkCorner = chunk.Coordinate.ToWorldCorner();
            var chunkSize = ChunkCoord.CHUNK_SIZE;

            while (spawnPoints.Count < rule.count && attempts < maxAttempts)
            {
                attempts++;

                var localX = Random.Range(0f, chunkSize);
                var localZ = Random.Range(0f, chunkSize);
                var worldPos = new Vector3(
                    chunkCorner.x + localX,
                    chunkCorner.y + chunkSize,
                    chunkCorner.z + localZ
                );

                if (densityMap != null)
                {
                    var normalizedX = localX / chunkSize;
                    var normalizedZ = localZ / chunkSize;
                    var density = SampleDensityMap(densityMap, normalizedX, normalizedZ);

                    if (Random.value > density)
                    {
                        continue;
                    }
                }

                if (!Physics.Raycast(worldPos, Vector3.down, out RaycastHit hit, chunkSize * 2, _terrainLayer))
                {
                    continue;
                }

                var groundPosition = hit.point;
                var groundNormal = hit.normal;

                if (!IsValidSpawnPosition(groundPosition, groundNormal, rule, spawnPoints))
                {
                    continue;
                }

                var rotation = CalculateRotationOnSlope(groundNormal);
                var scale = Random.Range(rule.minScale, rule.maxScale);

                spawnPoints.Add(new VegetationSpawnPoint
                {
                    Position = groundPosition,
                    Rotation = rotation,
                    Scale = Vector3.one * scale,
                    Normal = groundNormal
                });
            }

            return spawnPoints;
        }

        private float SampleDensityMap(Texture2D densityMap, float normalizedX, float normalizedZ)
        {
            if (densityMap == null) return 1f;

            var pixelX = Mathf.FloorToInt(normalizedX * densityMap.width);
            var pixelZ = Mathf.FloorToInt(normalizedZ * densityMap.height);

            pixelX = Mathf.Clamp(pixelX, 0, densityMap.width - 1);
            pixelZ = Mathf.Clamp(pixelZ, 0, densityMap.height - 1);

            var pixel = densityMap.GetPixel(pixelX, pixelZ);
            return pixel.grayscale;
        }

        private bool IsValidSpawnPosition(Vector3 position, Vector3 normal, VegetationRule rule, List<VegetationSpawnPoint> existingPoints)
        {
            var slopeAngle = Vector3.Angle(Vector3.up, normal);
            if (slopeAngle < rule.minSlope || slopeAngle > rule.maxSlope)
            {
                return false;
            }

            if (position.y < rule.minAltitude || position.y > rule.maxAltitude)
            {
                return false;
            }

            if (rule.avoidDistance > 0)
            {
                var avoidDistanceSquared = rule.avoidDistance * rule.avoidDistance;
                foreach (var existingPoint in existingPoints)
                {
                    var distanceSquared = (position - existingPoint.Position).sqrMagnitude;
                    if (distanceSquared < avoidDistanceSquared)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private GameObject SpawnVegetationInstance(VegetationRule rule, VegetationSpawnPoint spawnPoint, Chunk chunk)
        {
            var obj = _objectPool.Get(rule.type);
            if (obj == null)
            {
                Debug.LogError($"Failed to get vegetation object from pool: {rule.type}");
                return null;
            }

            var poolable = obj.GetComponent<PoolableGameObject>();
            if (poolable != null)
            {
                poolable.SetupInWorld(
                    spawnPoint.Position,
                    spawnPoint.Rotation,
                    spawnPoint.Scale,
                    chunk.Transform
                );
            }
            else
            {
                obj.transform.SetParent(chunk.Transform);
                obj.transform.position = spawnPoint.Position;
                obj.transform.rotation = spawnPoint.Rotation;
                obj.transform.localScale = spawnPoint.Scale;
            }

            obj.transform.Rotate(Vector3.up, Random.Range(0f, 360f), Space.Self);

            return obj;
        }

        private Quaternion CalculateRotationOnSlope(Vector3 normal)
        {
            return Quaternion.FromToRotation(Vector3.up, normal);
        }

        public List<GameObject> ScatterGrass(GrassPatch grassPatch, Chunk chunk, Texture2D densityMap = null)
        {
            if (grassPatch == null || chunk == null)
            {
                return new List<GameObject>();
            }

            LogDebug($"Scattering {grassPatch.count} grass instances in chunk {chunk.ChunkId}");

            var spawnedGrass = new List<GameObject>();
            var chunkCorner = chunk.Coordinate.ToWorldCorner();
            var chunkSize = ChunkCoord.CHUNK_SIZE;

            for (int i = 0; i < grassPatch.count; i++)
            {
                var localX = Random.Range(0f, chunkSize);
                var localZ = Random.Range(0f, chunkSize);
                var worldPos = new Vector3(
                    chunkCorner.x + localX,
                    chunkCorner.y + chunkSize,
                    chunkCorner.z + localZ
                );

                if (densityMap != null)
                {
                    var density = SampleDensityMap(densityMap, localX / chunkSize, localZ / chunkSize);
                    if (Random.value > density) continue;
                }

                if (Physics.Raycast(worldPos, Vector3.down, out RaycastHit hit, chunkSize * 2, _terrainLayer))
                {
                    // Grass spawning placeholder - in production use GPU instancing
                }
            }

            return spawnedGrass;
        }

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[VegetationScatterer] {message}");
            }
        }
    }

    internal struct VegetationSpawnPoint
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public Vector3 Normal;
    }
}