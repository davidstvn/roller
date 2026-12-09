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
        _joinCampaignContainer = _uiDocument.rootVisualElement.Q<VisualElement>("JoinCampaignContainer");
    }

    private void OnDisable()
    {
        _hostCampaignButton.UnregisterCallback<ClickEvent>(OnHostCampaignButtonClick);
        _joinCampaignButton.UnregisterCallback<ClickEvent>(OnJoinCampaignButtonClick);
        _quitButton.UnregisterCallback<ClickEvent>(OnQuitButtonClick);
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
