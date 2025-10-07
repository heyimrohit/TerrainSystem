using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Aetheriaum.TerrainSystem.Streaming
{
    /// <summary>
    /// Manages terrain chunk streaming based on player position.
    /// Responsibilities:
    /// - Monitor player position every frame
    /// - Determine which chunks should be loaded/unloaded based on view distance
    /// - Prioritize loading closest chunks first
    /// - Enforce frame budget (max chunks loaded per frame)
    /// - Preload chunks ahead of player movement direction
    /// </summary>
    public class StreamingManager : IStreamingManager
    {
        // Configuration
        private int _viewDistance = 8;      // chunks radius (256m)
        private int _unloadDistance = 12;   // chunks radius
        private int _maxChunksPerFrame = 2;
        private int _preloadDistance = 2;   // chunks ahead
        private float _updateInterval = 0.1f; // check every 0.1 seconds

        // Target tracking
        private Transform _target;
        private Vector3 _lastTargetPosition;
        private Vector3 _targetVelocity;
        private ChunkCoord _currentChunkCoord;
        private ChunkCoord _lastChunkCoord;

        // State
        private bool _isPaused;
        private float _lastUpdateTime;
        private bool _debugMode;

        // Chunk tracking
        private IChunkManager _chunkManager;
        private HashSet<ChunkCoord> _loadedChunks;
        private Queue<ChunkLoadRequest> _loadQueue;
        private HashSet<ChunkCoord> _chunksToUnload;

        // Statistics
        private int _chunksLoadedThisFrame;
        private int _chunksUnloadedThisFrame;
        private float _totalUpdateTime;
        private int _updateCount;

        // Events
        public event Action<ChunkCoord> ChunkLoadRequested;
        public event Action<ChunkCoord> ChunkUnloadRequested;
        private readonly HashSet<ChunkCoord> _missingBundles = new HashSet<ChunkCoord>();

        public bool IsPaused => _isPaused;

        public StreamingManager(IChunkManager chunkManager, bool debugMode = false)
        {
            _chunkManager = chunkManager ?? throw new ArgumentNullException(nameof(chunkManager));
            _debugMode = debugMode;

            _loadedChunks = new HashSet<ChunkCoord>();
            _loadQueue = new Queue<ChunkLoadRequest>();
            _chunksToUnload = new HashSet<ChunkCoord>();
            _lastTargetPosition = Vector3.zero;
            _currentChunkCoord = ChunkCoord.Invalid;
            _lastChunkCoord = ChunkCoord.Invalid;

            LogDebug("StreamingManager initialized");
        }

        #region Target Management

        public void SetTarget(Transform target)
        {
            if (_target == target) return;

            _target = target;

            if (_target != null)
            {
                _lastTargetPosition = _target.position;
                _currentChunkCoord = ChunkCoord.FromWorldPosition(_target.position);
                _lastChunkCoord = _currentChunkCoord;

                LogDebug($"Streaming target set to: {_target.name} at chunk {_currentChunkCoord}");

                // Force immediate update
                _lastUpdateTime = 0;
            }
        }

        public Transform GetTarget()
        {
            return _target;
        }

        #endregion

        #region Configuration


        public void MarkBundleMissing(ChunkCoord coord)
        {
            _missingBundles.Add(coord);
            LogDebug($"Marked bundle as missing: {coord}");
        }


        public void SetViewDistance(int chunkRadius)
        {
            if (chunkRadius < 1 || chunkRadius > 32)
            {
                Debug.LogWarning($"Invalid view distance: {chunkRadius}. Must be 1-32.");
                return;
            }

            _viewDistance = chunkRadius;
            LogDebug($"View distance set to {_viewDistance} chunks ({_viewDistance * ChunkCoord.CHUNK_SIZE}m)");
        }

        public void SetUnloadDistance(int chunkRadius)
        {
            if (chunkRadius <= _viewDistance)
            {
                Debug.LogWarning($"Unload distance ({chunkRadius}) must be greater than view distance ({_viewDistance})");
                return;
            }

            _unloadDistance = chunkRadius;
            LogDebug($"Unload distance set to {_unloadDistance} chunks");
        }

        public void SetMaxChunksPerFrame(int maxChunks)
        {
            _maxChunksPerFrame = Mathf.Max(1, maxChunks);
            LogDebug($"Max chunks per frame set to {_maxChunksPerFrame}");
        }

        #endregion

        #region Update Loop

        public void Update()
        {
            if (_isPaused || _target == null) return;

            // Throttle updates
            if (Time.time - _lastUpdateTime < _updateInterval)
                return;

            var startTime = Time.realtimeSinceStartup;

            _chunksLoadedThisFrame = 0;
            _chunksUnloadedThisFrame = 0;

            // Update target tracking
            UpdateTargetTracking();

            // Process chunk streaming
            ProcessChunkStreaming();

            _lastUpdateTime = Time.time;

            // Track performance
            var updateTime = (Time.realtimeSinceStartup - startTime) * 1000f;
            _totalUpdateTime += updateTime;
            _updateCount++;

            if (_debugMode && (_chunksLoadedThisFrame > 0 || _chunksUnloadedThisFrame > 0))
            {
                LogDebug($"Frame update: +{_chunksLoadedThisFrame} -{_chunksUnloadedThisFrame} ({updateTime:F2}ms)");
            }
        }

        private void UpdateTargetTracking()
        {
            if (_target == null) return;

            var currentPosition = _target.position;

            // Calculate velocity for prediction
            _targetVelocity = (currentPosition - _lastTargetPosition) / _updateInterval;
            _lastTargetPosition = currentPosition;

            // Update current chunk
            _lastChunkCoord = _currentChunkCoord;
            _currentChunkCoord = ChunkCoord.FromWorldPosition(currentPosition);

            // CRITICAL FIX: Validate player is in valid chunk bounds
            if (!_currentChunkCoord.IsValid())
            {
                Debug.LogWarning($"[StreamingManager] Player at {currentPosition} is outside valid chunk bounds! " +
                                $"Chunk coord: {_currentChunkCoord}");
                return; // Don't process streaming for invalid positions
            }

            // Log chunk transitions
            if (_currentChunkCoord != _lastChunkCoord)
            {
                LogDebug($"Target moved to chunk {_currentChunkCoord} at world pos {currentPosition} " +
                        $"(velocity: {_targetVelocity.magnitude:F1} m/s)");
            }
        }

        private void ProcessChunkStreaming()
        {
            // Determine what needs to be loaded/unloaded
            DetermineChunkLists();

            // Unload distant chunks first (free memory)
            ProcessUnloads();

            // Load new chunks (respecting frame budget)
            ProcessLoads();
        }

        #endregion

        #region Chunk Determination

        private void DetermineChunkLists()
        {
            _loadQueue.Clear();
            _chunksToUnload.Clear();

            // Get chunks that should be loaded (within view distance)
            var chunksToLoad = GetChunksInViewDistance();

            // Get chunks that should be unloaded (beyond unload distance)
            var loadedChunks = _chunkManager.GetChunksByState(ChunkState.Ready)
                .Concat(_chunkManager.GetChunksByState(ChunkState.Loaded))
                .Concat(_chunkManager.GetChunksByState(ChunkState.Loading));

            foreach (var chunk in loadedChunks)
            {
                var distance = chunk.Coordinate.HorizontalDistanceTo(_currentChunkCoord);
                if (distance > _unloadDistance)
                {
                    _chunksToUnload.Add(chunk.Coordinate);
                }
            }

            // Prioritize loads
            foreach (var coord in chunksToLoad)
            {
                if (!_chunkManager.IsChunkLoaded(coord))
                {
                    var priority = CalculatePriority(coord);
                    _loadQueue.Enqueue(new ChunkLoadRequest(coord, priority));
                }
            }

            // Sort load queue by priority
            var sortedRequests = _loadQueue.OrderByDescending(r => r.Priority).ToList();
            _loadQueue.Clear();
            foreach (var request in sortedRequests)
            {
                _loadQueue.Enqueue(request);
            }
        }

        private List<ChunkCoord> GetChunksInViewDistance()
        {
            var chunks = new List<ChunkCoord>();
            var viewDistSquared = _viewDistance * _viewDistance;

            // Calculate the range of chunks to check
            int minX = Mathf.Max(0, _currentChunkCoord.x - _viewDistance);
            int maxX = Mathf.Min(ChunkCoord.CHUNKS_PER_AXIS - 1, _currentChunkCoord.x + _viewDistance);
            int minZ = Mathf.Max(0, _currentChunkCoord.z - _viewDistance);
            int maxZ = Mathf.Min(ChunkCoord.CHUNKS_PER_AXIS - 1, _currentChunkCoord.z + _viewDistance);

            for (int x = minX; x <= maxX; x++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    // FIX: Use the player's current Y level instead of hardcoded 0
                    int y = _currentChunkCoord.y;

                    var coord = new ChunkCoord(x, y, z);

                    // Validate chunk is within world bounds
                    if (!coord.IsValid())
                    {
                        continue;
                    }

                    // Distance check (circular loading) - only check horizontal distance
                    var dx = x - _currentChunkCoord.x;
                    var dz = z - _currentChunkCoord.z;
                    var distSquared = dx * dx + dz * dz;

                    if (distSquared <= viewDistSquared)
                    {
                        chunks.Add(coord);
                    }
                }
            }

            return chunks;
        }

        //private List<ChunkCoord> GetChunksInViewDistance()
        //{
        //    var chunks = new List<ChunkCoord>();
        //    var viewDistSquared = _viewDistance * _viewDistance;

        //    // Calculate the range of chunks to check
        //    int minX = Mathf.Max(0, _currentChunkCoord.x - _viewDistance);
        //    int maxX = Mathf.Min(ChunkCoord.CHUNKS_PER_AXIS - 1, _currentChunkCoord.x + _viewDistance);
        //    int minZ = Mathf.Max(0, _currentChunkCoord.z - _viewDistance);
        //    int maxZ = Mathf.Min(ChunkCoord.CHUNKS_PER_AXIS - 1, _currentChunkCoord.z + _viewDistance);

        //    for (int x = minX; x <= maxX; x++)
        //    {
        //        for (int z = minZ; z <= maxZ; z++)
        //        {
        //            // Only load ground level chunks (Y=0) for now
        //            int y = 0;

        //            var coord = new ChunkCoord(x, y, z);

        //            // Validate chunk is within world bounds
        //            if (!coord.IsValid())
        //            {
        //                continue;
        //            }

        //            // Distance check (circular loading)
        //            var dx = x - _currentChunkCoord.x;
        //            var dz = z - _currentChunkCoord.z;
        //            var distSquared = dx * dx + dz * dz;

        //            if (distSquared <= viewDistSquared)
        //            {
        //                chunks.Add(coord);
        //            }
        //        }
        //    }

        //    return chunks;
        //}

        private float CalculatePriority(ChunkCoord coord)
        {
            // Base priority on distance (closer = higher priority)
            var distance = coord.HorizontalDistanceTo(_currentChunkCoord);
            var distancePriority = _viewDistance - distance;

            // Bonus priority for chunks in movement direction
            var movementBonus = 0f;
            if (_targetVelocity.magnitude > 1f)
            {
                var toChunk = (coord.ToWorldPosition() - _lastTargetPosition).normalized;
                var movementDir = _targetVelocity.normalized;
                var alignment = Vector3.Dot(new Vector3(toChunk.x, 0, toChunk.z),
                                          new Vector3(movementDir.x, 0, movementDir.z));

                if (alignment > 0.5f) // In front of player
                {
                    movementBonus = 2f * alignment;
                }
            }

            // Bonus for current Y level
            var levelBonus = (coord.y == _currentChunkCoord.y) ? 1f : 0f;

            return distancePriority + movementBonus + levelBonus;
        }

        #endregion

        #region Load/Unload Processing

        private void ProcessLoads()
        {
            int loaded = 0;

            while (_loadQueue.Count > 0 && loaded < _maxChunksPerFrame)
            {
                var request = _loadQueue.Dequeue();

                // SKIP if we know this bundle doesn't exist
                if (_missingBundles.Contains(request.Coordinate))
                {
                    continue;
                }

                // Check if chunk already exists
                var existingChunk = _chunkManager.GetChunk(request.Coordinate);
                if (existingChunk != null && existingChunk.State != ChunkState.Unloaded)
                {
                    continue;
                }

                // Double-check it's not already loading
                if (_chunkManager.IsChunkLoaded(request.Coordinate))
                {
                    continue;
                }

                // Request load
                ChunkLoadRequested?.Invoke(request.Coordinate);
                _loadedChunks.Add(request.Coordinate);

                loaded++;
                _chunksLoadedThisFrame++;
            }
        }

        private void ProcessUnloads()
        {
            foreach (var coord in _chunksToUnload)
            {
                if (_chunkManager.IsChunkLoaded(coord))
                {
                    ChunkUnloadRequested?.Invoke(coord);
                    _loadedChunks.Remove(coord);
                    _chunksUnloadedThisFrame++;
                }
            }
        }

        #endregion

        #region Query Methods

        public List<ChunkCoord> GetChunksToLoad()
        {
            return _loadQueue.Select(r => r.Coordinate).ToList();
        }

        public List<ChunkCoord> GetChunksToUnload()
        {
            return new List<ChunkCoord>(_chunksToUnload);
        }

        #endregion

        #region Control

        public void Pause()
        {
            _isPaused = true;
            LogDebug("Streaming paused");
        }

        public void Resume()
        {
            _isPaused = false;
            _lastUpdateTime = 0; // Force immediate update
            LogDebug("Streaming resumed");
        }

        #endregion

        #region Statistics

        public StreamingStats GetStats()
        {
            return new StreamingStats
            {
                CurrentChunk = _currentChunkCoord,
                TargetPosition = _target != null ? _target.position : Vector3.zero,
                TargetVelocity = _targetVelocity.magnitude,
                ViewDistance = _viewDistance,
                UnloadDistance = _unloadDistance,
                LoadQueueSize = _loadQueue.Count,
                UnloadQueueSize = _chunksToUnload.Count,
                LoadedChunksCount = _loadedChunks.Count,
                ChunksLoadedThisFrame = _chunksLoadedThisFrame,
                ChunksUnloadedThisFrame = _chunksUnloadedThisFrame,
                AverageUpdateTimeMS = _updateCount > 0 ? _totalUpdateTime / _updateCount : 0f,
                IsPaused = _isPaused
            };
        }

        #endregion

        private void LogDebug(string message)
        {
            if (_debugMode)
            {
                Debug.Log($"[StreamingManager] {message}");
            }
        }
    }

    /// <summary>
    /// Chunk load request with priority
    /// </summary>
    internal struct ChunkLoadRequest
    {
        public ChunkCoord Coordinate;
        public float Priority;

        public ChunkLoadRequest(ChunkCoord coordinate, float priority)
        {
            Coordinate = coordinate;
            Priority = priority;
        }
    }

    /// <summary>
    /// Streaming statistics
    /// </summary>
    [System.Serializable]
    public struct StreamingStats
    {
        public ChunkCoord CurrentChunk;
        public Vector3 TargetPosition;
        public float TargetVelocity;
        public int ViewDistance;
        public int UnloadDistance;
        public int LoadQueueSize;
        public int UnloadQueueSize;
        public int LoadedChunksCount;
        public int ChunksLoadedThisFrame;
        public int ChunksUnloadedThisFrame;
        public float AverageUpdateTimeMS;
        public bool IsPaused;

        public override string ToString()
        {
            return $"Streaming Stats:\n" +
                   $"  Current Chunk: {CurrentChunk}\n" +
                   $"  Velocity: {TargetVelocity:F1} m/s\n" +
                   $"  View/Unload: {ViewDistance}/{UnloadDistance} chunks\n" +
                   $"  Queues: Load={LoadQueueSize}, Unload={UnloadQueueSize}\n" +
                   $"  This Frame: +{ChunksLoadedThisFrame} -{ChunksUnloadedThisFrame}\n" +
                   $"  Avg Update: {AverageUpdateTimeMS:F2} ms\n" +
                   $"  Status: {(IsPaused ? "PAUSED" : "ACTIVE")}";
        }
    }
}