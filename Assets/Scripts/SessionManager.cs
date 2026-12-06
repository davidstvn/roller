using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;

public class SessionManager : MonoBehaviour
{
    private const string SessionTypePrefPrefix = "mps_session_type_";

    private ISession _activeSession;
    private readonly List<ISessionInfo> _queriedSessions = new();
    private bool _isReady;
    private bool _isBusy;

    async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            await VivoxService.Instance.InitializeAsync();
            _isReady = true;
            Debug.Log($"Signed in! PlayerID: {AuthenticationService.Instance.PlayerId}");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    async void Update()
    {
        if (!_isReady || Keyboard.current == null)
            return;

        try
        {
            // H: Host a discoverable public session
            if (Keyboard.current.hKey.wasPressedThisFrame)
            {
                await StartSessionAsHostAsync();
            }
            // L: Query and list available sessions in Console
            else if (Keyboard.current.lKey.wasPressedThisFrame)
            {
                await ListAvailableSessionsAsync();
            }
            // J: Join the first session from the last 'L' query
            else if (Keyboard.current.jKey.wasPressedThisFrame)
            {
                if (_activeSession != null)
                {
                    Debug.LogWarning($"Already in session '{_activeSession.Name}' ({_activeSession.Id}). Press 'K' to leave first.");
                }
                else if (_queriedSessions.Count > 0)
                {
                    await JoinByIdAsync(_queriedSessions[0].Id);
                }
                else
                {
                    Debug.LogWarning("No queried sessions cached. Press 'L' first to list sessions.");
                }
            }
            // K: Leave the current active session
            else if (Keyboard.current.kKey.wasPressedThisFrame)
            {
                await LeaveSessionAsync();
            }
            // R: Reconnect to an existing joined session after disconnect
            else if (Keyboard.current.rKey.wasPressedThisFrame)
            {
                await ReconnectAsync();
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    public async Task StartSessionAsHostAsync(string sessionType = null)
    {
        if (_isBusy)
            return;

        if (_activeSession != null)
        {
            Debug.LogWarning($"Already in session {_activeSession.Id} (Code: {_activeSession.Code}). Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            var options = new SessionOptions
            {
                MaxPlayers = 2,
                IsPrivate = false // Must be false for QuerySessionsAsync discovery
            }.WithRelayNetwork();

            if (!string.IsNullOrEmpty(sessionType))
            {
                options.Type = sessionType;
            }

            _activeSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            SaveSessionTypeMapping(_activeSession.Id, options.Type);

            Debug.Log($"Hosted session '{_activeSession.Name}' | ID: {_activeSession.Id} | Code: {_activeSession.Code}");
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task ListAvailableSessionsAsync()
    {
        if (_isBusy)
            return;

        _isBusy = true;
        try
        {
            var queryOptions = new QuerySessionsOptions();
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(queryOptions);

            _queriedSessions.Clear();
            _queriedSessions.AddRange(results.Sessions);

            Debug.Log($"Found {_queriedSessions.Count} available session(s):");
            for (int i = 0; i < _queriedSessions.Count; i++)
            {
                ISessionInfo info = _queriedSessions[i];
                Debug.Log($"[{i}] Name: '{info.Name}' | ID: {info.Id} | Players: {info.MaxPlayers - info.AvailableSlots}/{info.MaxPlayers}");
            }
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task JoinByCodeAsync(string joinCode, string sessionType = null)
    {
        if (_isBusy || string.IsNullOrWhiteSpace(joinCode))
            return;

        if (_activeSession != null)
        {
            Debug.LogWarning($"Already in session {_activeSession.Id}. Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            var joinOptions = new JoinSessionOptions();
            if (!string.IsNullOrEmpty(sessionType))
            {
                joinOptions.Type = sessionType;
            }

            _activeSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode.Trim(), joinOptions);
            SaveSessionTypeMapping(_activeSession.Id, joinOptions.Type);

            Debug.Log($"Joined by code '{joinCode}' -> Session ID: {_activeSession.Id}");
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task JoinByIdAsync(string sessionId, string sessionType = null)
    {
        if (_isBusy || string.IsNullOrWhiteSpace(sessionId))
            return;

        if (_activeSession != null)
        {
            Debug.LogWarning($"Already in session {_activeSession.Id}. Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            var joinOptions = new JoinSessionOptions();
            if (!string.IsNullOrEmpty(sessionType))
            {
                joinOptions.Type = sessionType;
            }

            _activeSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);
            SaveSessionTypeMapping(_activeSession.Id, joinOptions.Type);

            Debug.Log($"Joined by ID -> Session '{_activeSession.Name}' ({_activeSession.Id})");
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task LeaveSessionAsync()
    {
        if (_isBusy)
            return;

        if (_activeSession == null)
        {
            Debug.Log("No active session to leave.");
            return;
        }

        _isBusy = true;
        string sessionId = _activeSession.Id;
        try
        {
            await _activeSession.LeaveAsync();
            Debug.Log($"Left session {sessionId}.");
        }
        catch (SessionException e)
        {
            // The Multiplayer Services SDK uses SessionException for API errors.
            Debug.Log(e);
        }
        finally
        {
            _activeSession = null;
            _isBusy = false;
        }
    }

    public async Task ReconnectAsync()
    {
        if (_isBusy)
            return;

        if (_activeSession != null)
        {
            Debug.LogWarning($"Already in session {_activeSession.Id}. Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            IList<string> joinedSessionIds = await MultiplayerService.Instance.GetJoinedSessionIdsAsync();
            if (joinedSessionIds == null || joinedSessionIds.Count == 0)
            {
                Debug.Log("No joined sessions found to reconnect to.");
                return;
            }

            string targetSessionId = joinedSessionIds[0];
            var reconnectOptions = new ReconnectSessionOptions();

            if (TryGetSavedSessionType(targetSessionId, out string savedType) && !string.IsNullOrEmpty(savedType))
            {
                reconnectOptions.Type = savedType;
            }

            _activeSession = await MultiplayerService.Instance.ReconnectToSessionAsync(targetSessionId, reconnectOptions);
            Debug.Log($"Reconnected to session {targetSessionId}.");
        }
        finally
        {
            _isBusy = false;
        }
    }

    private static void SaveSessionTypeMapping(string sessionId, string sessionType)
    {
        if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(sessionType))
            return;

        PlayerPrefs.SetString(SessionTypePrefPrefix + sessionId, sessionType);
        PlayerPrefs.Save();
    }

    private static bool TryGetSavedSessionType(string sessionId, out string sessionType)
    {
        string key = SessionTypePrefPrefix + sessionId;
        if (PlayerPrefs.HasKey(key))
        {
            sessionType = PlayerPrefs.GetString(key);
            return true;
        }

        sessionType = null;
        return false;
    }

    //private async void OnDestroy()
    //{
    //    if (_activeSession != null)
    //    {
    //        try
    //        {
    //            await _activeSession.LeaveAsync();
    //        }
    //        catch
    //        {
    //            // Ignore teardown errors when exiting Play Mode or changing scenes
    //        }
    //        finally
    //        {
    //            _activeSession = null;
    //        }
    //    }
    //}
}