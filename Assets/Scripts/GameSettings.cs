using System;
using System.IO;
using UnityEngine;

public static class GameSettings
{
    private const string FileName = "GameSettings.json";

    public static string PlayerName = "Player";
    public static string SelectedFolder = "";
    public static int AllowedPlayers = 4;

    public static string HostAssetsFolderName = "hostAssets";

    private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    [Serializable]
    private struct SaveData
    {
        public string playerName;
        public string selectedFolder;
        public int allowedPlayers;
    }

    // Runs automatically before the first scene loads (and before Awake/Start)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void LoadOnStartup()
    {
        Load();
    }

    public static void Save()
    {
        try
        {
            SaveData data = new SaveData
            {
                playerName = PlayerName,
                selectedFolder = SelectedFolder,
                allowedPlayers = AllowedPlayers
            };

            // prettyPrint = true makes the JSON human-readable when inspected on disk
            string json = JsonUtility.ToJson(data, prettyPrint: true);
            File.WriteAllText(FilePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to save GameSettings to '{FilePath}': {ex.Message}");
        }
    }

    public static void Load()
    {
        if (!File.Exists(FilePath))
            return;

        try
        {
            string json = File.ReadAllText(FilePath);
            SaveData data = JsonUtility.FromJson<SaveData>(json);

            PlayerName = data.playerName;
            SelectedFolder = data.selectedFolder;
            AllowedPlayers = data.allowedPlayers;
        }
        catch (Exception ex)
        {
            Debug.LogError($"Failed to load GameSettings from '{FilePath}': {ex.Message}");
        }
    }
}