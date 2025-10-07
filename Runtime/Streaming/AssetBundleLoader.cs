using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;
using Aetheriaum.TerrainSystem.Interfaces;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Streaming
{
    /// <summary>
    /// Handles asynchronous loading of chunk asset bundles.
    /// Responsibilities:
    /// - Load chunk_X_Y_Z.bundle files from disk asynchronously
    /// - Cache loaded bundles with reference counting
    /// - Unload bundles and free memory when chunk unloaded
    /// - Handle missing/corrupted bundles gracefully
    /// </summary>
    public class AssetBundleLoader : IChunkLoader
    {
        // Configuration
        private string _bundlePath;
        private bool _debugMode;

        // Cache: coordinate -> bundle
        private Dictionary<ChunkCoord, AssetBundle> _bundleCache;

        // Reference counting for shared assets
        private Dictionary<ChunkCoord, int> _referenceCount;

        // Active load operations
        private Dictionary<ChunkCoord, AssetBundleCreateRequest> _activeLoads;

        // Pending callbacks
        private Dictionary<ChunkCoord, List<LoadCallback>> _pendingCallbacks;

        // Statistics
        private int _totalBundlesLoaded;
        private float _totalLoadTime;
        private int _cacheHits;
        private int _cacheMisses;
        private int _loadFailures;

        // Coroutine runner
        private MonoBehaviour _coroutineRunner;

        public AssetBundleLoader(MonoBehaviour coroutineRunner, string bundlePath = null, bool debugMode = true)
        {
            _coroutineRunner = coroutineRunner ?? throw new ArgumentNullException(nameof(coroutineRunner));
            _bundlePath = bundlePath ?? Path.Combine(Application.streamingAssetsPath, "Chunks");
            _debugMode = debugMode;

            _bundleCache = new Dictionary<ChunkCoord, AssetBundle>();
            _referenceCount = new Dictionary<ChunkCoord, int>();
            _activeLoads = new Dictionary<ChunkCoord, AssetBundleCreateRequest>();
            _pendingCallbacks = new Dictionary<ChunkCoord, List<LoadCallback>>();

            LogDebug($"AssetBundleLoader initialized. Bundle path: {_bundlePath}");
        }

        #region Public API

        /// <summary>
        /// Load chunk bundle asynchronously
        /// </summary>
        public void LoadChunkAsync(ChunkCoord coord, Action<ChunkAssets> onComplete, Action<string> onError)
        {
            if (!coord.IsValid())
            {
                onError?.Invoke($"Invalid chunk coordinate: {coord}");
                return;
            }

            // Check cache first
            if (_bundleCache.TryGetValue(coord, out var cachedBundle))
            {
                _cacheHits++;
                _referenceCount[coord]++;
                LogDebug($"Cache hit for {coord} (refs: {_referenceCount[coord]})");

                // Extract assets from cached bundle
                var assets = ExtractAssetsFromBundle(cachedBundle, coord);
                onComplete?.Invoke(assets);
                return;
            }

            _cacheMisses++;

            // Check if already loading
            if (_activeLoads.ContainsKey(coord))
            {
                LogDebug($"Bundle {coord} already loading, queuing callback");
                if (!_pendingCallbacks.ContainsKey(coord))
                {
                    _pendingCallbacks[coord] = new List<LoadCallback>();
                }
                _pendingCallbacks[coord].Add(new LoadCallback(onComplete, onError));
                return;
            }

            // Start new load
            _pendingCallbacks[coord] = new List<LoadCallback> { new LoadCallback(onComplete, onError) };
            _coroutineRunner.StartCoroutine(LoadBundleCoroutine(coord));
        }

        /// <summary>
        /// Unload chunk bundle
        /// </summary>
        public void UnloadChunk(ChunkCoord coord, bool unloadAllAssets)
        {
            if (!_bundleCache.ContainsKey(coord))
            {
                LogDebug($"Attempted to unload non-cached bundle: {coord}");
                return;
            }

            // Decrement reference count
            _referenceCount[coord]--;

            // Only unload if no more references
            if (_referenceCount[coord] <= 0)
            {
                var bundle = _bundleCache[coord];
                bundle.Unload(unloadAllAssets);

                _bundleCache.Remove(coord);
                _referenceCount.Remove(coord);

                LogDebug($"Unloaded bundle {coord} (unloadAllAssets: {unloadAllAssets})");
            }
            else
            {
                LogDebug($"Bundle {coord} still has {_referenceCount[coord]} references");
            }
        }

        /// <summary>
        /// Check if bundle is in cache
        /// </summary>
        public bool IsBundleCached(ChunkCoord coord)
        {
            return _bundleCache.ContainsKey(coord);
        }

        /// <summary>
        /// Clear entire cache
        /// </summary>
        public void ClearCache()
        {
            LogDebug($"Clearing cache ({_bundleCache.Count} bundles)");

            foreach (var bundle in _bundleCache.Values)
            {
                if (bundle != null)
                {
                    bundle.Unload(true);
                }
            }

            _bundleCache.Clear();
            _referenceCount.Clear();
        }

        /// <summary>
        /// Get loader statistics
        /// </summary>
        public LoaderStats GetStats()
        {
            var avgLoadTime = _totalBundlesLoaded > 0 ? (_totalLoadTime / _totalBundlesLoaded) * 1000f : 0f;

            return new LoaderStats
            {
                TotalBundlesLoaded = _totalBundlesLoaded,
                CachedBundles = _bundleCache.Count,
                ActiveLoads = _activeLoads.Count,
                TotalLoadTimeSeconds = _totalLoadTime,
                AverageLoadTimeMS = avgLoadTime
            };
        }

        #endregion

        #region Bundle Loading

        private IEnumerator LoadBundleCoroutine(ChunkCoord coord)
        {
            var startTime = Time.realtimeSinceStartup;
            var bundlePath = GetBundlePath(coord);

            LogDebug($"Loading bundle: {bundlePath}");

            // Check if file exists
            if (!File.Exists(bundlePath))
            {
                var error = $"Bundle file not found: {bundlePath}";
                HandleLoadError(coord, error);
                _loadFailures++;
                yield break;
            }

            // Start async load
            var loadRequest = AssetBundle.LoadFromFileAsync(bundlePath);
            _activeLoads[coord] = loadRequest;

            yield return loadRequest;

            // Remove from active loads
            _activeLoads.Remove(coord);

            // Check for errors
            if (loadRequest.assetBundle == null)
            {
                var error = $"Failed to load bundle: {bundlePath}";
                HandleLoadError(coord, error);
                _loadFailures++;
                yield break;
            }

            // Cache bundle
            var bundle = loadRequest.assetBundle;
            _bundleCache[coord] = bundle;
            _referenceCount[coord] = 1;

            // Track statistics
            var loadTime = Time.realtimeSinceStartup - startTime;
            _totalLoadTime += loadTime;
            _totalBundlesLoaded++;

            LogDebug($"Loaded bundle {coord} in {loadTime * 1000f:F2}ms");

            // Extract assets
            ChunkAssets assets = null;
            try
            {
                assets = ExtractAssetsFromBundle(bundle, coord);
            }
            catch (Exception ex)
            {
                var error = $"Failed to extract assets from bundle {coord}: {ex.Message}";
                HandleLoadError(coord, error);
                yield break;
            }

            // Invoke callbacks
            if (_pendingCallbacks.TryGetValue(coord, out var callbacks))
            {
                foreach (var callback in callbacks)
                {
                    try
                    {
                        callback.OnComplete?.Invoke(assets);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"Error in load callback for {coord}: {ex}");
                    }
                }
                _pendingCallbacks.Remove(coord);
            }
        }

        private void HandleLoadError(ChunkCoord coord, string error)
        {
            Debug.LogError($"[AssetBundleLoader] {error}");

            if (_pendingCallbacks.TryGetValue(coord, out var callbacks))
            {
                foreach (var callback in callbacks)
                {
                    try
                    {
                        callback.OnError?.Invoke(error);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"Error in error callback for {coord}: {ex}");
                    }
                }
                _pendingCallbacks.Remove(coord);
            }
        }

        #endregion

        #region Asset Extraction

        private ChunkAssets ExtractAssetsFromBundle(AssetBundle bundle, ChunkCoord coord)
        {
            var assets = new ChunkAssets();

            try
            {
                // Load terrain meshes (3 LOD levels)
                assets.TerrainMeshLODs = new Mesh[3];
                assets.TerrainMeshLODs[0] = bundle.LoadAsset<Mesh>("terrain_mesh_LOD0");
                assets.TerrainMeshLODs[1] = bundle.LoadAsset<Mesh>("terrain_mesh_LOD1");
                assets.TerrainMeshLODs[2] = bundle.LoadAsset<Mesh>("terrain_mesh_LOD2");

                // Load collision mesh
                assets.CollisionMesh = bundle.LoadAsset<Mesh>("collision_mesh");

                // Load NavMesh data
                assets.NavMeshData = bundle.LoadAsset<UnityEngine.AI.NavMeshData>("navmesh_data");

                // Load placement data JSON
                var placementJson = bundle.LoadAsset<TextAsset>("placement_data");
                if (placementJson != null)
                {
                    assets.ObjectPlacement = JsonUtility.FromJson<PlacementData>(placementJson.text);
                }
                else
                {
                    assets.ObjectPlacement = new PlacementData();
                }

                // Load water mesh (optional)
                assets.WaterMesh = bundle.LoadAsset<Mesh>("water_mesh");

                // Load minimap texture
                assets.MinimapTexture = bundle.LoadAsset<Texture2D>("minimap_texture");

                // Load audio zones JSON
                var audioJson = bundle.LoadAsset<TextAsset>("audio_zones");
                if (audioJson != null)
                {
                    var audioWrapper = JsonUtility.FromJson<AudioZonesWrapper>(audioJson.text);
                    assets.AudioZones = audioWrapper.audio_zones;
                }
                else
                {
                    assets.AudioZones = Array.Empty<AudioZoneData>();
                }

                // Load climbable data JSON
                var climbableJson = bundle.LoadAsset<TextAsset>("climbable_data");
                if (climbableJson != null)
                {
                    assets.SurfaceData = JsonUtility.FromJson<ClimbableData>(climbableJson.text);
                }
                else
                {
                    assets.SurfaceData = new ClimbableData();
                }

                // Load materials
                assets.Materials = bundle.LoadAssetWithSubAssets<Material>("materials");
                if (assets.Materials == null || assets.Materials.Length == 0)
                {
                    // Create default material if none found
                    assets.Materials = new Material[] { new Material(Shader.Find("Standard")) };
                    Debug.LogWarning($"No materials found in bundle {coord}, using default");
                }

                // Validate required assets
                if (!assets.IsValid())
                {
                    throw new Exception($"Bundle {coord} is missing required assets");
                }

                LogDebug($"Successfully extracted assets from bundle {coord}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"Error extracting assets from bundle {coord}: {ex}");
                throw;
            }

            return assets;
        }

        #endregion

        #region Utility

        private string GetBundlePath(ChunkCoord coord)
        {
            var fileName = coord.GetBundleName(); // Returns "chunk_X_Y_Z.bundle"

            // FIX: Use correct path for StreamingAssets
            #if UNITY_EDITOR
                        // In Editor, use direct path
                        return Path.Combine(Application.streamingAssetsPath, "Chunks", fileName);
            #elif UNITY_ANDROID
                    // Android uses a special path
                    return Path.Combine(Application.streamingAssetsPath, "Chunks", fileName);
            #else
                    // Standalone builds
                    return Path.Combine(Application.streamingAssetsPath, "Chunks", fileName);
            #endif
        }

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[AssetBundleLoader] {message}");
            }
        }

        #endregion
    }

    /// <summary>
    /// Callback wrapper for load operations
    /// </summary>
    internal struct LoadCallback
    {
        public Action<ChunkAssets> OnComplete;
        public Action<string> OnError;

        public LoadCallback(Action<ChunkAssets> onComplete, Action<string> onError)
        {
            OnComplete = onComplete;
            OnError = onError;
        }
    }

    /// <summary>
    /// JSON wrapper for audio zones array
    /// </summary>
    [System.Serializable]
    internal class AudioZonesWrapper
    {
        public AudioZoneData[] audio_zones;
    }
}