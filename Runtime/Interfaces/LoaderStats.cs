namespace Aetheriaum.TerrainSystem.Interfaces
{
    /// <summary>
    /// Asset loader statistics
    /// </summary>
    [System.Serializable]
    public struct LoaderStats
    {
        public int TotalBundlesLoaded;
        public int CachedBundles;
        public int ActiveLoads;
        public float TotalLoadTimeSeconds;
        public float AverageLoadTimeMS;

        public override string ToString()
        {
            return $"Loader Stats:\n" +
                   $"  Total Loaded: {TotalBundlesLoaded}\n" +
                   $"  Cached: {CachedBundles}\n" +
                   $"  Active Loads: {ActiveLoads}\n" +
                   $"  Avg Time: {AverageLoadTimeMS:F2} ms";
        }
    }
}