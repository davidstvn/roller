using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

public class MainMenuEvents : MonoBehaviour
{
    private UIDocument _uiDocument;
    private Button _hostCampaignButton;
    private Button _joinCampaignButton;
    private Button _quitButton;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();

        _hostCampaignButton = _uiDocument.rootVisualElement.Q<Button>("HostCampaignButton");
        _joinCampaignButton = _uiDocument.rootVisualElement.Q<Button>("JoinCampaignButton");
        _quitButton = _uiDocument.rootVisualElement.Q<Button>("QuitButton");

        _hostCampaignButton.RegisterCallback<ClickEvent>(OnButtonClick);
        _joinCampaignButton.RegisterCallback<ClickEvent>(OnButtonClick);
        _quitButton.RegisterCallback<ClickEvent>(OnButtonClick);
    }

    private void OnDisable()
    {
        _hostCampaignButton.UnregisterCallback<ClickEvent>(OnButtonClick);
        _joinCampaignButton.UnregisterCallback<ClickEvent>(OnButtonClick);
        _quitButton.UnregisterCallback<ClickEvent>(OnButtonClick);
    }

    private void OnButtonClick(ClickEvent evt)
    {
        if (evt.target == _hostCampaignButton)
        {
            Debug.Log("Host Campaign button clicked.");
            // Load the campaign scene or perform related actions
        }
        else if (evt.target == _joinCampaignButton)
        {
            Debug.Log("Join Campaign button clicked.");
            // Load the multiplayer scene or perform related actions
        }
        else if (evt.target == _quitButton)
        {
            Debug.Log("Quit button clicked.");
            Application.Quit();
        }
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
        bool isVisible = _uiDocument.rootVisualElement.resolvedStyle.display != DisplayStyle.None;
        _uiDocument.rootVisualElement.style.display = isVisible ? DisplayStyle.None : DisplayStyle.Flex;
    }
}
