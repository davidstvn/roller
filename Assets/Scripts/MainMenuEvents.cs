using UnityEngine;
using UnityEngine.UIElements;

public class MainMenuEvents : MonoBehaviour
{
    private UIDocument _uiDocument;
    private Button _selectCampaignButton;
    private Button _multiplayerButton;
    private Button _quitButton;

    private void Awake()
    {
        _uiDocument = GetComponent<UIDocument>();

        _selectCampaignButton = _uiDocument.rootVisualElement.Q<Button>("SelectCampaignButton");
        _multiplayerButton = _uiDocument.rootVisualElement.Q<Button>("MultiplayerButton");
        _quitButton = _uiDocument.rootVisualElement.Q<Button>("QuitButton");

        _selectCampaignButton.RegisterCallback<ClickEvent>(OnButtonClick);
        _multiplayerButton.RegisterCallback<ClickEvent>(OnButtonClick);
        _quitButton.RegisterCallback<ClickEvent>(OnButtonClick);
    }

    private void OnDisable()
    {
        _selectCampaignButton.UnregisterCallback<ClickEvent>(OnButtonClick);
        _multiplayerButton.UnregisterCallback<ClickEvent>(OnButtonClick);
        _quitButton.UnregisterCallback<ClickEvent>(OnButtonClick);
    }

    private void OnButtonClick(ClickEvent evt)
    {
        if (evt.target == _selectCampaignButton)
        {
            Debug.Log("Select Campaign button clicked.");
            // Load the campaign scene or perform related actions
        }
        else if (evt.target == _multiplayerButton)
        {
            Debug.Log("Multiplayer button clicked.");
            // Load the multiplayer scene or perform related actions
        }
        else if (evt.target == _quitButton)
        {
            Debug.Log("Quit button clicked.");
            Application.Quit();
        }
    }
}
