using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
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

    [Header("Audio Playback")]
    [SerializeField] private AudioSource soundAudioSource;

    private AudioClip _currentAudioClip;
    private DropdownField _soundDropdownField;
    private Button _playSoundButton;

    private readonly NetworkVariable<FixedString128Bytes> _currentSoundFile = new(
        default,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    // Server network timestamp when playback began (-1 means no sound played yet, <= -2 means stopped)
    private readonly NetworkVariable<double> _soundStartServerTime = new(
        -1.0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    [Header("Sound Effect Playback")]
    [SerializeField] private AudioSource soundEffectAudioSource;

    private AudioClip _currentSoundEffectClip;
    private DropdownField _soundEffectDropdownField;
    private Button _playSoundEffectButton;
    private Coroutine _soundEffectLoadCoroutine;

    private readonly NetworkVariable<FixedString128Bytes> _currentSoundEffectFile = new(
        default,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    // Server network timestamp when sound effect playback began (-1 means none played yet, <= -2 means stopped)
    private readonly NetworkVariable<double> _soundEffectStartServerTime = new(
        -1.0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        _currentBackgroundImage.OnValueChanged += OnCurrentBackgroundImageChanged;
        TransferManager.DownloadComplete += OnDownloadComplete;

        InitializeHostBackgroundControls();

        if (!string.IsNullOrEmpty(_currentBackgroundImage.Value.ToString()))
        {
            LoadAndSetLocalBackground(_currentBackgroundImage.Value.ToString());
        }

        if (soundAudioSource == null)
        {
            soundAudioSource = GetComponent<AudioSource>();
        }

        if (soundEffectAudioSource == null)
        {
            AudioSource[] sources = GetComponents<AudioSource>();
            if (sources.Length > 1)
            {
                soundEffectAudioSource = sources[1];
            }
        }

        _currentSoundFile.OnValueChanged += OnCurrentSoundFileChanged;
        _soundStartServerTime.OnValueChanged += OnSoundStartServerTimeChanged;

        InitializeHostSoundControls();

        string initialSound = _currentSoundFile.Value.ToString();
        if (!string.IsNullOrEmpty(initialSound) && _soundStartServerTime.Value >= 0.0)
        {
            StartCoroutine(LoadAudioClipRoutine(
                initialSound,
                playImmediately: false,
                startServerTime: _soundStartServerTime.Value
            ));
        }

        _currentSoundEffectFile.OnValueChanged += OnCurrentSoundEffectFileChanged;
        _soundEffectStartServerTime.OnValueChanged += OnSoundEffectStartServerTimeChanged;

        InitializeHostSoundEffectControls();

        string initialSoundEffect = _currentSoundEffectFile.Value.ToString();
        if (!string.IsNullOrEmpty(initialSoundEffect) && _soundEffectStartServerTime.Value >= 0.0)
        {
            RestartSoundEffectLoadRoutine(
                initialSoundEffect,
                playImmediately: false,
                startServerTime: _soundEffectStartServerTime.Value
            );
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

        _currentSoundFile.OnValueChanged -= OnCurrentSoundFileChanged;
        _soundStartServerTime.OnValueChanged -= OnSoundStartServerTimeChanged;

        if (_playSoundButton != null)
        {
            _playSoundButton.clicked -= OnPlaySoundButtonClicked;
        }

        _currentSoundEffectFile.OnValueChanged -= OnCurrentSoundEffectFileChanged;
        _soundEffectStartServerTime.OnValueChanged -= OnSoundEffectStartServerTimeChanged;

        if (_playSoundEffectButton != null)
        {
            _playSoundEffectButton.clicked -= OnPlaySoundEffectButtonClicked;
        }

        base.OnNetworkDespawn();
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

        if (IsHost)
        {
            PopulateSoundDropdown();
        }

        string initialSound = _currentSoundFile.Value.ToString();
        if (!string.IsNullOrEmpty(initialSound) && _soundStartServerTime.Value >= 0.0)
        {
            StartCoroutine(LoadAudioClipRoutine(
                initialSound,
                playImmediately: false,
                startServerTime: _soundStartServerTime.Value
            ));
        }

        if (IsHost)
        {
            PopulateSoundEffectDropdown();
        }

        string initialSoundEffect = _currentSoundEffectFile.Value.ToString();
        if (!string.IsNullOrEmpty(initialSoundEffect) && _soundEffectStartServerTime.Value >= 0.0)
        {
            RestartSoundEffectLoadRoutine(
                initialSoundEffect,
                playImmediately: false,
                startServerTime: _soundEffectStartServerTime.Value
            );
        }
    }

    private List<string> GetAvailableSoundFiles()
    {
        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        if (!Directory.Exists(folderPath))
        {
            return new List<string>();
        }

        return Directory.GetFiles(folderPath)
            .Where(path =>
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                return ext == ".mp3" || ext == ".wav";
            })
            .Select(Path.GetFileName)
            .Where(name => !string.IsNullOrEmpty(name))
            .OrderBy(name => name)
            .ToList();
    }

    private void InitializeHostSoundControls()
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
        _soundDropdownField = root.Q<DropdownField>("SoundDropdownField");
        _playSoundButton = root.Q<Button>("PlaySoundButton");

        DisplayStyle hostVisibility = IsHost ? DisplayStyle.Flex : DisplayStyle.None;

        if (_soundDropdownField != null)
        {
            _soundDropdownField.style.display = hostVisibility;
        }

        if (_playSoundButton != null)
        {
            _playSoundButton.style.display = hostVisibility;
            _playSoundButton.clicked -= OnPlaySoundButtonClicked;
            if (IsHost)
            {
                _playSoundButton.clicked += OnPlaySoundButtonClicked;
            }
        }
    }

    private void PopulateSoundDropdown()
    {
        if (_soundDropdownField == null)
        {
            InitializeHostSoundControls();
        }

        if (_soundDropdownField == null)
        {
            return;
        }

        List<string> soundFiles = GetAvailableSoundFiles();
        _soundDropdownField.choices = soundFiles;
        _soundDropdownField.value = soundFiles.Count > 0 ? soundFiles[0] : string.Empty;
    }

    private void OnPlaySoundButtonClicked()
    {
        if (soundAudioSource != null && soundAudioSource.isPlaying)
        {
            StopSoundForEveryone();
            return;
        }

        if (_soundDropdownField == null || string.IsNullOrEmpty(_soundDropdownField.value))
        {
            Debug.LogWarning("[CampaignBackgroundManager] No sound file selected in dropdown.");
            return;
        }

        PlaySoundForEveryone(_soundDropdownField.value);
    }

    public void StopSoundForEveryone()
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkObject is not spawned yet.");
            return;
        }

        if (!IsHost)
        {
            Debug.LogWarning("[CampaignBackgroundManager] Only the Host can stop synced campaign sounds.");
            return;
        }

        _soundStartServerTime.Value = -2.0;
    }

    public void PlaySoundForEveryone(string fileName)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkObject is not spawned yet.");
            return;
        }

        if (!IsHost)
        {
            Debug.LogWarning("[CampaignBackgroundManager] Only the Host can play synced campaign sounds.");
            return;
        }

        if (NetworkManager.Singleton == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkManager.Singleton is null.");
            return;
        }

        _currentSoundFile.Value = new FixedString128Bytes(fileName ?? string.Empty);
        _soundStartServerTime.Value = NetworkManager.Singleton.ServerTime.Time;
    }

    private void OnCurrentSoundFileChanged(FixedString128Bytes previousValue, FixedString128Bytes newValue)
    {
        // Playback is triggered when _soundStartServerTime updates so late joiners and re-plays behave consistently
    }

    private void OnSoundStartServerTimeChanged(double previousValue, double newValue)
    {
        if (newValue <= -2.0)
        {
            if (soundAudioSource != null)
            {
                soundAudioSource.Stop();
            }
            return;
        }

        if (newValue < 0.0)
        {
            return;
        }

        string fileName = _currentSoundFile.Value.ToString();
        if (!string.IsNullOrEmpty(fileName))
        {
            StartCoroutine(LoadAudioClipRoutine(
                fileName,
                playImmediately: true,
                startServerTime: null
            ));
        }
    }

    private IEnumerator LoadAudioClipRoutine(string fileName, bool playImmediately, double? startServerTime)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            yield break;
        }

        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        string fullPath = Path.Combine(folderPath, fileName);

        if (!File.Exists(fullPath))
        {
            Debug.LogError($"[CampaignBackgroundManager] Sound file not found: {fullPath}");
            yield break;
        }

        AudioType audioType = Path.GetExtension(fileName).ToLowerInvariant() == ".mp3"
            ? AudioType.MPEG
            : AudioType.WAV;

        string uri = new System.Uri(fullPath).AbsoluteUri;
        using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[CampaignBackgroundManager] Failed to load audio '{fileName}': {request.error}");
            yield break;
        }

        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
        if (clip == null)
        {
            Debug.LogError($"[CampaignBackgroundManager] Decoded AudioClip is null for '{fileName}'.");
            yield break;
        }

        if (soundAudioSource == null)
        {
            soundAudioSource = GetComponent<AudioSource>();
        }

        if (soundAudioSource == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] No AudioSource assigned or found on GameObject.");
            yield break;
        }

        if (_currentAudioClip != null && _currentAudioClip != clip)
        {
            Destroy(_currentAudioClip);
        }

        _currentAudioClip = clip;
        soundAudioSource.clip = _currentAudioClip;

        if (startServerTime.HasValue)
        {
            if (startServerTime.Value >= 0.0 && NetworkManager.Singleton != null)
            {
                double elapsed = NetworkManager.Singleton.ServerTime.Time - startServerTime.Value;
                bool isLooping = soundAudioSource.loop;

                if (elapsed >= 0.0 && (isLooping || elapsed < clip.length))
                {
                    float seekTime = isLooping && clip.length > 0f
                        ? (float)(elapsed % clip.length)
                        : Mathf.Clamp((float)elapsed, 0f, Mathf.Max(0f, clip.length - 0.01f));

                    soundAudioSource.time = seekTime;
                    soundAudioSource.Play();
                }
            }
        }
        else if (playImmediately)
        {
            soundAudioSource.time = 0f;
            soundAudioSource.Play();
        }
    }

    private void InitializeHostSoundEffectControls()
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
        _soundEffectDropdownField = root.Q<DropdownField>("SoundEffectDropdownField");
        _playSoundEffectButton = root.Q<Button>("PlaySoundEffectButton");

        DisplayStyle hostVisibility = IsHost ? DisplayStyle.Flex : DisplayStyle.None;

        if (_soundEffectDropdownField != null)
        {
            _soundEffectDropdownField.style.display = hostVisibility;
        }

        if (_playSoundEffectButton != null)
        {
            _playSoundEffectButton.style.display = hostVisibility;
            _playSoundEffectButton.clicked -= OnPlaySoundEffectButtonClicked;
            if (IsHost)
            {
                _playSoundEffectButton.clicked += OnPlaySoundEffectButtonClicked;
            }
        }
    }

    private void PopulateSoundEffectDropdown()
    {
        if (_soundEffectDropdownField == null)
        {
            InitializeHostSoundEffectControls();
        }

        if (_soundEffectDropdownField == null)
        {
            return;
        }

        List<string> soundFiles = GetAvailableSoundFiles();
        _soundEffectDropdownField.choices = soundFiles;
        _soundEffectDropdownField.value = soundFiles.Count > 0 ? soundFiles[0] : string.Empty;
    }

    private void OnPlaySoundEffectButtonClicked()
    {
        if (soundEffectAudioSource != null && soundEffectAudioSource.isPlaying)
        {
            StopSoundEffectForEveryone();
            return;
        }

        if (_soundEffectDropdownField == null || string.IsNullOrEmpty(_soundEffectDropdownField.value))
        {
            Debug.LogWarning("[CampaignBackgroundManager] No sound effect file selected in dropdown.");
            return;
        }

        PlaySoundEffectForEveryone(_soundEffectDropdownField.value);
    }

    public void StopSoundEffectForEveryone()
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkObject is not spawned yet.");
            return;
        }

        if (!IsHost)
        {
            Debug.LogWarning("[CampaignBackgroundManager] Only the Host can stop synced campaign sound effects.");
            return;
        }

        _soundEffectStartServerTime.Value = -2.0;
    }

    public void PlaySoundEffectForEveryone(string fileName)
    {
        if (!IsSpawned)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkObject is not spawned yet.");
            return;
        }

        if (!IsHost)
        {
            Debug.LogWarning("[CampaignBackgroundManager] Only the Host can play synced campaign sound effects.");
            return;
        }

        if (NetworkManager.Singleton == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] NetworkManager.Singleton is null.");
            return;
        }

        _currentSoundEffectFile.Value = new FixedString128Bytes(fileName ?? string.Empty);
        _soundEffectStartServerTime.Value = NetworkManager.Singleton.ServerTime.Time;
    }

    private void OnCurrentSoundEffectFileChanged(FixedString128Bytes previousValue, FixedString128Bytes newValue)
    {
        // Playback is triggered when _soundEffectStartServerTime updates so late joiners and re-plays behave consistently
    }

    private void OnSoundEffectStartServerTimeChanged(double previousValue, double newValue)
    {
        if (newValue <= -2.0)
        {
            if (_soundEffectLoadCoroutine != null)
            {
                StopCoroutine(_soundEffectLoadCoroutine);
                _soundEffectLoadCoroutine = null;
            }

            if (soundEffectAudioSource != null)
            {
                soundEffectAudioSource.Stop();
            }
            return;
        }

        if (newValue < 0.0)
        {
            return;
        }

        string fileName = _currentSoundEffectFile.Value.ToString();
        if (!string.IsNullOrEmpty(fileName))
        {
            RestartSoundEffectLoadRoutine(
                fileName,
                playImmediately: true,
                startServerTime: null
            );
        }
    }

    private void RestartSoundEffectLoadRoutine(string fileName, bool playImmediately, double? startServerTime)
    {
        if (_soundEffectLoadCoroutine != null)
        {
            StopCoroutine(_soundEffectLoadCoroutine);
            _soundEffectLoadCoroutine = null;
        }

        _soundEffectLoadCoroutine = StartCoroutine(LoadSoundEffectClipRoutine(
            fileName,
            playImmediately,
            startServerTime
        ));
    }

    private IEnumerator LoadSoundEffectClipRoutine(string fileName, bool playImmediately, double? startServerTime)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            yield break;
        }

        string folderPath = Path.Combine(Application.persistentDataPath, campaignAssetsFolderName);
        string fullPath = Path.Combine(folderPath, fileName);

        if (!File.Exists(fullPath))
        {
            Debug.LogError($"[CampaignBackgroundManager] Sound effect file not found: {fullPath}");
            yield break;
        }

        AudioType audioType = Path.GetExtension(fileName).ToLowerInvariant() == ".mp3"
            ? AudioType.MPEG
            : AudioType.WAV;

        string uri = new System.Uri(fullPath).AbsoluteUri;
        using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, audioType);
        yield return request.SendWebRequest();

        if (request.result != UnityWebRequest.Result.Success)
        {
            Debug.LogError($"[CampaignBackgroundManager] Failed to load sound effect '{fileName}': {request.error}");
            yield break;
        }

        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
        if (clip == null)
        {
            Debug.LogError($"[CampaignBackgroundManager] Decoded sound effect AudioClip is null for '{fileName}'.");
            yield break;
        }

        if (soundEffectAudioSource == null)
        {
            AudioSource[] sources = GetComponents<AudioSource>();
            if (sources.Length > 1)
            {
                soundEffectAudioSource = sources[1];
            }
        }

        if (soundEffectAudioSource == null)
        {
            Debug.LogWarning("[CampaignBackgroundManager] No Sound Effect AudioSource assigned or second AudioSource found on GameObject.");
            yield break;
        }

        if (_currentSoundEffectClip != null && _currentSoundEffectClip != clip)
        {
            Destroy(_currentSoundEffectClip);
        }

        _currentSoundEffectClip = clip;
        soundEffectAudioSource.clip = _currentSoundEffectClip;

        if (startServerTime.HasValue)
        {
            if (startServerTime.Value >= 0.0 && NetworkManager.Singleton != null)
            {
                double elapsed = NetworkManager.Singleton.ServerTime.Time - startServerTime.Value;
                bool isLooping = soundEffectAudioSource.loop;

                if (elapsed >= 0.0 && (isLooping || elapsed < clip.length))
                {
                    float seekTime = isLooping && clip.length > 0f
                        ? (float)(elapsed % clip.length)
                        : Mathf.Clamp((float)elapsed, 0f, Mathf.Max(0f, clip.length - 0.01f));

                    soundEffectAudioSource.time = seekTime;
                    soundEffectAudioSource.Play();
                }
            }
        }
        else if (playImmediately)
        {
            soundEffectAudioSource.time = 0f;
            soundEffectAudioSource.Play();
        }

        _soundEffectLoadCoroutine = null;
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

        if (_currentAudioClip != null)
        {
            Destroy(_currentAudioClip);
        }

        if (_currentSoundEffectClip != null)
        {
            Destroy(_currentSoundEffectClip);
        }
    }
}