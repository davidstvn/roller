using System.IO;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class CampaignBackgroundManager : NetworkBehaviour
{
    [Header("UI Toolkit Reference")]
    [SerializeField] private UIDocument uiDocument;
    [SerializeField] private VisualTreeAsset backgroundSourceAsset;

    // Optional: Name of a specific VisualElement inside your UXML.
    // Leave empty to apply to the rootVisualElement.
    [SerializeField] private string targetElementName = "GameUIContainer";

    [Header("Sprite Reference (Temporary Testing Target)")]
    [SerializeField] private SpriteRenderer backgroundSpriteRenderer;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private float pixelsPerUnit = 100f;

    [Header("Downloaded Assets Folder")]
    [SerializeField] private string campaignAssetsFolderName = "campaignAssets";

    private Texture2D _currentBackgroundTexture;
    private Sprite _currentBackgroundSprite;

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
        {
            Debug.Log($"[CampaignBackgroundManager] B pressed. IsSpawned={IsSpawned}, IsHost={IsHost}");
            ApplyBackground("First image.png");
        }
    }

    /// <summary>
    /// Call this method from the Host/Server to change the background for everyone.
    /// Example: ApplyBackground("First image.png");
    /// </summary>
    public void ApplyBackground(string fileName)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkObject is not spawned yet.");
            return;
        }

        if (!IsHost)
        {
            Debug.LogWarning("[CampaignBackgroundManager] Only the Host can change the campaign background.");
            return;
        }

        SetBackgroundClientRpc(fileName);
    }

    // In Netcode for GameObjects 1.8+, you can also use [Rpc(SendTo.Everyone)]
    [ClientRpc]
    private void SetBackgroundClientRpc(string fileName)
    {
        LoadAndSetLocalBackground(fileName);
    }

    private void LoadAndSetLocalBackground(string fileName)
    {
        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        string fullPath = Path.Combine(folderPath, fileName);
        Debug.Log($"[CampaignBackgroundManager] Checking path: {fullPath}");

        if (!File.Exists(fullPath))
        {
            Debug.LogError($"[CampaignBackgroundManager] File not found: {fullPath}");
            return;
        }

        byte[] fileData = File.ReadAllBytes(fullPath);

        if (_currentBackgroundSprite != null)
        {
            Destroy(_currentBackgroundSprite);
            _currentBackgroundSprite = null;
        }

        if (_currentBackgroundTexture != null)
        {
            Destroy(_currentBackgroundTexture);
            _currentBackgroundTexture = null;
        }

        _currentBackgroundTexture = new Texture2D(2, 2);
        if (!_currentBackgroundTexture.LoadImage(fileData))
        {
            Debug.LogError("[CampaignBackgroundManager] LoadImage failed to decode image bytes.");
            return;
        }

        ApplyToUIToolkit(fileName, _currentBackgroundTexture);
        ApplyToSpriteRenderer(fileName, _currentBackgroundTexture);
    }

    private void ApplyToUIToolkit(string fileName, Texture2D texture)
    {
        if (uiDocument == null)
        {
            uiDocument = FindFirstObjectByType<UIDocument>();
        }

        if (uiDocument == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] No UIDocument assigned or found in scene.");
            return;
        }

        if (backgroundSourceAsset != null && uiDocument.visualTreeAsset != backgroundSourceAsset)
        {
            uiDocument.visualTreeAsset = backgroundSourceAsset;
        }

        VisualElement root = uiDocument.rootVisualElement;
        if (root == null)
        {
            Debug.LogError($"[CampaignBackgroundManager] rootVisualElement is null on '{uiDocument.gameObject.name}'. Check that PanelSettings is assigned.");
            return;
        }

        VisualElement targetElement = string.IsNullOrEmpty(targetElementName)
            ? root
            : root.Q<VisualElement>(targetElementName);

        if (targetElement == null)
        {
            Debug.LogError($"[CampaignBackgroundManager] VisualElement '{targetElementName}' not found inside '{uiDocument.gameObject.name}'.");
            return;
        }

        targetElement.style.backgroundImage = new StyleBackground(texture);
        targetElement.style.backgroundPositionX = new StyleBackgroundPosition(new BackgroundPosition(BackgroundPositionKeyword.Center));
        targetElement.style.backgroundPositionY = new StyleBackgroundPosition(new BackgroundPosition(BackgroundPositionKeyword.Center));
        targetElement.style.backgroundRepeat = new StyleBackgroundRepeat(new BackgroundRepeat(Repeat.NoRepeat, Repeat.NoRepeat));
        targetElement.style.backgroundSize = new StyleBackgroundSize(new BackgroundSize(BackgroundSizeType.Cover));

        Debug.Log($"[CampaignBackgroundManager] Applied '{fileName}' to UI Toolkit element '{(string.IsNullOrEmpty(targetElementName) ? "rootVisualElement" : targetElement.name)}' on '{uiDocument.gameObject.name}'.");
    }

    private void ApplyToSpriteRenderer(string fileName, Texture2D texture)
    {
        if (backgroundSpriteRenderer == null)
            return;

        Camera cam = targetCamera != null ? targetCamera : Camera.main;
        if (cam == null)
        {
            Debug.LogError("[CampaignBackgroundManager] No targetCamera or Camera.main found.");
            return;
        }

        float ppu = Mathf.Max(1f, pixelsPerUnit);
        Rect rect = new Rect(0f, 0f, texture.width, texture.height);
        Vector2 pivot = new Vector2(0.5f, 0.5f);

        _currentBackgroundSprite = Sprite.Create(texture, rect, pivot, ppu);
        backgroundSpriteRenderer.sprite = _currentBackgroundSprite;

        FitSpriteToCameraCover(backgroundSpriteRenderer, cam);

        Debug.Log($"[CampaignBackgroundManager] Applied '{fileName}' (cover-fit) to '{backgroundSpriteRenderer.name}'.");
    }

    private void FitSpriteToCameraCover(SpriteRenderer sr, Camera cam)
    {
        if (sr == null || sr.sprite == null || cam == null)
            return;

        sr.transform.localScale = Vector3.one;

        Vector2 spriteSize = sr.sprite.bounds.size;
        if (spriteSize.x <= 0f || spriteSize.y <= 0f)
            return;

        if (!cam.orthographic)
        {
            Debug.LogWarning("[CampaignBackgroundManager] FitSpriteToCameraCover expects an orthographic 2D camera.");
            return;
        }

        float worldHeight = cam.orthographicSize * 2f;
        float worldWidth = worldHeight * cam.aspect;

        float scaleX = worldWidth / spriteSize.x;
        float scaleY = worldHeight / spriteSize.y;
        float coverScale = Mathf.Max(scaleX, scaleY);

        sr.transform.localScale = new Vector3(coverScale, coverScale, 1f);

        Vector3 camPos = cam.transform.position;
        float zOffset = Mathf.Max(1f, cam.nearClipPlane + 0.5f);
        sr.transform.position = new Vector3(camPos.x, camPos.y, camPos.z + zOffset);
    }

    public override void OnDestroy()
    {
        base.OnDestroy();

        if (_currentBackgroundSprite != null)
        {
            Destroy(_currentBackgroundSprite);
        }

        if (_currentBackgroundTexture != null)
        {
            Destroy(_currentBackgroundTexture);
        }
    }
}