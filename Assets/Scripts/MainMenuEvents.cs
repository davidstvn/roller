using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class MainMenuEvents : MonoBehaviour
{
    private UIDocument _uiDocument;
    private Button _hostCampaignButton;
    private Button _joinCampaignButton;
    private Button _quitButton;
    private VisualElement _defaultContainer;
    private VisualElement _hostCampaignContainer;
    private DropdownField _selectedCampaignDropdownField;
    private DropdownField _allowedPlayersDropdownField;
    private Button _startCampaignButton;
    private ScrollView _playersScrollView;
    private Toggle _disableJoinToggle;
    private VisualElement _joinCampaignContainer;
    private ScrollView _campaignsScrollView;
    private Button _refreshButton;

    [SerializeField] private SessionManager sessionManager;
    private IReadOnlyList<ISessionInfo> _availableSessions;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();

        _defaultContainer = _uiDocument.rootVisualElement.Q<VisualElement>("DefaultContainer");

        _hostCampaignButton = _uiDocument.rootVisualElement.Q<Button>("HostCampaignButton");
        _joinCampaignButton = _uiDocument.rootVisualElement.Q<Button>("JoinCampaignButton");
        _quitButton = _uiDocument.rootVisualElement.Q<Button>("QuitButton");

        _hostCampaignButton.RegisterCallback<ClickEvent>(OnHostCampaignButtonClick);
        _joinCampaignButton.RegisterCallback<ClickEvent>(OnJoinCampaignButtonClick);
        _quitButton.RegisterCallback<ClickEvent>(OnQuitButtonClick);

        _hostCampaignContainer = _uiDocument.rootVisualElement.Q<VisualElement>("HostCampaignContainer");

        _selectedCampaignDropdownField = _uiDocument.rootVisualElement.Q<DropdownField>("SelectedCampaignDropdownField");
        InitializeCampaignDropdown();
        _selectedCampaignDropdownField?.RegisterValueChangedCallback(OnSelectedCampaignChanged);

        _allowedPlayersDropdownField = _uiDocument.rootVisualElement.Q<DropdownField>("AllowedPlayersDropdownField");
        InitializeAllowedPlayersDropdown();
        _allowedPlayersDropdownField?.RegisterValueChangedCallback(OnAllowedPlayersChanged);

        _startCampaignButton = _uiDocument.rootVisualElement.Q<Button>("StartCampaignButton");
        _startCampaignButton.RegisterCallback<ClickEvent>(OnStartCampaignButtonClick);
        UpdateStartCampaignButtonState();

        _playersScrollView = _uiDocument.rootVisualElement.Q<ScrollView>("PlayersScrollView");
        if (sessionManager != null)
        {
            sessionManager.SessionChanged += RefreshPlayersScrollView;
            sessionManager.SessionChanged += UpdateStartCampaignButtonState;
            sessionManager.ActiveSessionIdChanged += OnActiveSessionIdChanged;
        }

        _disableJoinToggle = _uiDocument.rootVisualElement.Q<Toggle>("DisableJoinToggle");
        _disableJoinToggle?.RegisterValueChangedCallback(OnDisableJoinChanged);

        _joinCampaignContainer = _uiDocument.rootVisualElement.Q<VisualElement>("JoinCampaignContainer");

        _campaignsScrollView = _uiDocument.rootVisualElement.Q<ScrollView>("CampaignsScrollView");
        _refreshButton = _uiDocument.rootVisualElement.Q<Button>("RefreshButton");

        if (_refreshButton != null)
        {
            _refreshButton.clicked += OnRefreshCampaignsClicked;
        }

        if (sessionManager != null)
        {
            sessionManager.SessionChanged += RefreshCampaignsScrollView;
        }

        RefreshCampaignsScrollView();

        DisplayOnly(_defaultContainer);
    }

    private void OnDisable()
    {
        _hostCampaignButton.UnregisterCallback<ClickEvent>(OnHostCampaignButtonClick);
        _joinCampaignButton.UnregisterCallback<ClickEvent>(OnJoinCampaignButtonClick);
        _quitButton.UnregisterCallback<ClickEvent>(OnQuitButtonClick);

        _selectedCampaignDropdownField?.UnregisterValueChangedCallback(OnSelectedCampaignChanged);
        _allowedPlayersDropdownField?.UnregisterValueChangedCallback(OnAllowedPlayersChanged);
        _startCampaignButton.UnregisterCallback<ClickEvent>(OnStartCampaignButtonClick);
        if (sessionManager != null)
        {
            sessionManager.SessionChanged -= RefreshPlayersScrollView;
            sessionManager.SessionChanged -= UpdateStartCampaignButtonState;
            sessionManager.ActiveSessionIdChanged -= OnActiveSessionIdChanged;
        }
        _disableJoinToggle?.UnregisterValueChangedCallback(OnDisableJoinChanged);

        if (_refreshButton != null)
        {
            _refreshButton.clicked -= OnRefreshCampaignsClicked;
        }

        if (sessionManager != null)
        {
            sessionManager.SessionChanged -= RefreshCampaignsScrollView;
        }
    }

    private async void OnRefreshCampaignsClicked()
    {
        if (sessionManager == null)
            return;

        _refreshButton?.SetEnabled(false);
        try
        {
            QuerySessionsResults results = await sessionManager.QueryAvailableSessionsAsync();
            if (results != null)
            {
                _availableSessions = (IReadOnlyList<ISessionInfo>)results.Sessions;
                RefreshCampaignsScrollView();
            }
        }
        finally
        {
            _refreshButton?.SetEnabled(true);
        }
    }

    private void RefreshCampaignsScrollView()
    {
        if (_campaignsScrollView == null)
            return;

        _campaignsScrollView.Clear();

        if (sessionManager == null)
            return;

        // If already in a session, only show that joined campaign with a "Leave" button
        if (sessionManager.ActiveSession != null)
        {
            var active = sessionManager.ActiveSession;
            int currentPlayers = active.Players?.Count ?? 0;
            int maxPlayers = active.MaxPlayers;

            VisualElement activeRow = CreateCampaignRow(
                campaignName: active.Name,
                playerCountText: $"{currentPlayers}/{maxPlayers}",
                buttonText: "Leave",
                onActionClicked: async button =>
                {
                    button.SetEnabled(false);
                    try
                    {
                        await sessionManager.LeaveCurrentSessionAsync();
                        RefreshCampaignsScrollView();
                    }
                    finally
                    {
                        button.SetEnabled(true);
                    }
                }
            );

            _campaignsScrollView.Add(activeRow);
            return;
        }

        // Otherwise show available campaigns from the last query with a "Join" button
        if (_availableSessions == null)
            return;

        foreach (var info in _availableSessions)
        {
            string sessionId = info.Id;
            int currentPlayers = info.MaxPlayers - info.AvailableSlots;
            int maxPlayers = info.MaxPlayers;

            VisualElement row = CreateCampaignRow(
                campaignName: info.Name,
                playerCountText: $"{currentPlayers}/{maxPlayers}",
                buttonText: "Join",
                onActionClicked: async button =>
                {
                    button.SetEnabled(false);
                    try
                    {
                        await sessionManager.JoinByIdAsync(sessionId);
                        RefreshCampaignsScrollView();
                    }
                    finally
                    {
                        button.SetEnabled(true);
                    }
                }
            );

            _campaignsScrollView.Add(row);
        }
    }

    private static VisualElement CreateCampaignRow(
        string campaignName,
        string playerCountText,
        string buttonText,
        Func<Button, Task> onActionClicked)
    {
        VisualElement row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.justifyContent = Justify.SpaceBetween;
        row.style.alignItems = Align.Center;
        row.style.paddingLeft = 8;
        row.style.paddingRight = 8;
        row.style.paddingTop = 4;
        row.style.paddingBottom = 4;

        Label nameLabel = new Label(campaignName);
        nameLabel.style.flexGrow = 1;
        row.Add(nameLabel);

        Label countLabel = new Label(playerCountText);
        countLabel.style.marginRight = 12;
        row.Add(countLabel);

        Button actionButton = new Button();
        actionButton.text = buttonText;
        actionButton.clicked += async () => await onActionClicked(actionButton);
        row.Add(actionButton);

        return row;
    }

    private void OnActiveSessionIdChanged(string sessionId)
    {
        UpdateStartCampaignButtonState();
        RefreshPlayersScrollView();
    }

    private void UpdateStartCampaignButtonState()
    {
        if (_startCampaignButton == null)
            return;

        bool isHostInSession = sessionManager != null && sessionManager.IsCurrentPlayerHost;
        _startCampaignButton.text = isHostInSession ? "Leave Campaign" : "Start Campaign";
    }

    private async void OnStartCampaignButtonClick(ClickEvent evt)
    {
        if (sessionManager == null)
        {
            Debug.LogError("SessionManager reference is not assigned on MainMenuEvents.");
            return;
        }

        _startCampaignButton?.SetEnabled(false);
        try
        {
            if (sessionManager.IsCurrentPlayerHost)
            {
                Debug.Log("Leave Campaign button clicked.");
                await sessionManager.LeaveSessionAsHostAsync();
            }
            else
            {
                Debug.Log("Start Campaign button clicked.");
                bool isLocked = _disableJoinToggle != null && _disableJoinToggle.value;
                await sessionManager.StartSessionAsHostAsync(isLocked: isLocked);
            }
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
        }
        finally
        {
            UpdateStartCampaignButtonState();
            RefreshPlayersScrollView();
            _startCampaignButton?.SetEnabled(true);
        }
    }

    private async void OnDisableJoinChanged(ChangeEvent<bool> evt)
    {
        if (sessionManager == null || sessionManager.ActiveSession == null)
            return;

        _disableJoinToggle?.SetEnabled(false);
        try
        {
            await sessionManager.SetSessionLockedAsync(evt.newValue);
        }
        finally
        {
            _disableJoinToggle?.SetEnabled(true);
        }
    }

    private void RefreshPlayersScrollView()
    {
        if (_playersScrollView == null)
            return;

        _playersScrollView.Clear();

        var session = sessionManager != null ? sessionManager.ActiveSession : null;
        if (session == null || session.Players == null)
            return;

        bool isHost = sessionManager.IsCurrentPlayerHost;

        foreach (var player in session.Players)
        {
            // Exclude the host
            if (player.Id == session.Host)
                continue;

            string displayName = GetPlayerDisplayName(player);
            string targetPlayerId = player.Id;

            VisualElement row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = 8;
            row.style.paddingRight = 8;
            row.style.paddingTop = 4;
            row.style.paddingBottom = 4;

            Label nameLabel = new Label(displayName);
            nameLabel.style.flexGrow = 1;
            row.Add(nameLabel);

            if (isHost)
            {
                Button kickButton = new Button();
                kickButton.text = "Kick";
                kickButton.clicked += async () =>
                {
                    kickButton.SetEnabled(false);
                    try
                    {
                        await sessionManager.KickPlayerAsync(targetPlayerId);
                    }
                    finally
                    {
                        kickButton.SetEnabled(true);
                    }
                };
                row.Add(kickButton);
            }

            _playersScrollView.Add(row);
        }
    }

    private static string GetPlayerDisplayName(IReadOnlyPlayer player)
    {
        if (player.Properties != null &&
            player.Properties.TryGetValue("name", out PlayerProperty nameProp) &&
            !string.IsNullOrWhiteSpace(nameProp.Value))
        {
            return nameProp.Value;
        }

        return "Player";
    }

    private void InitializeAllowedPlayersDropdown()
    {
        if (_allowedPlayersDropdownField == null)
        {
            return;
        }

        List<string> playerCounts = new List<string> { "1", "2", "3", "4", "5", "6", "7", "8" };
        _allowedPlayersDropdownField.choices = playerCounts;

        int initialCount = (GameSettings.AllowedPlayers >= 1 && GameSettings.AllowedPlayers <= 8)
            ? GameSettings.AllowedPlayers
            : 5;

        string initialValue = initialCount.ToString();
        _allowedPlayersDropdownField.SetValueWithoutNotify(initialValue);
        GameSettings.AllowedPlayers = initialCount;
    }

    private void OnAllowedPlayersChanged(ChangeEvent<string> evt)
    {
        if (int.TryParse(evt.newValue, out int parsedCount) && parsedCount >= 1 && parsedCount <= 8)
        {
            GameSettings.AllowedPlayers = parsedCount;
            GameSettings.Save();
            Debug.Log($"AllowedPlayers updated to: {GameSettings.AllowedPlayers}");
        }
    }

    private void InitializeCampaignDropdown()
    {
        if (_selectedCampaignDropdownField == null)
        {
            return;
        }

        string hostAssetsPath = Path.Combine(Application.persistentDataPath, GameSettings.HostAssetsFolderName);
        List<string> folderNames = new List<string>();

        if (Directory.Exists(hostAssetsPath))
        {
            string[] subDirectories = Directory.GetDirectories(hostAssetsPath);
            for (int i = 0; i < subDirectories.Length; i++)
            {
                folderNames.Add(Path.GetFileName(subDirectories[i]));
            }
        }

        _selectedCampaignDropdownField.choices = folderNames;

        if (folderNames.Count > 0)
        {
            _selectedCampaignDropdownField.SetValueWithoutNotify(folderNames[0]);
            GameSettings.SelectedFolder = folderNames[0];
        }
        else
        {
            _selectedCampaignDropdownField.SetValueWithoutNotify(string.Empty);
            GameSettings.SelectedFolder = string.Empty;
        }
    }

    private void OnSelectedCampaignChanged(ChangeEvent<string> evt)
    {
        GameSettings.SelectedFolder = evt.newValue;
        GameSettings.Save();
    }

    private void OnHostCampaignButtonClick(ClickEvent evt)
    {
        Debug.Log("Host Campaign button clicked.");
        DisplayOnly(_hostCampaignContainer);
    }

    private void OnJoinCampaignButtonClick(ClickEvent evt)
    {
        Debug.Log("Join Campaign button clicked.");
        DisplayOnly(_joinCampaignContainer);
    }

    private void OnQuitButtonClick(ClickEvent evt)
    {
        Debug.Log("Quit button clicked.");
        Application.Quit();
    }

    private void DisplayOnly(VisualElement containerToShow)
    {
        _defaultContainer.style.display = containerToShow == _defaultContainer ? DisplayStyle.Flex : DisplayStyle.None;
        _hostCampaignContainer.style.display = containerToShow == _hostCampaignContainer ? DisplayStyle.Flex : DisplayStyle.None;
        _joinCampaignContainer.style.display = containerToShow == _joinCampaignContainer ? DisplayStyle.Flex : DisplayStyle.None;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            ToggleMenuVisibility();
        }
    }

    private void ToggleMenuVisibility()
    {
        bool hasActiveSession = sessionManager != null && sessionManager.ActiveSession != null;

        if (!hasActiveSession && _hostCampaignContainer.style.display == DisplayStyle.Flex || _joinCampaignContainer.style.display == DisplayStyle.Flex)
        {
            Debug.Log("Returning to default menu.");
            DisplayOnly(_defaultContainer);
        }
        else
        {
            Debug.Log("Toggling menu visibility.");
            bool isVisible = _uiDocument.rootVisualElement.resolvedStyle.display != DisplayStyle.None;
            _uiDocument.rootVisualElement.style.display = isVisible ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
