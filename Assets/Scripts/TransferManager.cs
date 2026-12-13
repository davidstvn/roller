using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UI;

public class TransferManager : MonoBehaviour
{
    [Header("Supabase Configuration")]
    [SerializeField] private string projectId = "jchkpnhzomuzxnqyuckw";
    [SerializeField] private string anonKey = "sb_publishable_dOPgOI6HWAvSy8N5Ppyrvg_LuVgBwsd";
    [SerializeField] private string bucketName = "roller_data_test";
    [SerializeField] private string folderPrefix = "";

    [SerializeField] private SessionManager sessionManager;
    //private bool _uploadedForCurrentSession = false;
    private string _downloadedForSessionId = null;
    public static event Action DownloadComplete;

    private void OnEnable()
    {
        if (sessionManager != null)
        {
            sessionManager.ActiveSessionIdChanged += HandleActiveSessionIdChanged;
            sessionManager.SessionChanged += HandleSessionChanged;
            HandleActiveSessionIdChanged(sessionManager.ActiveSessionId);

            sessionManager.SessionDeleted += HandleSessionDeleted;
        }
    }

    private void OnDisable()
    {
        if (sessionManager != null)
        {
            sessionManager.ActiveSessionIdChanged -= HandleActiveSessionIdChanged;
            sessionManager.SessionChanged -= HandleSessionChanged;
            sessionManager.SessionDeleted -= HandleSessionDeleted;
        }
    }

    private void HandleSessionDeleted()
    {
        Debug.Log("Deleting content for the deleted session.");
        DeleteContent();
    }

    private void HandleSessionChanged()
    {
        TryDownloadContent();
    }

    private void HandleActiveSessionIdChanged(string sessionId)
    {
        folderPrefix = string.IsNullOrWhiteSpace(sessionId) ? "" : $"{sessionId.Trim('/')}/";

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            _downloadedForSessionId = null;
            return;
        }

