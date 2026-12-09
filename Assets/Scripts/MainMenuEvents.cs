using System.Collections.Generic;
using System.IO;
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
    private VisualElement _joinCampaignContainer;
    [SerializeField] private TransferManager _transferManager;
    private DropdownField _selectedCampaignDropdownField;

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

        _joinCampaignContainer = _uiDocument.rootVisualElement.Q<VisualElement>("JoinCampaignContainer");
    }

    private void OnDisable()
    {
        _hostCampaignButton.UnregisterCallback<ClickEvent>(OnHostCampaignButtonClick);
        _joinCampaignButton.UnregisterCallback<ClickEvent>(OnJoinCampaignButtonClick);
        _quitButton.UnregisterCallback<ClickEvent>(OnQuitButtonClick);

        _selectedCampaignDropdownField?.UnregisterValueChangedCallback(OnSelectedCampaignChanged);
    }

    private void InitializeCampaignDropdown()
    {
        if (_selectedCampaignDropdownField == null || _transferManager == null)
        {
            return;
        }

        string hostAssetsPath = Path.Combine(Application.persistentDataPath, _transferManager.HostAssetsFolderName);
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
            string currentSelection = _transferManager.SelectedFolder;
            if (!string.IsNullOrWhiteSpace(currentSelection) && folderNames.Contains(currentSelection))
            {
                _selectedCampaignDropdownField.SetValueWithoutNotify(currentSelection);
            }
            else
            {
                _selectedCampaignDropdownField.value = folderNames[0];
                _transferManager.SelectedFolder = folderNames[0];
            }
        }
        else
        {
            _selectedCampaignDropdownField.SetValueWithoutNotify(string.Empty);
            _transferManager.SelectedFolder = string.Empty;
        }
    }

    private void OnSelectedCampaignChanged(ChangeEvent<string> evt)
    {
        if (_transferManager != null)
        {
            _transferManager.SelectedFolder = evt.newValue;
        }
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
        if (_hostCampaignContainer.style.display == DisplayStyle.Flex || _joinCampaignContainer.style.display == DisplayStyle.Flex)
        {
            DisplayOnly(_defaultContainer);
        }
        else
        {
            bool isVisible = _uiDocument.rootVisualElement.resolvedStyle.display != DisplayStyle.None;
            _uiDocument.rootVisualElement.style.display = isVisible ? DisplayStyle.None : DisplayStyle.Flex;
        }
    }
}
