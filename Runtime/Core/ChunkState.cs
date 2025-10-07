namespace Aetheriaum.TerrainSystem.Core
{
    /// <summary>
    /// Represents the current lifecycle state of a terrain chunk.
    /// State machine: Unloaded → Loading → Loaded → Ready → Unloading → Unloaded
    /// </summary>
    public enum ChunkState
    {
        /// <summary>
        /// Chunk data not loaded, no GameObject exists
        /// </summary>
        Unloaded = 0,

        /// <summary>
        /// AssetBundle loading in progress (async operation)
        /// </summary>
        Loading = 1,

        /// <summary>
        /// AssetBundle loaded, but objects not yet spawned
        /// </summary>
        Loaded = 2,

        /// <summary>
        /// All objects spawned, NavMesh linked, chunk fully active
        /// </summary>
        Ready = 3,

        /// <summary>
        /// Chunk being deactivated and cleaned up
        /// </summary>
        Unloading = 4,

        /// <summary>
        /// Error state - loading failed
        /// </summary>
        Error = 5
    }

    /// <summary>
    /// Helper methods for chunk state transitions and validation
    /// </summary>
    public static class ChunkStateExtensions
    {
        /// <summary>
        /// Check if state transition is valid
        /// </summary>
        public static bool CanTransitionTo(this ChunkState from, ChunkState to)
        {
            return (from, to) switch
            {
                // Valid forward transitions
                (ChunkState.Unloaded, ChunkState.Loading) => true,
                (ChunkState.Loading, ChunkState.Loaded) => true,
                (ChunkState.Loading, ChunkState.Error) => true,
                (ChunkState.Loaded, ChunkState.Ready) => true,
                (ChunkState.Ready, ChunkState.Unloading) => true,
                (ChunkState.Unloading, ChunkState.Unloaded) => true,

                // Error recovery
                (ChunkState.Error, ChunkState.Unloaded) => true,
                (ChunkState.Error, ChunkState.Loading) => true,

                // Emergency unload from any state
                (_, ChunkState.Unloading) => true,

                // Same state (no-op)
                var (a, b) when a == b => true,

                _ => false
            };
        }

        /// <summary>
        /// Check if chunk is in a usable state
        /// </summary>
        public static bool IsActive(this ChunkState state)
        {
            return state == ChunkState.Ready;
        }

        /// <summary>
        /// Check if chunk is transitioning
        /// </summary>
        public static bool IsTransitioning(this ChunkState state)
        {
            return state == ChunkState.Loading || state == ChunkState.Unloading;
        }

        /// <summary>
        /// Check if chunk has data loaded in memory
        /// </summary>
        public static bool HasDataLoaded(this ChunkState state)
        {
            return state == ChunkState.Loaded || state == ChunkState.Ready;
        }

        /// <summary>
        /// Get user-friendly state description
        /// </summary>
        public static string GetDescription(this ChunkState state)
        {
            return state switch
            {
                ChunkState.Unloaded => "Not loaded",
                ChunkState.Loading => "Loading assets...",
                ChunkState.Loaded => "Assets loaded, setting up...",
                ChunkState.Ready => "Active and ready",
                ChunkState.Unloading => "Cleaning up...",
                ChunkState.Error => "Load failed",
                _ => "Unknown"
            };
        }

        /// <summary>
        /// Check if state indicates an error condition
        /// </summary>
        public static bool IsError(this ChunkState state)
        {
            return state == ChunkState.Error;
        }

        /// <summary>
        /// Check if chunk can be unloaded from this state
        /// </summary>
        public static bool CanUnload(this ChunkState state)
        {
            return state != ChunkState.Unloaded && state != ChunkState.Unloading;
        }

        /// <summary>
        /// Check if chunk can accept new load request
        /// </summary>
        public static bool CanStartLoading(this ChunkState state)
        {
            return state == ChunkState.Unloaded || state == ChunkState.Error;
        }
    }
}