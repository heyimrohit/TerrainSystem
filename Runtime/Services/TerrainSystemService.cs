using Aetheriaum.CoreSystem.Architecture.AbstractClasses;
using Aetheriaum.CoreSystem.Architecture.Interface;
using Aetheriaum.CoreSystem.Architecture.ServiceLocator;
using Aetheriaum.CoreSystem.BootStrap;
using Aetheriaum.CoreSystem.Pooling.Interface;
using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using Aetheriaum.TerrainSystem.Interfaces;
using Aetheriaum.TerrainSystem.Objects;
using Aetheriaum.TerrainSystem.Streaming;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Services
{
    /// <summary>
    /// Main terrain streaming system service.
    /// Integrates ChunkManager, StreamingManager, and AssetBundleLoader.
    /// This is the entry point for the entire terrain system.
    /// </summary>
    public class TerrainSystemService : BaseService, ITerrainSystem, IUpdatableService
    {
        [Header("System Configuration")]
        [SerializeField] private bool _debugMode = true;
        [SerializeField] private int _defaultViewDistance = 3;
        [SerializeField] private int _defaultUnloadDistance = 5;
        [SerializeField] private int _maxChunksPerFrame = 1;
        [SerializeField] private string _bundlePath = "";

        public override int InitializationPriority => 15; // After input, before character
        public override string ServiceName => "Terrain System";

        // Core systems
        private ChunkManager _chunkManager;
        private StreamingManager _streamingManager;
        private AssetBundleLoader _assetLoader;
        private TerrainObjectPool _objectPool;
        private ChunkObjectPlacer _objectPlacer;
        private VegetationScatterer _vegetationScatterer;

        private HashSet<ChunkCoord> _availableBundles = new HashSet<ChunkCoord>();

        // Hierarchy
        private GameObject _terrainRoot;
        private Transform _chunkParent;

        // State
        private Transform _streamingTarget;
        private bool _isStreaming;

        // Statistics
        private int _chunksLoadedThisFrame;
        private int _chunksUnloadedThisFrame;
        private List<float> _recentLoadTimes;
        private const int MAX_LOAD_TIME_SAMPLES = 100;

        // Events
        public event Action<Chunk> ChunkLoaded;
        public event Action<Chunk> ChunkUnloaded;

        #region Service Lifecycle

        protected override async Task OnInitializeAsync()
        {
            try
            {
                LogDebug("Initializing Terrain System...");

                // Create hierarchy
                CreateTerrainHierarchy();

                ScanAvailableBundles();

                // Initialize core systems
                InitializeChunkManager();
                InitializeAssetLoader();
                InitializeStreamingManager();
                InitializeObjectSystems();
                InitializeObjectPlacementSystems();
                // Connect systems
                ConnectSystems();

                LogDebug("Terrain System initialized successfully");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to initialize Terrain System: {ex.Message}\n{ex.StackTrace}");
                throw;
            }

            await Task.CompletedTask;
        }

        private void InitializeObjectSystems()
        {
            // Get core pooling system from your service locator
            var corePoolSystem = ServiceLocator.Get<IObjectPoolSystem>();

            // Initialize object pool
            var poolRoot = new GameObject("ObjectPool").transform;
            poolRoot.SetParent(_terrainRoot.transform);
            _objectPool = new TerrainObjectPool(corePoolSystem, poolRoot, _debugMode);

            // Initialize vegetation scatterer
            var terrainLayer = LayerMask.GetMask("Terrain");
            _vegetationScatterer = new VegetationScatterer(_objectPool, terrainLayer, _debugMode);

            // Initialize object placer
            _objectPlacer = new ChunkObjectPlacer(
                _objectPool,
                _vegetationScatterer,
                _chunkManager,
                terrainLayer,
                _debugMode);

            LogDebug("Object systems initialized");
        }

        protected override async Task OnShutdownAsync()
        {
            try
            {
                LogDebug("Shutting down Terrain System...");

                // Stop streaming
                PauseStreaming();

                // Unload all chunks
                _chunkManager?.UnloadAll();

                // Clear cache
                _assetLoader?.ClearCache();

                // Destroy hierarchy
                if (_terrainRoot != null)
                {
                    UnityEngine.Object.Destroy(_terrainRoot);
                }

                LogDebug("Terrain System shut down successfully");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error shutting down Terrain System: {ex}");
            }

            await Task.CompletedTask;
        }

        #endregion

        #region Initialization

        private void ScanAvailableBundles()
        {
            var chunksPath = Path.Combine(Application.streamingAssetsPath, "Chunks");

            if (!Directory.Exists(chunksPath))
            {
                Debug.LogWarning($"Chunks folder not found: {chunksPath}");
                return;
            }

            var bundleFiles = Directory.GetFiles(chunksPath, "*.bundle");

            foreach (var bundlePath in bundleFiles)
            {
                var fileName = Path.GetFileNameWithoutExtension(bundlePath);

                // Parse chunk coordinates from filename (e.g., "chunk_0_0_0")
                var parts = fileName.Split('_');
                if (parts.Length >= 4)
                {
                    if (int.TryParse(parts[1], out int x) &&
                        int.TryParse(parts[2], out int y) &&
                        int.TryParse(parts[3], out int z))
                    {
                        var coord = new ChunkCoord(x, y, z);
                        _availableBundles.Add(coord);
                    }
                }
            }

            Debug.Log($"Found {_availableBundles.Count} available chunk bundles");
        }

        private void CreateTerrainHierarchy()
        {
            _terrainRoot = new GameObject("TerrainSystem");
            UnityEngine.Object.DontDestroyOnLoad(_terrainRoot);

            var chunksContainer = new GameObject("Chunks");
            chunksContainer.transform.SetParent(_terrainRoot.transform);
            _chunkParent = chunksContainer.transform;

            LogDebug("Created terrain hierarchy");
        }

        private void InitializeChunkManager()
        {
            _chunkManager = new ChunkManager(_chunkParent, _debugMode);

            // Subscribe to events
            _chunkManager.ChunkCreated += OnChunkCreated;
            _chunkManager.ChunkDestroyed += OnChunkDestroyed;
            _chunkManager.ChunkStateChanged += OnChunkStateChanged;

            LogDebug("ChunkManager initialized");
        }

        private void InitializeAssetLoader()
        {
            // Use this MonoBehaviour as coroutine runner
            var runner = _terrainRoot.AddComponent<CoroutineRunner>();
            _assetLoader = new AssetBundleLoader(runner, _bundlePath, _debugMode);

            LogDebug("AssetBundleLoader initialized");
        }

        private void InitializeStreamingManager()
        {
            _streamingManager = new StreamingManager(_chunkManager, _debugMode);

            // Configure defaults
            _streamingManager.SetViewDistance(_defaultViewDistance);
            _streamingManager.SetUnloadDistance(_defaultUnloadDistance);
            _streamingManager.SetMaxChunksPerFrame(_maxChunksPerFrame);

            // Subscribe to events
            _streamingManager.ChunkLoadRequested += OnChunkLoadRequested;
            _streamingManager.ChunkUnloadRequested += OnChunkUnloadRequested;

            LogDebug("StreamingManager initialized");
        }

        private void ConnectSystems()
        {
            _recentLoadTimes = new List<float>();
            _isStreaming = false;

            LogDebug("Systems connected");
        }

        #endregion

        #region Update Loop

        //public void Update()
        //{
        //    if (!IsInitialized || !_isStreaming) return;

        //    _chunksLoadedThisFrame = 0;
        //    _chunksUnloadedThisFrame = 0;

        //    // Update streaming
        //    _streamingManager?.Update();
        //}

        public void Update()
        {
            if (!IsInitialized || !_isStreaming)
            {
                // ADD THIS DEBUG:
                if (Time.frameCount % 60 == 0) // Log once per second at 60fps
                {
                    Debug.Log($"[TerrainSystem] Update check - Initialized: {IsInitialized}, Streaming: {_isStreaming}, Target: {_streamingTarget?.name ?? "NULL"}");
                }
                return;
            }

            _chunksLoadedThisFrame = 0;
            _chunksUnloadedThisFrame = 0;

            _streamingManager?.Update();
        }


        public void FixedUpdate()
        {
            // Physics-related terrain updates would go here
        }

        #endregion

        #region Public API - Streaming Control

        public void SetStreamingTarget(Transform target)
        {
            _streamingTarget = target;
            _streamingManager?.SetTarget(target);

            if (target != null && !_isStreaming)
            {
                ResumeStreaming();
            }

            LogDebug($"Streaming target set to: {target?.name ?? "null"}");
        }

        public void UpdateStreaming()
        {
            _streamingManager?.Update();
        }

        public void PauseStreaming()
        {
            _isStreaming = false;
            _streamingManager?.Pause();
            LogDebug("Streaming paused");
        }

        public void ResumeStreaming()
        {
            _isStreaming = true;
            _streamingManager?.Resume();
            LogDebug("Streaming resumed");
        }

        #endregion

        #region Public API - Chunk Access

        public Chunk GetChunkAtPosition(Vector3 worldPosition)
        {
            return _chunkManager?.GetChunkAtWorldPosition(worldPosition);
        }

        public bool IsPositionLoaded(Vector3 worldPosition)
        {
            var coord = ChunkCoord.FromWorldPosition(worldPosition);
            return _chunkManager?.IsChunkLoaded(coord) ?? false;
        }

        #endregion

        #region Public API - Configuration

        public void SetViewDistance(int chunkRadius)
        {
            _defaultViewDistance = chunkRadius;
            _streamingManager?.SetViewDistance(chunkRadius);
            LogDebug($"View distance set to {chunkRadius} chunks");
        }

        public int GetViewDistance()
        {
            return _defaultViewDistance;
        }

        #endregion

        #region Event Handlers

        private void OnChunkCreated(Chunk chunk)
        {
            LogDebug($"Chunk created: {chunk.ChunkId}");
        }

        private void OnChunkDestroyed(Chunk chunk)
        {
            LogDebug($"Chunk destroyed: {chunk.ChunkId}");
        }

        private void OnChunkStateChanged(Chunk chunk, ChunkState oldState, ChunkState newState)
        {
            LogDebug($"Chunk {chunk.ChunkId} state: {oldState} -> {newState}");

            if (newState == ChunkState.Ready)
            {
                ChunkLoaded?.Invoke(chunk);
            }
            else if (newState == ChunkState.Unloaded)
            {
                ChunkUnloaded?.Invoke(chunk);
            }
        }

        
        private void OnChunkLoadRequested(ChunkCoord coord)
        {

            if (!_availableBundles.Contains(coord))
            {
                LogDebug($"Bundle not available for {coord}, skipping");
                _streamingManager?.MarkBundleMissing(coord);
                return;
            }

            LogDebug($"Load requested: {coord}");

            // Get or create chunk
            var chunk = _chunkManager.GetOrCreateChunk(coord);
            if (chunk == null)
            {
                Debug.LogError($"Failed to create chunk: {coord}");
                return;
            }

            // Transition to loading state
            if (!chunk.SetState(ChunkState.Loading))
            {
                Debug.LogWarning($"Cannot transition chunk {coord} to Loading state");
                return;
            }

            var loadStartTime = Time.realtimeSinceStartup;

            // Check if bundle exists BEFORE trying to load
            var bundlePath = Path.Combine(Application.streamingAssetsPath, "Chunks", coord.GetBundleName());

            if (!File.Exists(bundlePath))
            {
                // FALLBACK: Create procedural chunk if bundle doesn't exist
                Debug.LogWarning($"Bundle not found: {bundlePath}. Creating fallback geometry.");
                CreateFallbackChunk(chunk);
                return;
            }

            // Load assets asynchronously
            _assetLoader.LoadChunkAsync(
                coord,
                assets => OnChunkAssetsLoaded(chunk, assets, loadStartTime),
                error => OnChunkLoadError(chunk, error)
            );
        }

        private void CreateFallbackChunk(Chunk chunk)
        {
            try
            {
                LogDebug($"Creating fallback geometry for chunk {chunk.ChunkId}");

                // Create a simple plane mesh as placeholder
                var planeMesh = CreatePlaneMesh(ChunkCoord.CHUNK_SIZE);
                var defaultMat = CreateDefaultTerrainMaterial();

                // Create fallback assets
                var fallbackAssets = new ChunkAssets
                {
                    TerrainMeshLODs = new Mesh[] { planeMesh, planeMesh, planeMesh },
                    CollisionMesh = planeMesh,
                    Materials = new Material[] { defaultMat }
                };

                // Store assets
                chunk.SetLoadedAssets(fallbackAssets, null);

                // Transition to Loaded first
                chunk.SetState(ChunkState.Loaded);

                // Setup rendering
                chunk.SetupTerrainMesh(planeMesh, new[] { defaultMat }, 0);
                chunk.SetupCollision(planeMesh);

                // NOW mark as ready
                chunk.SetState(ChunkState.Ready);

                LogDebug($"Fallback chunk ready: {chunk.ChunkId}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error creating fallback chunk {chunk.ChunkId}: {ex}");
                chunk.SetState(ChunkState.Error);
            }
        }

        private Mesh CreatePlaneMesh(float size)
        {
            var mesh = new Mesh();
            mesh.name = "FallbackPlane";

            // Create a simple colored plane
            var resolution = 4;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            var normals = new List<Vector3>();
            var colors = new List<Color>();

            for (int z = 0; z <= resolution; z++)
            {
                for (int x = 0; x <= resolution; x++)
                {
                    float xPos = (x / (float)resolution) * size;
                    float zPos = (z / (float)resolution) * size;
                    float yPos = Mathf.PerlinNoise(xPos * 0.1f, zPos * 0.1f) * 3f;

                    vertices.Add(new Vector3(xPos, yPos, zPos));
                    normals.Add(Vector3.up);
                    colors.Add(new Color(0.3f, 0.8f, 0.3f)); // Green
                }
            }

            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    int i = z * (resolution + 1) + x;

                    triangles.Add(i);
                    triangles.Add(i + resolution + 1);
                    triangles.Add(i + 1);

                    triangles.Add(i + 1);
                    triangles.Add(i + resolution + 1);
                    triangles.Add(i + resolution + 2);
                }
            }

            mesh.vertices = vertices.ToArray();
            mesh.triangles = triangles.ToArray();
            mesh.normals = normals.ToArray();
            mesh.colors = colors.ToArray();
            mesh.RecalculateBounds();

            return mesh;
        }

        private void OnChunkUnloadRequested(ChunkCoord coord)
        {
            LogDebug($"Unload requested: {coord}");
            _chunkManager?.UnloadChunk(coord);
            _assetLoader?.UnloadChunk(coord, true);
            _chunksUnloadedThisFrame++;
        }

        private void OnChunkAssetsLoaded(Chunk chunk, ChunkAssets assets, float loadStartTime)
        {
            try
            {
                // Track load time
                var loadTime = Time.realtimeSinceStartup - loadStartTime;
                TrackLoadTime(loadTime);

                LogDebug($"Assets loaded for {chunk.ChunkId} in {loadTime * 1000f:F2}ms");

                // Store assets
                chunk.SetLoadedAssets(assets, null);

                // Transition to loaded state
                chunk.SetState(ChunkState.Loaded);

                // Setup rendering
                SetupChunkRendering(chunk, assets);

                // Setup collision
                if (assets.CollisionMesh != null)
                {
                    chunk.SetupCollision(assets.CollisionMesh);
                }

                // Setup water
                if (assets.WaterMesh != null)
                {
                    // Water setup will be handled by WaterManager in Phase 6
                    // For now, just basic setup
                    chunk.SetupWater(assets.WaterMesh, CreateDefaultWaterMaterial());
                }

                // Transition to ready state
                chunk.SetState(ChunkState.Ready);

                _chunksLoadedThisFrame++;

                LogDebug($"Chunk {chunk.ChunkId} is now ready");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error setting up chunk {chunk.ChunkId}: {ex}");
                chunk.SetState(ChunkState.Error);
            }
        }

        private void InitializeObjectPlacementSystems()
        {
            try
            {
                LogDebug("Initializing object placement systems...");

                // Get the core pooling system from Bootstrap
                var corePoolSystem = Bootstrap.GetService<IObjectPoolSystem>();
                if (corePoolSystem == null)
                {
                    Debug.LogError("IObjectPoolSystem not found! Object placement will not work.");
                    return;
                }

                // Create pool root
                var poolRoot = new GameObject("ObjectPool").transform;
                poolRoot.SetParent(_terrainRoot.transform);

                // Initialize terrain object pool
                _objectPool = new TerrainObjectPool(corePoolSystem, poolRoot, _debugMode);
                LogDebug("TerrainObjectPool initialized");

                // Initialize vegetation scatterer
                var terrainLayer = LayerMask.GetMask("Terrain");
                if (terrainLayer == 0)
                {
                    Debug.LogWarning("Terrain layer not found, using default layer mask");
                    terrainLayer = -1; // All layers
                }
                _vegetationScatterer = new VegetationScatterer(_objectPool, terrainLayer, _debugMode);
                LogDebug("VegetationScatterer initialized");

                // Initialize object placer
                _objectPlacer = new ChunkObjectPlacer(
                    _objectPool,
                    _vegetationScatterer,
                    _chunkManager,
                    terrainLayer,
                    _debugMode
                );
                LogDebug("ChunkObjectPlacer initialized");

                LogDebug("Object placement systems initialized successfully");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Failed to initialize object placement systems: {ex}");
                throw;
            }
        }


        private void OnChunkLoadError(Chunk chunk, string error)
        {
            Debug.LogError($"Failed to load chunk {chunk.ChunkId}: {error}");
            chunk.SetState(ChunkState.Error);
        }

        #endregion

        #region Chunk Setup Helpers

        private void SetupChunkRendering(Chunk chunk, ChunkAssets assets)
        {
            if (assets.TerrainMeshLODs == null || assets.TerrainMeshLODs.Length == 0)
            {
                Debug.LogError($"No terrain meshes found for chunk {chunk.ChunkId}");
                return;
            }

            // Start with LOD 0 (highest detail)
            var mesh = assets.TerrainMeshLODs[0];
            var materials = assets.Materials ?? new Material[] { CreateDefaultTerrainMaterial() };

            chunk.SetupTerrainMesh(mesh, materials, 0);
        }

        private Material CreateDefaultTerrainMaterial()
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.5f, 0.6f, 0.4f); // Greenish terrain
            return mat;
        }

        private Material CreateDefaultWaterMaterial()
        {
            var mat = new Material(Shader.Find("Standard"));
            mat.color = new Color(0.2f, 0.4f, 0.8f, 0.7f);
            mat.SetFloat("_Mode", 3); // Transparent mode
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;
            return mat;
        }

        #endregion

        #region Statistics

        public TerrainSystemStats GetSystemStats()
        {
            var chunkStats = _chunkManager?.GetStats() ?? default;
            var loaderStats = _assetLoader?.GetStats() ?? default;
            var streamingStats = _streamingManager?.GetStats() ?? default;

            return new TerrainSystemStats
            {
                LoadedChunks = chunkStats.StateDistribution.GetValueOrDefault(ChunkState.Loaded, 0) +
                              chunkStats.StateDistribution.GetValueOrDefault(ChunkState.Ready, 0),
                ReadyChunks = chunkStats.StateDistribution.GetValueOrDefault(ChunkState.Ready, 0),
                LoadingChunks = chunkStats.StateDistribution.GetValueOrDefault(ChunkState.Loading, 0),
                TotalMemoryMB = chunkStats.EstimatedMemoryMB,
                AvgLoadTimeMS = loaderStats.AverageLoadTimeMS,
                ChunksLoadedThisFrame = _chunksLoadedThisFrame,
                ChunksUnloadedThisFrame = _chunksUnloadedThisFrame,
                StreamingTargetPosition = _streamingTarget != null ? _streamingTarget.position : Vector3.zero,
                ViewDistanceChunks = _defaultViewDistance
            };
        }

        private void TrackLoadTime(float loadTime)
        {
            _recentLoadTimes.Add(loadTime);
            if (_recentLoadTimes.Count > MAX_LOAD_TIME_SAMPLES)
            {
                _recentLoadTimes.RemoveAt(0);
            }
        }

        #endregion

        #region Debug

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[{ServiceName}] {message}");
            }
        }

        [ContextMenu("Debug System Status")]
        private void DebugSystemStatus()
        {
            var stats = GetSystemStats();
            Debug.Log($"=== TERRAIN SYSTEM STATUS ===\n{stats}");

            var chunkStats = _chunkManager?.GetStats();
            if (chunkStats.HasValue)
            {
                Debug.Log($"\n{chunkStats.Value}");
            }

            var streamingStats = _streamingManager?.GetStats();
            if (streamingStats.HasValue)
            {
                Debug.Log($"\n{streamingStats.Value}");
            }
        }

        [ContextMenu("Validate Chunk Manager")]
        private void ValidateChunkManager()
        {
            if (_chunkManager != null)
            {
                bool isValid = _chunkManager.ValidateIntegrity();
                Debug.Log($"Chunk Manager Integrity: {(isValid ? "VALID" : "INVALID")}");
            }
        }

        #endregion
    }

    /// <summary>
    /// Simple MonoBehaviour for running coroutines
    /// </summary>
    internal class CoroutineRunner : MonoBehaviour
    {
        // Empty class - just needs to exist for StartCoroutine
    }
}