        TryUploadContent();
    }

    [Header("Campaign Assets")]
    [SerializeField] private string campaignAssetsFolderName = "campaignAssets";

    [Header("Background Target (Assign One)")]
    [SerializeField] private SpriteRenderer backgroundSpriteRenderer;

    // Helper classes for parsing Supabase JSON response
    [Serializable]
    private class SupabaseFileList
    {
        public SupabaseFileObject[] items;
    }

    [Serializable]
    private class SupabaseFileObject
    {
        public string name;
        public string id;
    }

    private void Update()
    {
        if (Keyboard.current.uKey.wasPressedThisFrame)
        {
            TryUploadContent();
        }
        else if (Keyboard.current.dKey.wasPressedThisFrame)
        {
            DownloadContent();
        }
        else if (Keyboard.current.xKey.wasPressedThisFrame)
        {
            DeleteContent();
        }
    }

    private void TryDownloadContent()
    {
        if (sessionManager == null)
            return;

        string sessionId = sessionManager.ActiveSessionId;
        if (string.IsNullOrWhiteSpace(sessionId))
            return;

        if (!sessionManager.AreSessionAssetsReady)
            return;

        if (_downloadedForSessionId == sessionId)
            return;

        _downloadedForSessionId = sessionId;
        DownloadContent();
    }

    public void DownloadContent()
    {
        StartCoroutine(DownloadCampaignAssetsCoutine());
    }

    private IEnumerator DownloadCampaignAssetsCoutine()
    {
        if (!HasValidSessionPrefix())
        {
            yield break;
        }

        string baseUrl = $"https://{projectId}.supabase.co";
        string listUrl = $"{baseUrl}/storage/v1/object/list/{bucketName}";

        // Prepare local directory
        string saveDirectory = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        if (Directory.Exists(saveDirectory))
        {
            DirectoryInfo dirInfo = new DirectoryInfo(saveDirectory);

            foreach (FileInfo file in dirInfo.GetFiles())
            {
                file.Delete();
            }

            foreach (DirectoryInfo subDir in dirInfo.GetDirectories())
            {
                subDir.Delete(true);
            }
        }
        else
        {
            Directory.CreateDirectory(saveDirectory);
        }

        // 1. Request the list of files in the bucket
        string jsonPayload = $"{{\"prefix\":\"{folderPrefix}\",\"limit\":100,\"offset\":0}}";
        using (UnityWebRequest listRequest = new UnityWebRequest(listUrl, "POST"))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonPayload);
            listRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);
            listRequest.downloadHandler = new DownloadHandlerBuffer();
            listRequest.SetRequestHeader("Content-Type", "application/json");
            listRequest.SetRequestHeader("apikey", anonKey);
            listRequest.SetRequestHeader("Authorization", $"Bearer {anonKey}");

            yield return listRequest.SendWebRequest();

            if (listRequest.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Failed to list Supabase files: {listRequest.error} | {listRequest.downloadHandler.text}");
                yield break;
            }

            // Wrap JSON array in an object so Unity's JsonUtility can parse it
            string wrappedJson = "{\"items\":" + listRequest.downloadHandler.text + "}";
            SupabaseFileList fileList = JsonUtility.FromJson<SupabaseFileList>(wrappedJson);

            if (fileList == null || fileList.items == null || fileList.items.Length == 0)
            {
                Debug.LogWarning("No files found in the Supabase bucket.");
                yield break;
            }

            List<string> files = new List<string>();
            foreach (var file in fileList.items)
            {
                if (string.IsNullOrEmpty(file.name) || string.IsNullOrEmpty(file.id) || file.name.EndsWith("/"))
                    continue;

                files.Add(file.name);
            }

            if (files.Count == 0)
            {
                Debug.LogWarning("No files found in the bucket.");
                yield break;
            }

            // 2. Download all files
            for (int i = 0; i < files.Count; i++)
            {
                string fileName = files[i];
                string cleanPrefix = string.IsNullOrWhiteSpace(folderPrefix) ? "" : folderPrefix.Trim('/');
                string remotePath = string.IsNullOrEmpty(cleanPrefix) ? fileName : $"{cleanPrefix}/{fileName}";
                string escapedPath = EscapeStoragePath(remotePath);
                string downloadUrl = $"{baseUrl}/storage/v1/object/public/{bucketName}/{escapedPath}";
                string localFilePath = Path.Combine(saveDirectory, fileName);

                using (UnityWebRequest downloadRequest = UnityWebRequest.Get(downloadUrl))
                {
                    yield return downloadRequest.SendWebRequest();

                    if (downloadRequest.result == UnityWebRequest.Result.Success)
                    {
                        byte[] imageBytes = downloadRequest.downloadHandler.data;
                        File.WriteAllBytes(localFilePath, imageBytes);
                        Debug.Log($"Saved: {localFilePath}");
                    }
                    else
                    {
                        Debug.LogError($"Failed to download {fileName}: {downloadRequest.error} | {downloadRequest.downloadHandler.text}");
                    }
                }
            }
            DownloadComplete?.Invoke();
        }
    }

    public void TryUploadContent(bool overwriteExisting = true)
    {
        StartCoroutine(TryUploadHostAssetsCoroutine(overwriteExisting));
    }

    private IEnumerator TryUploadHostAssetsCoroutine(bool overwriteExisting)
    {
        var sessionId = sessionManager.ActiveSessionId;
        folderPrefix = string.IsNullOrWhiteSpace(sessionId) ? "" : $"{sessionId.Trim('/')}/";

        if (!HasValidSessionPrefix())
            yield break;

        if (!sessionManager.IsCurrentPlayerHost)
            yield break;

        if (sessionManager.AreSessionAssetsReady)
            yield break;

        string baseHostDirectory = Path.Combine(Application.persistentDataPath, GameSettings.HostAssetsFolderName);
        string localDirectoryPath = string.IsNullOrWhiteSpace(GameSettings.SelectedFolder)
            ? baseHostDirectory
            : Path.Combine(baseHostDirectory, GameSettings.SelectedFolder.Trim('/', '\\'));

        if (string.IsNullOrWhiteSpace(localDirectoryPath) || !Directory.Exists(localDirectoryPath))
        {
            Debug.LogError($"Local directory does not exist: {localDirectoryPath}");
            yield break;
        }

        string[] allFiles = Directory.GetFiles(localDirectoryPath);
        List<string> filePaths = new List<string>();

        foreach (string filePath in allFiles)
        {
            if (filePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase))
            {
                filePaths.Add(filePath);
            }
        }

        if (filePaths.Count == 0)
        {
            Debug.LogWarning($"No files found in: {localDirectoryPath}");
            yield break;
        }

        string baseUrl = $"https://{projectId}.supabase.co";
        string cleanPrefix = string.IsNullOrWhiteSpace(folderPrefix) ? "" : folderPrefix.Trim('/');
            
        int uploadedCount = 0;

        for (int i = 0; i < filePaths.Count; i++)
        {
            string localFilePath = filePaths[i];
            string fileName = Path.GetFileName(localFilePath);
            string remotePath = string.IsNullOrEmpty(cleanPrefix) ? fileName : $"{cleanPrefix}/{fileName}";
            string escapedPath = EscapeStoragePath(remotePath);
            string uploadUrl = $"{baseUrl}/storage/v1/object/{bucketName}/{escapedPath}";

            byte[] imageBytes = File.ReadAllBytes(localFilePath);


            using (UnityWebRequest uploadRequest = new UnityWebRequest(uploadUrl, UnityWebRequest.kHttpVerbPOST))
            {
                uploadRequest.uploadHandler = new UploadHandlerRaw(imageBytes);
                uploadRequest.downloadHandler = new DownloadHandlerBuffer();

                uploadRequest.SetRequestHeader("apikey", anonKey);
                uploadRequest.SetRequestHeader("Authorization", $"Bearer {anonKey}");
                uploadRequest.SetRequestHeader("Content-Type", GetMimeType(fileName));
                uploadRequest.SetRequestHeader("x-upsert", overwriteExisting ? "true" : "false");

                yield return uploadRequest.SendWebRequest();

                if (uploadRequest.result == UnityWebRequest.Result.Success)
                {
                    uploadedCount++;
                    Debug.Log($"Uploaded ({i + 1}/{filePaths.Count}): {remotePath}");
                }
                else
                {
                    Debug.LogError($"Failed to upload {fileName}: {uploadRequest.error} | {uploadRequest.downloadHandler.text}");
                }
            }

        }
            
        if (uploadedCount > 0)
        {
            _ = sessionManager.SetSessionAssetsReadyAsync(true);
        }
    }

    private static string GetMimeType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".wav" => "audio/wav",
            ".mp3" => "audio/mpeg",
            _ => "application/octet-stream",
        };
    }

    private static string EscapeStoragePath(string storagePath)
    {
        string[] segments = storagePath.Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = Uri.EscapeDataString(segments[i]);
        }
        return string.Join("/", segments);
    }

    public void DeleteContent()
    {
        StartCoroutine(DeleteContentCorutine());
    }

    private IEnumerator DeleteContentCorutine()
    {
        if (!HasValidSessionPrefix())
        {
            Debug.LogWarning("Skipping delete: folderPrefix is empty.");
            yield break;
        }

        string baseUrl = $"https://{projectId}.supabase.co";
        string listUrl = $"{baseUrl}/storage/v1/object/list/{bucketName}";
        string cleanPrefix = string.IsNullOrWhiteSpace(folderPrefix) ? "" : folderPrefix.Trim('/');

        // 1. List files under the target prefix in the bucket
        string listPayload = $"{{\"prefix\":\"{(string.IsNullOrEmpty(cleanPrefix) ? "" : cleanPrefix + "/")}\",\"limit\":100,\"offset\":0}}";
        List<string> pathsToDelete = new List<string>();

        using (UnityWebRequest listRequest = new UnityWebRequest(listUrl, UnityWebRequest.kHttpVerbPOST))
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(listPayload);
            listRequest.uploadHandler = new UploadHandlerRaw(bodyRaw);
            listRequest.downloadHandler = new DownloadHandlerBuffer();
            listRequest.SetRequestHeader("Content-Type", "application/json");
            listRequest.SetRequestHeader("apikey", anonKey);
            listRequest.SetRequestHeader("Authorization", $"Bearer {anonKey}");

            yield return listRequest.SendWebRequest();

            if (listRequest.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"Failed to list Supabase files for deletion: {listRequest.error} | {listRequest.downloadHandler.text}");
                yield break;
            }

            string wrappedJson = "{\"items\":" + listRequest.downloadHandler.text + "}";
            SupabaseFileList fileList = JsonUtility.FromJson<SupabaseFileList>(wrappedJson);

            if (fileList != null && fileList.items != null)
            {
                foreach (var item in fileList.items)
                {
                    // Supabase folder placeholders have id == null; skip them
                    if (string.IsNullOrEmpty(item.name) || string.IsNullOrEmpty(item.id))
                        continue;

                    string fullRemotePath = string.IsNullOrEmpty(cleanPrefix)
                        ? item.name
                        : $"{cleanPrefix}/{item.name}";
                    pathsToDelete.Add(fullRemotePath);
                }
            }
        }

        if (pathsToDelete.Count == 0)
        {
            Debug.Log($"No files found to delete in '{bucketName}' under prefix '{cleanPrefix}'.");
            yield break;
        }

        // 2. Delete the listed objects from Supabase Storage (local folders are never touched)
        string deleteUrl = $"{baseUrl}/storage/v1/object/{bucketName}";
        string deletePayload = BuildPrefixesJson(pathsToDelete);

        using (UnityWebRequest deleteRequest = new UnityWebRequest(deleteUrl, UnityWebRequest.kHttpVerbDELETE))
        {
            byte[] deleteBody = Encoding.UTF8.GetBytes(deletePayload);
            deleteRequest.uploadHandler = new UploadHandlerRaw(deleteBody);
            deleteRequest.downloadHandler = new DownloadHandlerBuffer();
            deleteRequest.SetRequestHeader("Content-Type", "application/json");
            deleteRequest.SetRequestHeader("apikey", anonKey);
            deleteRequest.SetRequestHeader("Authorization", $"Bearer {anonKey}");

            yield return deleteRequest.SendWebRequest();

            if (deleteRequest.result == UnityWebRequest.Result.Success)
            {
                _downloadedForSessionId = null;
                _ = sessionManager.SetSessionAssetsReadyAsync(false);
                Debug.Log($"Deleted {pathsToDelete.Count} file(s) from bucket '{bucketName}': {string.Join(", ", pathsToDelete)}");
            }
            else
            {
                Debug.LogError($"Failed to delete files from '{bucketName}': {deleteRequest.error} | {deleteRequest.downloadHandler.text}");
            }
        }
    }

    private static string BuildPrefixesJson(List<string> paths)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append("{\"prefixes\":[");
        for (int i = 0; i < paths.Count; i++)
        {
            if (i > 0) sb.Append(",");
            string escaped = paths[i].Replace("\\", "\\\\").Replace("\"", "\\\"");
            sb.Append($"\"{escaped}\"");
        }
        sb.Append("]}");
        return sb.ToString();
    }

    private bool HasValidSessionPrefix()
    {
        if (string.IsNullOrWhiteSpace(folderPrefix))
        {
            Debug.LogWarning("Cannot transfer content: no active session ID is set.");
            return false;
        }

        return true;
    }
}