using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class GameUIEvents : NetworkBehaviour
{
    [Header("UI Toolkit Reference")]
    [SerializeField] private UIDocument uiDocument;
    [SerializeField] private VisualTreeAsset backgroundSourceAsset;
    [SerializeField] private string targetElementName = "GameUIContainer";

    [Header("Downloaded Assets Folder")]
    [SerializeField] private string campaignAssetsFolderName = "campaignAssets";

    private Texture2D _currentBackgroundTexture;
    private Sprite _currentBackgroundSprite;
    private DropdownField _backgroundDropdownField;
    private Button _applyBackgroundButton;

    private readonly NetworkVariable<FixedString128Bytes> _currentBackgroundImage = new(
        default,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    //private void Update()
    //{
    //    if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
    //    {
    //        Debug.Log($"[CampaignBackgroundManager] B pressed. IsSpawned={IsSpawned}, IsHost={IsHost}");
    //        SetCurrentBackgroundImageNetworkVariable("First image.png");
    //    }
    //}

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        _currentBackgroundImage.OnValueChanged += OnCurrentBackgroundImageChanged;
        TransferManager.DownloadComplete += OnDownloadComplete; // Changed from OnCurrentBackgroundImageChanged

        InitializeHostBackgroundControls();

        if (!string.IsNullOrEmpty(_currentBackgroundImage.Value.ToString()))
        {
            LoadAndSetLocalBackground(_currentBackgroundImage.Value.ToString());
        }
    }

    public override void OnNetworkDespawn()
    {
        _currentBackgroundImage.OnValueChanged -= OnCurrentBackgroundImageChanged;
        TransferManager.DownloadComplete -= OnDownloadComplete;

        if (_applyBackgroundButton != null)
        {
            _applyBackgroundButton.clicked -= OnApplyBackgroundButtonClicked;
        }

        base.OnDestroy(); // Keep your existing OnNetworkDespawn logic
    }

    private void OnCurrentBackgroundImageChanged(FixedString128Bytes previousValue, FixedString128Bytes newValue)
    {
        string fileName = newValue.ToString();
        if (!string.IsNullOrEmpty(fileName))
        {
            LoadAndSetLocalBackground(fileName);
        }
    }

    private void InitializeHostBackgroundControls()
    {
        if (uiDocument == null)
        {
            uiDocument = FindFirstObjectByType<UIDocument>();
        }

        if (uiDocument == null || uiDocument.rootVisualElement == null)
        {
            return;
        }

        VisualElement root = uiDocument.rootVisualElement;
        _backgroundDropdownField = root.Q<DropdownField>("BackgroundDropdownField");
        _applyBackgroundButton = root.Q<Button>("ApplyBackgroundButton");

        DisplayStyle hostVisibility = IsHost ? DisplayStyle.Flex : DisplayStyle.None;

        if (_backgroundDropdownField != null)
        {
            _backgroundDropdownField.style.display = hostVisibility;
        }

        if (_applyBackgroundButton != null)
        {
            _applyBackgroundButton.style.display = hostVisibility;
            _applyBackgroundButton.clicked -= OnApplyBackgroundButtonClicked;
            if (IsHost)
            {
                _applyBackgroundButton.clicked += OnApplyBackgroundButtonClicked;
            }
        }
    }

    private void OnDownloadComplete()
    {
        if (IsHost)
        {
            PopulateBackgroundDropdown();
        }

        string fileName = _currentBackgroundImage.Value.ToString();
        if (!string.IsNullOrEmpty(fileName))
        {
            LoadAndSetLocalBackground(fileName);
        }
    }

    private void PopulateBackgroundDropdown()
    {
        if (_backgroundDropdownField == null)
        {
            InitializeHostBackgroundControls();
        }

        if (_backgroundDropdownField == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] 'BackgroundDropdownField' not found.");
            return;
        }

        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        if (!Directory.Exists(folderPath))
        {
            _backgroundDropdownField.choices = new List<string>();
            _backgroundDropdownField.value = string.Empty;
            return;
        }

        List<string> fileNames = Directory.GetFiles(folderPath)
            .Where(path =>
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                return ext == ".jpg" || ext == ".jpeg" || ext == ".png";
            })
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .OrderBy(name => name)
            .ToList();

        _backgroundDropdownField.choices = fileNames;
        _backgroundDropdownField.value = fileNames.Count > 0 ? fileNames[0] : string.Empty;
    }

    private void OnApplyBackgroundButtonClicked()
    {
        if (_backgroundDropdownField == null || string.IsNullOrEmpty(_backgroundDropdownField.value))
        {
            Debug.LogWarning("[CampaignBackgroundManager] No background image selected in dropdown.");
            return;
        }

        SetCurrentBackgroundImageNetworkVariable(_backgroundDropdownField.value);
    }

    public void SetCurrentBackgroundImageNetworkVariable(string fileName)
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

        _currentBackgroundImage.Value = new FixedString128Bytes(fileName ?? string.Empty);
    }

    private void LoadAndSetLocalBackground(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            Debug.LogWarning("[CampaignBackgroundManager] Empty fileName passed to LoadAndSetLocalBackground.");
            return;
        }

        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        string fullPath = Path.Combine(folderPath, fileName);
        Debug.Log($"[CampaignBackgroundManager] Checking path: {fullPath}");

        if (!File.Exists(fullPath))
        {
            Debug.LogError($"[CampaignBackgroundManager] File not found: {fullPath}");
            return;
        }

        byte[] fileData = File.ReadAllBytes(fullPath);

        Texture2D newTexture = new Texture2D(2, 2);
        if (!newTexture.LoadImage(fileData))
        {
            Destroy(newTexture);
            Debug.LogError($"[CampaignBackgroundManager] LoadImage failed to decode image bytes for '{fileName}'.");
            return;
        }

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

        _currentBackgroundTexture = newTexture;

        ApplyToUIToolkit(fileName, _currentBackgroundTexture);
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
            InitializeHostBackgroundControls();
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

        if (uiDocument == null)
        {
            uiDocument = FindFirstObjectByType<UIDocument>();
        }

        if (uiDocument == null || uiDocument.rootVisualElement == null)
        {
            return;
        }
    }
}