using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.InputSystem;

public class SessionManager : MonoBehaviour
{
    private ISession _activeSession;
    private bool _isReady;
    private bool _isStartingSession;

    async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            _isReady = true;
            Debug.Log($"Sign in anonymously succeeded! PlayerID: {AuthenticationService.Instance.PlayerId}");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    async Task StartSessionAsHost()
    {
        if (!_isReady || _isStartingSession)
            return;

        // Prevent starting a second session if already connected as host
        if (_activeSession != null)
        {
            Debug.LogWarning($"Already in session {_activeSession.Id} (Join code: {_activeSession.Code}).");
            return;
        }

        _isStartingSession = true;
        try
        {
            var options = new SessionOptions
            {
                MaxPlayers = 2
            }.WithRelayNetwork();

            _activeSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            Debug.Log($"Session {_activeSession.Id} created! Join code: {_activeSession.Code}");
        }
        finally
        {
            _isStartingSession = false;
        }
    }

    async void Update()
    {
        if (Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame)
        {
            try
            {
                await StartSessionAsHost();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
        }
    }
}