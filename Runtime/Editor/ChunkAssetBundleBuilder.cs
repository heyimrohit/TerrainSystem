using UnityEngine;
using UnityEditor;
using System.IO;
using Aetheriaum.TerrainSystem.Core;
using Aetheriaum.TerrainSystem.Core.DataStructures;

public class ChunkAssetBundleBuilder : EditorWindow
{
    [MenuItem("Tools/Terrain/Build Chunk Bundles")]
    static void ShowWindow()
    {
        GetWindow<ChunkAssetBundleBuilder>("Chunk Bundle Builder");
    }

    private string sourceFolderPath = "Assets/TerrainChunks";
    private string outputPath = "Assets/StreamingAssets/Chunks";

    void OnGUI()
    {
        GUILayout.Label("Chunk AssetBundle Builder", EditorStyles.boldLabel);

        sourceFolderPath = EditorGUILayout.TextField("Source Folder:", sourceFolderPath);
        outputPath = EditorGUILayout.TextField("Output Path:", outputPath);

        if (GUILayout.Button("Build All Chunk Bundles"))
        {
            BuildAllChunkBundles();
        }

        if (GUILayout.Button("Build Single Chunk"))
        {
            BuildSingleChunk(0, 0, 0);
        }
    }

    void BuildAllChunkBundles()
    {
        // Ensure output directory exists
        if (!Directory.Exists(outputPath))
        {
            Directory.CreateDirectory(outputPath);
        }

        // Find all chunk folders in source directory
        string[] chunkFolders = Directory.GetDirectories(sourceFolderPath);

        foreach (string folder in chunkFolders)
        {
            string folderName = Path.GetFileName(folder);
            if (folderName.StartsWith("Chunk_"))
            {
                // Parse coordinates from folder name: Chunk_X_Y_Z
                string[] parts = folderName.Split('_');
                if (parts.Length == 4 &&
                    int.TryParse(parts[1], out int x) &&
                    int.TryParse(parts[2], out int y) &&
                    int.TryParse(parts[3], out int z))
                {
                    BuildChunkBundle(x, y, z, folder);
                }
            }
        }

        AssetDatabase.Refresh();
        Debug.Log($"Built all chunk bundles to: {outputPath}");
    }

    void BuildSingleChunk(int x, int y, int z)
    {
        string chunkFolder = Path.Combine(sourceFolderPath, $"Chunk_{x}_{y}_{z}");
        if (Directory.Exists(chunkFolder))
        {
            BuildChunkBundle(x, y, z, chunkFolder);
            AssetDatabase.Refresh();
        }
        else
        {
            Debug.LogError($"Chunk folder not found: {chunkFolder}");
        }
    }

    void BuildChunkBundle(int x, int y, int z, string chunkFolder)
    {
        var coord = new ChunkCoord(x, y, z);
        string bundleName = coord.GetBundleName();
        string bundlePath = Path.Combine(outputPath, bundleName);

        Debug.Log($"Building bundle: {bundleName}");

        // Create AssetBundle build
        AssetBundleBuild build = new AssetBundleBuild();
        build.assetBundleName = bundleName;

        // Find all assets in chunk folder
        build.assetNames = GetChunkAssets(chunkFolder);

        if (build.assetNames.Length == 0)
        {
            Debug.LogWarning($"No assets found for chunk {coord}");
            return;
        }

        // Build the bundle
        BuildPipeline.BuildAssetBundles(
            outputPath,
            new AssetBundleBuild[] { build },
            BuildAssetBundleOptions.None,
            BuildTarget.StandaloneWindows64
        );

        Debug.Log($"Built {bundleName} with {build.assetNames.Length} assets");
    }

    string[] GetChunkAssets(string chunkFolder)
    {
        // Convert to relative Unity path
        string relativePath = chunkFolder.Replace("\\", "/");
        if (relativePath.StartsWith(Application.dataPath))
        {
            relativePath = "Assets" + relativePath.Substring(Application.dataPath.Length);
        }

        // Find all assets recursively
        string[] guids = AssetDatabase.FindAssets("", new[] { relativePath });
        string[] assetPaths = new string[guids.Length];

        for (int i = 0; i < guids.Length; i++)
        {
            assetPaths[i] = AssetDatabase.GUIDToAssetPath(guids[i]);
        }

        return assetPaths;
    }
}