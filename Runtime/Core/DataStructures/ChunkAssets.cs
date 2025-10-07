using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Aetheriaum.TerrainSystem.Core.DataStructures
{
    /// <summary>
    /// All assets loaded from a chunk's AssetBundle
    /// </summary>
    [System.Serializable]
    public class ChunkAssets
    {
        // Terrain meshes (3 LOD levels)
        public Mesh[] TerrainMeshLODs; // [LOD0, LOD1, LOD2]
        public Mesh CollisionMesh;

        // Navigation
        public NavMeshData NavMeshData;

        // Object placement
        public PlacementData ObjectPlacement;

        // Water
        public Mesh WaterMesh;

        // UI
        public Texture2D MinimapTexture;

        // Audio
        public AudioZoneData[] AudioZones;

        // Climbing/interaction
        public ClimbableData SurfaceData;

        // Materials
        public Material[] Materials;

        public bool IsValid()
        {
            return TerrainMeshLODs != null &&
                   TerrainMeshLODs.Length >= 3 &&
                   CollisionMesh != null;
        }
    }

    /// <summary>
    /// Object placement data from JSON
    /// </summary>
    [System.Serializable]
    public class PlacementData
    {
        public ManualObject[] ManualObjects = Array.Empty<ManualObject>();
        public VegetationRule[] Vegetation = Array.Empty<VegetationRule>();
        public GrassPatch[] GrassPatches = Array.Empty<GrassPatch>();
        public CollectibleData[] Collectibles = Array.Empty<CollectibleData>();
    }

    /// <summary>
    /// Manually placed object (buildings, rocks, quest items)
    /// </summary>
    [System.Serializable]
    public class ManualObject
    {
        public string prefab;
        public Vector3 position;
        public Vector3 rotation; // Euler angles
        public Vector3 scale = Vector3.one;
        public InteractionType interactionType;
        public string persistentId; // For quest triggers, collectibles

        public Quaternion GetRotation()
        {
            return Quaternion.Euler(rotation);
        }
    }

    /// <summary>
    /// Vegetation scattering rules
    /// </summary>
    [System.Serializable]
    public class VegetationRule
    {
        public string type; // tree_oak, bush_01, etc.
        public string densityMap; // Texture name for density
        public int count;
        public float minSlope;
        public float maxSlope;
        public float minAltitude;
        public float maxAltitude;
        public float avoidDistance; // Don't spawn near manual objects
        public float minScale = 0.8f;
        public float maxScale = 1.2f;
    }

    /// <summary>
    /// Grass patch data
    /// </summary>
    [System.Serializable]
    public class GrassPatch
    {
        public string shader; // grass_wind, grass_static
        public string densityMap;
        public int count;
        public float grassHeight = 0.5f;
    }

    /// <summary>
    /// Collectible spawn data
    /// </summary>
    [System.Serializable]
    public class CollectibleData
    {
        public string id;
        public CollectibleType type;
        public Vector3 position;
        public int respawnHours;
    }

    /// <summary>
    /// Audio zone data
    /// </summary>
    [System.Serializable]
    public class AudioZoneData
    {
        public AudioZoneType type;
        public string clip; // Audio clip name
        public Vector3 position;
        public float radius;
        public float volume = 1f;
        public bool loop = true;
        public bool is3D = true;
    }

    /// <summary>
    /// Climbable surface data
    /// </summary>
    [System.Serializable]
    public class ClimbableData
    {
        public NoClimbZone[] NoClimbZones = Array.Empty<NoClimbZone>();
    }

    [System.Serializable]
    public class NoClimbZone
    {
        public Vector3 center;
        public float radius;
        public string reason; // glass_wall, ice, etc.
    }

    /// <summary>
    /// Surface type for physics/audio
    /// </summary>
    public enum SurfaceType
    {
        Normal = 0,
        Grass = 1,
        Stone = 2,
        Sand = 3,
        Wood = 4,
        Water = 5,
        Ice = 6,
        Metal = 7,
        Mud = 8
    }

    /// <summary>
    /// Interaction types for objects
    /// </summary>
    public enum InteractionType
    {
        None = 0,
        Climbable = 1,
        Destructible = 2,  // Barrels, ores
        Collectible = 3,   // Items, plants
        Interactable = 4,  // Chests, doors, NPCs
        QuestTrigger = 5   // Start/complete quests
    }

    /// <summary>
    /// Collectible types with respawn timers
    /// </summary>
    public enum CollectibleType
    {
        Ore_IronChunk,      // 48h respawn
        Ore_CrystalChunk,   // 72h respawn
        Plant_SweetFlower,  // 48h respawn
        Plant_Mushroom,     // 48h respawn
        Investigation,      // 12h respawn
        Oculus,            // Never respawn
        Chest_Common,      // Never respawn
        Chest_Exquisite,   // Never respawn
        Chest_Precious,    // Never respawn
        Chest_Luxurious    // Never respawn
    }

    /// <summary>
    /// Audio zone types
    /// </summary>
    public enum AudioZoneType
    {
        AmbientMusic,
        NatureSound,
        Sound3D,
        CombatZone
    }

    /// <summary>
    /// Ground detection info (from your existing system)
    /// </summary>
    [System.Serializable]
    public struct GroundInfo
    {
        public bool IsGrounded;
        public Vector3 GroundNormal;
        public float GroundDistance;
        public SurfaceType SurfaceType;
        public Collider GroundCollider;
        public float SlopeAngle;
    }
}