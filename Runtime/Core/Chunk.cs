using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace Aetheriaum.TerrainSystem.Core
{
    /// <summary>
    /// Represents a single 32m × 32m × 32m terrain chunk with all its data and objects.
    /// This is the core entity managed by the terrain streaming system.
    /// </summary>
    public class Chunk
    {
        // Identity
        public ChunkCoord Coordinate { get; private set; }
        public string ChunkId => Coordinate.GetChunkId();

        // State
        public ChunkState State { get; private set; }
        private ChunkState _previousState;

        // GameObject hierarchy
        public GameObject RootObject { get; private set; }
        public Transform Transform => RootObject?.transform;

        // Rendering components
        public MeshFilter TerrainMeshFilter { get; private set; }
        public MeshRenderer TerrainRenderer { get; private set; }
        public int CurrentLOD { get; private set; }

        // Collision
        public MeshCollider TerrainCollider { get; private set; }
        public Mesh CollisionMesh { get; private set; }

        // Navigation
        public NavMeshSurface NavMesh { get; private set; }
        public List<NavMeshLink> BorderLinks { get; private set; }

        // Objects in this chunk
        public List<GameObject> PlacedObjects { get; private set; }
        public List<GameObject> VegetationInstances { get; private set; }

        // Water
        public GameObject WaterMesh { get; private set; }

        // Audio
        public List<AudioSource> AudioZones { get; private set; }

        // Loaded data
        public ChunkAssets LoadedAssets { get; private set; }
        public AssetBundle LoadedBundle { get; private set; }

        // Timing
        public float LoadStartTime { get; private set; }
        public float LoadCompleteTime { get; private set; }
        public float LastAccessTime { get; private set; }

        // Neighbors (cached for performance)
        private Dictionary<ChunkCoord, Chunk> _neighbors;

        // Events
        public event Action<Chunk, ChunkState, ChunkState> StateChanged;
        public event Action<Chunk> ChunkReady;
        public event Action<Chunk> ChunkUnloaded;

        public Chunk(ChunkCoord coordinate)
        {
            Coordinate = coordinate;
            State = ChunkState.Unloaded;
            _previousState = ChunkState.Unloaded;

            PlacedObjects = new List<GameObject>();
            VegetationInstances = new List<GameObject>();
            AudioZones = new List<AudioSource>();
            BorderLinks = new List<NavMeshLink>();
            _neighbors = new Dictionary<ChunkCoord, Chunk>();

            LastAccessTime = Time.time;
        }

        #region State Management

        /// <summary>
        /// Transition to a new state with validation
        /// </summary>
        public bool SetState(ChunkState newState)
        {
            if (State == newState)
                return true;

            if (!State.CanTransitionTo(newState))
            {
                Debug.LogWarning($"Invalid state transition for {ChunkId}: {State} -> {newState}");
                return false;
            }

            _previousState = State;
            State = newState;
            LastAccessTime = Time.time;

            OnStateChanged();
            StateChanged?.Invoke(this, _previousState, State);

            return true;
        }

        private void OnStateChanged()
        {
            switch (State)
            {
                case ChunkState.Loading:
                    LoadStartTime = Time.time;
                    break;

                case ChunkState.Ready:
                    LoadCompleteTime = Time.time;
                    ChunkReady?.Invoke(this);
                    break;

                case ChunkState.Unloaded:
                    LoadStartTime = 0;
                    LoadCompleteTime = 0;
                    ChunkUnloaded?.Invoke(this);
                    break;
            }
        }

        public float GetLoadDuration()
        {
            if (LoadStartTime > 0 && LoadCompleteTime > 0)
                return LoadCompleteTime - LoadStartTime;
            return 0f;
        }

        #endregion

        #region GameObject Management

        /// <summary>
        /// Create the root GameObject for this chunk
        /// </summary>
        public void CreateRootObject(Transform parent = null)
        {
            if (RootObject != null)
            {
                Debug.LogWarning($"Root object already exists for {ChunkId}");
                return;
            }

            RootObject = new GameObject($"Chunk_{ChunkId}");
            RootObject.transform.position = Coordinate.ToWorldCorner();

            if (parent != null)
                RootObject.transform.SetParent(parent);

            // Add chunk identifier component
            var identifier = RootObject.AddComponent<ChunkIdentifier>();
            identifier.Initialize(this);
        }

        /// <summary>
        /// Destroy the root GameObject and all children
        /// </summary>
        public void DestroyRootObject()
        {
            if (RootObject != null)
            {
                UnityEngine.Object.Destroy(RootObject);
                RootObject = null;
            }

            TerrainMeshFilter = null;
            TerrainRenderer = null;
            TerrainCollider = null;
            NavMesh = null;
        }

        #endregion

        #region Rendering Setup

        /// <summary>
        /// Setup terrain mesh rendering
        /// </summary>
        public void SetupTerrainMesh(Mesh mesh, Material[] materials, int lod = 0)
        {
            if (RootObject == null)
            {
                Debug.LogError($"Cannot setup terrain mesh - root object is null for {ChunkId}");
                return;
            }

            // Create terrain GameObject
            GameObject terrainObj = new GameObject("Terrain");
            terrainObj.transform.SetParent(RootObject.transform);
            terrainObj.transform.localPosition = Vector3.zero;
            terrainObj.layer = LayerMask.NameToLayer("Terrain");

            // Add mesh components
            TerrainMeshFilter = terrainObj.AddComponent<MeshFilter>();
            TerrainMeshFilter.mesh = mesh;

            TerrainRenderer = terrainObj.AddComponent<MeshRenderer>();
            TerrainRenderer.materials = materials;
            TerrainRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            TerrainRenderer.receiveShadows = true;

            CurrentLOD = lod;
        }

        /// <summary>
        /// Setup collision mesh
        /// </summary>
        public void SetupCollision(Mesh collisionMesh)
        {
            if (RootObject == null) return;

            CollisionMesh = collisionMesh;

            // Add to terrain GameObject if it exists
            GameObject terrainObj = RootObject.transform.Find("Terrain")?.gameObject;
            if (terrainObj != null)
            {
                TerrainCollider = terrainObj.AddComponent<MeshCollider>();
                TerrainCollider.sharedMesh = collisionMesh;
                TerrainCollider.convex = false;
            }
        }

        /// <summary>
        /// Change LOD level
        /// </summary>
        public void SetLOD(int lodLevel, Mesh lodMesh)
        {
            if (TerrainMeshFilter == null || lodMesh == null)
                return;

            TerrainMeshFilter.mesh = lodMesh;
            CurrentLOD = lodLevel;
            LastAccessTime = Time.time;
        }

        #endregion

        #region Object Management

        /// <summary>
        /// Add a placed object to this chunk
        /// </summary>
        public void AddPlacedObject(GameObject obj)
        {
            if (obj != null && !PlacedObjects.Contains(obj))
            {
                PlacedObjects.Add(obj);
                obj.transform.SetParent(RootObject.transform);
            }
        }

        /// <summary>
        /// Add a vegetation instance to this chunk
        /// </summary>
        public void AddVegetation(GameObject obj)
        {
            if (obj != null && !VegetationInstances.Contains(obj))
            {
                VegetationInstances.Add(obj);
                obj.transform.SetParent(RootObject.transform);
            }
        }

        /// <summary>
        /// Clear all spawned objects
        /// </summary>
        public void ClearAllObjects()
        {
            // Return placed objects to pool
            foreach (var obj in PlacedObjects)
            {
                if (obj != null)
                {
                    // Pool return logic will be handled by ObjectPoolManager
                    UnityEngine.Object.Destroy(obj);
                }
            }
            PlacedObjects.Clear();

            // Return vegetation to pool
            foreach (var obj in VegetationInstances)
            {
                if (obj != null)
                {
                    UnityEngine.Object.Destroy(obj);
                }
            }
            VegetationInstances.Clear();
        }

        #endregion

        #region Navigation

        /// <summary>
        /// Setup NavMesh for this chunk
        /// </summary>
        public void SetupNavMesh(NavMeshData navMeshData)
        {
            if (RootObject == null || navMeshData == null) return;

            // Create NavMesh surface component
            GameObject navMeshObj = new GameObject("NavMesh");
            navMeshObj.transform.SetParent(RootObject.transform);
            navMeshObj.transform.localPosition = Vector3.zero;

            NavMesh = navMeshObj.AddComponent<NavMeshSurface>();
            NavMesh.navMeshData = navMeshData;
        }

        /// <summary>
        /// Add a border link to neighbor chunk
        /// </summary>
        public void AddBorderLink(NavMeshLink link)
        {
            if (link != null && !BorderLinks.Contains(link))
            {
                BorderLinks.Add(link);
            }
        }

        /// <summary>
        /// Remove all border links
        /// </summary>
        public void ClearBorderLinks()
        {
            foreach (var link in BorderLinks)
            {
                if (link != null)
                {
                    UnityEngine.Object.Destroy(link.gameObject);
                }
            }
            BorderLinks.Clear();
        }

        #endregion

        #region Neighbor Management

        /// <summary>
        /// Register a neighbor chunk
        /// </summary>
        public void RegisterNeighbor(Chunk neighbor)
        {
            if (neighbor != null)
            {
                _neighbors[neighbor.Coordinate] = neighbor;
            }
        }

        /// <summary>
        /// Unregister a neighbor chunk
        /// </summary>
        public void UnregisterNeighbor(ChunkCoord coord)
        {
            _neighbors.Remove(coord);
        }

        /// <summary>
        /// Get neighbor in specific direction
        /// </summary>
        public Chunk GetNeighbor(ChunkCoord coord)
        {
            return _neighbors.TryGetValue(coord, out var neighbor) ? neighbor : null;
        }

        /// <summary>
        /// Get all registered neighbors
        /// </summary>
        public List<Chunk> GetAllNeighbors()
        {
            return new List<Chunk>(_neighbors.Values);
        }

        /// <summary>
        /// Check if all horizontal neighbors are loaded
        /// </summary>
        public bool HasAllHorizontalNeighborsReady()
        {
            var horizontalNeighbors = Coordinate.GetHorizontalNeighbors();
            foreach (var coord in horizontalNeighbors)
            {
                if (!coord.IsValid()) continue;

                if (!_neighbors.TryGetValue(coord, out var neighbor) ||
                    neighbor.State != ChunkState.Ready)
                {
                    return false;
                }
            }
            return true;
        }

        #endregion

        #region Water

        /// <summary>
        /// Setup water mesh for this chunk
        /// </summary>
        public void SetupWater(Mesh waterMesh, Material waterMaterial)
        {
            if (RootObject == null || waterMesh == null) return;

            WaterMesh = new GameObject("Water");
            WaterMesh.transform.SetParent(RootObject.transform);
            WaterMesh.transform.localPosition = Vector3.zero;

            var meshFilter = WaterMesh.AddComponent<MeshFilter>();
            meshFilter.mesh = waterMesh;

            var meshRenderer = WaterMesh.AddComponent<MeshRenderer>();
            meshRenderer.material = waterMaterial;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Remove water mesh
        /// </summary>
        public void ClearWater()
        {
            if (WaterMesh != null)
            {
                UnityEngine.Object.Destroy(WaterMesh);
                WaterMesh = null;
            }
        }

        #endregion

        #region Audio

        /// <summary>
        /// Add an audio zone to this chunk
        /// </summary>
        public void AddAudioZone(AudioSource audioSource)
        {
            if (audioSource != null && !AudioZones.Contains(audioSource))
            {
                AudioZones.Add(audioSource);
                audioSource.transform.SetParent(RootObject.transform);
            }
        }

        /// <summary>
        /// Clear all audio zones
        /// </summary>
        public void ClearAudioZones()
        {
            foreach (var audio in AudioZones)
            {
                if (audio != null)
                {
                    UnityEngine.Object.Destroy(audio.gameObject);
                }
            }
            AudioZones.Clear();
        }

        #endregion

        #region Asset Management

        /// <summary>
        /// Store loaded assets from bundle
        /// </summary>
        public void SetLoadedAssets(ChunkAssets assets, AssetBundle bundle)
        {
            LoadedAssets = assets;
            LoadedBundle = bundle;
        }

        /// <summary>
        /// Unload all assets and bundle
        /// </summary>
        public void UnloadAssets()
        {
            if (LoadedBundle != null)
            {
                LoadedBundle.Unload(true);
                LoadedBundle = null;
            }

            LoadedAssets = null;
        }

        #endregion

        #region Cleanup

        /// <summary>
        /// Complete cleanup of chunk - called when transitioning to Unloaded
        /// </summary>
        public void Cleanup()
        {
            ClearAllObjects();
            ClearBorderLinks();
            ClearWater();
            ClearAudioZones();
            UnloadAssets();
            DestroyRootObject();

            _neighbors.Clear();
        }

        #endregion

        #region Utility

        /// <summary>
        /// Check if a world position is inside this chunk's bounds
        /// </summary>
        public bool ContainsWorldPosition(Vector3 worldPosition)
        {
            var corner = Coordinate.ToWorldCorner();
            var size = ChunkCoord.CHUNK_SIZE;

            return worldPosition.x >= corner.x && worldPosition.x < corner.x + size &&
                   worldPosition.y >= corner.y && worldPosition.y < corner.y + size &&
                   worldPosition.z >= corner.z && worldPosition.z < corner.z + size;
        }

        /// <summary>
        /// Get bounds of this chunk
        /// </summary>
        public Bounds GetBounds()
        {
            var center = Coordinate.ToWorldPosition();
            var size = Vector3.one * ChunkCoord.CHUNK_SIZE;
            return new Bounds(center, size);
        }

        /// <summary>
        /// Calculate distance from a world position to this chunk's center
        /// </summary>
        public float DistanceFromPosition(Vector3 worldPosition)
        {
            return Vector3.Distance(Coordinate.ToWorldPosition(), worldPosition);
        }

        /// <summary>
        /// Get memory usage estimate in MB
        /// </summary>
        public float GetMemoryUsageMB()
        {
            float totalBytes = 0;

            // Rough estimates
            if (TerrainMeshFilter?.sharedMesh != null)
                totalBytes += GetMeshMemorySize(TerrainMeshFilter.sharedMesh);

            if (CollisionMesh != null)
                totalBytes += GetMeshMemorySize(CollisionMesh);

            if (WaterMesh != null)
            {
                var waterMeshFilter = WaterMesh.GetComponent<MeshFilter>();
                if (waterMeshFilter?.sharedMesh != null)
                    totalBytes += GetMeshMemorySize(waterMeshFilter.sharedMesh);
            }

            // Count GameObjects (rough estimate: 1KB per object)
            totalBytes += (PlacedObjects.Count + VegetationInstances.Count) * 1024;

            return totalBytes / (1024f * 1024f);
        }

        private float GetMeshMemorySize(Mesh mesh)
        {
            // Rough estimate: vertices + triangles + normals + UVs
            return (mesh.vertexCount * 32) + (mesh.triangles.Length * 4);
        }

        public override string ToString()
        {
            return $"Chunk {ChunkId} [{State}] - Objects: {PlacedObjects.Count}, Vegetation: {VegetationInstances.Count}";
        }

        #endregion
    }

    /// <summary>
    /// Component attached to chunk root GameObject for identification
    /// </summary>
    public class ChunkIdentifier : MonoBehaviour
    {
        public Chunk Chunk { get; private set; }

        public void Initialize(Chunk chunk)
        {
            Chunk = chunk;
        }
    }
}