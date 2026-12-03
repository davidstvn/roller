using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public class TransferManager : MonoBehaviour
{
    [Header("Supabase Configuration")]
    [SerializeField] private string projectId = "jchkpnhzomuzxnqyuckw";
    [SerializeField] private string anonKey = "sb_publishable_dOPgOI6HWAvSy8N5Ppyrvg_LuVgBwsd";
    [SerializeField] private string bucketName = "roller_data_test";
    [SerializeField] private string folderPrefix = ""; // Leave empty for root of bucket, or e.g. "backgrounds/"

    [Header("Local Storage")]
    [SerializeField] private string localFolderName = "DownloadedBackgrounds";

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

    private void Start()
    {
        StartCoroutine(UploadThenDownloadRoutine());
    }

    private IEnumerator UploadThenDownloadRoutine()
    {
        string saveDirectory = Path.Combine(Application.persistentDataPath, localFolderName);
        if (!Directory.Exists(saveDirectory))
        {
            Directory.CreateDirectory(saveDirectory);
        }

        // 1. Upload local JPG files first and wait until complete
        yield return StartCoroutine(UploadJpgFolderRoutine(saveDirectory, overwriteExisting: true));

        // 2. Download bucket JPG files and set the background after upload finishes
        yield return StartCoroutine(DownloadAndSetBackgroundRoutine());
    }

    private IEnumerator DownloadAndSetBackgroundRoutine()
    {
        string baseUrl = $"https://{projectId}.supabase.co";
        string listUrl = $"{baseUrl}/storage/v1/object/list/{bucketName}";

        // Prepare local directory
        string saveDirectory = Path.Combine(Application.persistentDataPath, localFolderName);
        if (!Directory.Exists(saveDirectory))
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

            // Filter for .jpg / .jpeg files
            List<string> jpgFiles = new List<string>();
            foreach (var file in fileList.items)
            {
                if (!string.IsNullOrEmpty(file.name) &&
                   (file.name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    file.name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
                {
                    jpgFiles.Add(file.name);
                }
            }

            if (jpgFiles.Count == 0)
            {
                Debug.LogWarning("No JPG files found in the bucket.");
                yield break;
            }

            // 2. Download all JPG files
            for (int i = 0; i < jpgFiles.Count; i++)
            {
                string fileName = jpgFiles[i];
                string remotePath = string.IsNullOrEmpty(folderPrefix) ? fileName : $"{folderPrefix.TrimEnd('/')}/{fileName}";
                string downloadUrl = $"{baseUrl}/storage/v1/object/public/{bucketName}/{UnityWebRequest.EscapeURL(remotePath)}";
                string localFilePath = Path.Combine(saveDirectory, fileName);

                using (UnityWebRequest downloadRequest = UnityWebRequest.Get(downloadUrl))
                {
                    yield return downloadRequest.SendWebRequest();

                    if (downloadRequest.result == UnityWebRequest.Result.Success)
                    {
                        byte[] imageBytes = downloadRequest.downloadHandler.data;
                        File.WriteAllBytes(localFilePath, imageBytes);
                        Debug.Log($"Saved: {localFilePath}");

                        // 3. Set the first image as the background
                        if (i == 0)
                        {
                            ApplyBackground(imageBytes);
                        }
                    }
                    else
                    {
                        Debug.LogError($"Failed to download {fileName}: {downloadRequest.error}");
                    }
                }
            }
        }
    }

    private void ApplyBackground(byte[] imageBytes)
    {
        Texture2D texture = new Texture2D(2, 2);
        if (texture.LoadImage(imageBytes))
        {
            Sprite bgSprite = Sprite.Create(
                texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f // Pixels Per Unit
            );

            if (backgroundSpriteRenderer != null)
            {
                backgroundSpriteRenderer.sprite = bgSprite;
            }

            Debug.Log("First image applied as background.");
        }
        else
        {
            Debug.LogError("Failed to decode downloaded image bytes into Texture2D.");
        }
    }

    public void UploadJpgFolder(string localDirectoryPath, bool overwriteExisting = false)
    {
        StartCoroutine(UploadJpgFolderRoutine(localDirectoryPath, overwriteExisting));
    }

    private IEnumerator UploadJpgFolderRoutine(string localDirectoryPath, bool overwriteExisting)
    {
        if (string.IsNullOrWhiteSpace(localDirectoryPath) || !Directory.Exists(localDirectoryPath))
        {
            Debug.LogError($"Local directory does not exist: {localDirectoryPath}");
            yield break;
        }

        string[] allFiles = Directory.GetFiles(localDirectoryPath);
        List<string> jpgPaths = new List<string>();

        foreach (string filePath in allFiles)
        {
            if (filePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                filePath.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
            {
                jpgPaths.Add(filePath);
            }
        }

        if (jpgPaths.Count == 0)
        {
            Debug.LogWarning($"No JPG files found in: {localDirectoryPath}");
            yield break;
        }

        string baseUrl = $"https://{projectId}.supabase.co";
        string cleanPrefix = string.IsNullOrWhiteSpace(folderPrefix) ? "" : folderPrefix.Trim('/');

        for (int i = 0; i < jpgPaths.Count; i++)
        {
            string localFilePath = jpgPaths[i];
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
                uploadRequest.SetRequestHeader("Content-Type", "image/jpeg");
                uploadRequest.SetRequestHeader("x-upsert", overwriteExisting ? "true" : "false");

                yield return uploadRequest.SendWebRequest();

                if (uploadRequest.result == UnityWebRequest.Result.Success)
                {
                    Debug.Log($"Uploaded ({i + 1}/{jpgPaths.Count}): {remotePath}");
                }
                else
                {
                    Debug.LogError($"Failed to upload {fileName}: {uploadRequest.error} | {uploadRequest.downloadHandler.text}");
                }
            }
        }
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
}