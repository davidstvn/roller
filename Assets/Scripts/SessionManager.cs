using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class SessionManager : MonoBehaviour
{
    private const string SessionTypePrefPrefix = "mps_session_type_";

    private ISession _activeSession;
    public ISession ActiveSession => _activeSession;
    public bool IsCurrentPlayerHost => _activeSession != null && _activeSession.Host == AuthenticationService.Instance.PlayerId;
    public event Action SessionChanged;
    public event Action SessionDeleted;
    private readonly List<ISessionInfo> _queriedSessions = new(); // For testing, to be deleted.
    private bool _isReady;
    private bool _isBusy;

    public string ActiveSessionId => _activeSession?.Id;
    public event Action<string> ActiveSessionIdChanged;
    public const string AssetsReadyKey = "assetsReady";

    public Text text;

    private void Log(string message)
    {
        Debug.Log(message);
        if (text != null)
        {
            text.text += message + "\n";
        }
    }
    private void LogWarning(string message)
    {
        Debug.LogWarning(message);
        if (text != null)
        {
            text.text += message + "\n";
        }
    }

    private void LogException(Exception e)
    {
        Debug.LogException(e);
        if (text != null)
        {
            text.text += e.Message + "\n";
        }
    }

    async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
            await VivoxService.Instance.InitializeAsync();
            _isReady = true;
            Log($"Signed in! PlayerID: {AuthenticationService.Instance.PlayerId}");
        }
        catch (Exception e)
        {
            LogException(e);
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
                    LogWarning($"Already in session '{_activeSession.Name}' ({_activeSession.Id}). Press 'K' to leave first.");
                }
                else if (_queriedSessions.Count > 0)
                {
                    await JoinByIdAsync(_queriedSessions[0].Id);
                }
                else
                {
                    LogWarning("No queried sessions cached. Press 'L' first to list sessions.");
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
            // In Update(), replace the 'P' key block with:
            else if (Keyboard.current.pKey.wasPressedThisFrame)
            {
                await KickFirstNonHostPlayerAsync();
            }
        }
        catch (Exception e)
        {
            LogException(e);
        }
    }

    public bool AreSessionAssetsReady
    {
        get
        {
            if (_activeSession?.Properties == null)
                return false;

            return _activeSession.Properties.TryGetValue(AssetsReadyKey, out SessionProperty prop)
                   && prop.Value == "true";
        }
    }

    public async Task SetSessionAssetsReadyAsync(bool ready)
    {
        if (_activeSession == null || !IsCurrentPlayerHost)
            return;

        try
        {
            IHostSession hostSession = _activeSession.AsHost();
            hostSession.SetProperty(AssetsReadyKey, new SessionProperty(ready ? "true" : "false", VisibilityPropertyOptions.Public));
            await hostSession.SavePropertiesAsync();
            Log($"Session '{AssetsReadyKey}' set to {ready}.");
        }
        catch (SessionException e)
        {
            LogException(e);
        }
    }

    public async Task KickFirstNonHostPlayerAsync()
    {
        if (_activeSession == null)
        {
            LogWarning("No active session to kick a player from.");
            return;
        }

        if (_activeSession.Host != AuthenticationService.Instance.PlayerId)
        {
            LogWarning("Only the host can kick players.");
            return;
        }

        string targetPlayerId = null;
        if (_activeSession.Players != null)
        {
            foreach (var player in _activeSession.Players)
            {
                if (player.Id != AuthenticationService.Instance.PlayerId)
                {
                    targetPlayerId = player.Id;
                    break;
                }
            }
        }

        if (!string.IsNullOrEmpty(targetPlayerId))
        {
            await KickPlayerAsync(targetPlayerId);
        }
        else
        {
            Log("No other players in the session to kick.");
        }
    }

    public async Task StartSessionAsHostAsync(string sessionType = null, bool isLocked = false)
    {
        if (_isBusy)
            return;

        if (_activeSession != null)
        {
            LogWarning($"Already in session {_activeSession.Id} (Code: {_activeSession.Code}). Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            string sessionName = string.IsNullOrWhiteSpace(GameSettings.SelectedFolder) ? "Adventure" : GameSettings.SelectedFolder.Trim();

            var options = new SessionOptions
            {
                Name = sessionName,
                MaxPlayers = GameSettings.AllowedPlayers,
                IsPrivate = false,
                IsLocked = isLocked,
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { AssetsReadyKey, new SessionProperty("false", VisibilityPropertyOptions.Public) }
                },
                PlayerProperties = new Dictionary<string, PlayerProperty>
                {
                    { "name", new PlayerProperty(GameSettings.PlayerName, VisibilityPropertyOptions.Public) }
                }
            }.WithRelayNetwork();

            if (!string.IsNullOrEmpty(sessionType))
            {
                options.Type = sessionType;
            }

            _activeSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            ActiveSessionIdChanged?.Invoke(_activeSession?.Id);
            AttachSessionEvents(_activeSession);
            SaveSessionTypeMapping(_activeSession.Id, options.Type);

            Log($"Hosted session '{_activeSession.Name}' | ID: {_activeSession.Id} | Session name: {_activeSession.Name} | Code: {_activeSession.Code} | Host name: {_activeSession.CurrentPlayer.Properties["name"].Value}");

            StartNetcodeAsHost();
            await JoinVivoxForSessionAsync(_activeSession.Id);
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task SetSessionLockedAsync(bool isLocked)
    {
        if (_isBusy)
            return;

        if (_activeSession == null)
            return;

        if (_activeSession.Host != AuthenticationService.Instance.PlayerId)
        {
            LogWarning("Only the host can lock or unlock the session.");
            return;
        }

        _isBusy = true;
        try
        {
            IHostSession hostSession = _activeSession.AsHost();
            hostSession.IsLocked = isLocked;
            await hostSession.SavePropertiesAsync();
            Log($"Session '{_activeSession.Name}' lock state set to: {isLocked}");
        }
        catch (SessionException e)
        {
            LogException(e);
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

            Log($"Found {_queriedSessions.Count} available session(s):");
            for (int i = 0; i < _queriedSessions.Count; i++)
            {
                ISessionInfo info = _queriedSessions[i];
                Log($"[{i}] Name: '{info.Name}' | ID: {info.Id} | Players: {info.MaxPlayers - info.AvailableSlots}/{info.MaxPlayers}");
            }
        }
        finally
        {
            _isBusy = false;
        }
    }

    public async Task<QuerySessionsResults> QueryAvailableSessionsAsync()
    {
        if (_isBusy)
            return null;

        _isBusy = true;
        try
        {
            var queryOptions = new QuerySessionsOptions();
            QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(queryOptions);

            var sessions = results?.Sessions;
            int count = sessions?.Count ?? 0;

            Log($"Found {count} available session(s):");
            for (int i = 0; i < count; i++)
            {
                ISessionInfo info = sessions[i];
                Log($"[{i}] Name: '{info.Name}' | ID: {info.Id} | Players: {info.MaxPlayers - info.AvailableSlots}/{info.MaxPlayers}");
            }

            return results;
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
            LogWarning($"Already in session {_activeSession.Id}. Press 'K' to leave first.");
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
            joinOptions.PlayerProperties = new Dictionary<string, PlayerProperty>
            {
                { "name", new PlayerProperty(GameSettings.PlayerName, VisibilityPropertyOptions.Public) }
            };

            _activeSession = await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, joinOptions);
            ActiveSessionIdChanged?.Invoke(_activeSession?.Id);
            AttachSessionEvents(_activeSession);
            SaveSessionTypeMapping(_activeSession.Id, joinOptions.Type);

            Log($"Joined by ID -> Session '{_activeSession.Name}' ({_activeSession.Id}) | Client name: {_activeSession.CurrentPlayer.Properties["name"].Value}");

            StartNetcodeAsClient();
            await JoinVivoxForSessionAsync(_activeSession.Id);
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
            Log("No active session to leave.");
            return;
        }

        _isBusy = true;
        string sessionId = _activeSession.Id;
        try
        {
            await LeaveVivoxChannelAsync(sessionId);
            StopNetcode();

            await _activeSession.LeaveAsync();
            Log($"Left session {sessionId}.");
        }
        catch (SessionException e)
        {
            LogException(e);
        }
        finally
        {
            DetachSessionEvents(_activeSession);
            _activeSession = null;
            ActiveSessionIdChanged?.Invoke(null);
            _isBusy = false;
        }
    }

    public async Task ReconnectAsync()
    {
        if (_isBusy)
            return;

        if (_activeSession != null)
        {
            LogWarning($"Already in session {_activeSession.Id}. Press 'K' to leave first.");
            return;
        }

        _isBusy = true;
        try
        {
            IList<string> joinedSessionIds = await MultiplayerService.Instance.GetJoinedSessionIdsAsync();
            if (joinedSessionIds == null || joinedSessionIds.Count == 0)
            {
                Log("No joined sessions found to reconnect to.");
                return;
            }

            string targetSessionId = joinedSessionIds[0];
            var reconnectOptions = new ReconnectSessionOptions();

            if (TryGetSavedSessionType(targetSessionId, out string savedType) && !string.IsNullOrEmpty(savedType))
            {
                reconnectOptions.Type = savedType;
            }

            _activeSession = await MultiplayerService.Instance.ReconnectToSessionAsync(targetSessionId, reconnectOptions);
            ActiveSessionIdChanged?.Invoke(_activeSession?.Id);
            AttachSessionEvents(_activeSession);
            Log($"Reconnected to session {targetSessionId}.");

            StartNetcodeAsClient();
            await JoinVivoxForSessionAsync(_activeSession.Id);
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task JoinVivoxForSessionAsync(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId))
            return;

        if (!VivoxService.Instance.IsLoggedIn)
        {
            var loginOptions = new LoginOptions
            {
                DisplayName = AuthenticationService.Instance.PlayerId
            };
            await VivoxService.Instance.LoginAsync(loginOptions);
        }

        await VivoxService.Instance.JoinGroupChannelAsync(sessionId, ChatCapability.AudioOnly);
        Log($"Joined Vivox voice channel: {sessionId}");
    }

    private async Task LeaveVivoxChannelAsync(string sessionId)
    {
        if (string.IsNullOrEmpty(sessionId) || !VivoxService.Instance.IsLoggedIn)
            return;

        await VivoxService.Instance.LeaveChannelAsync(sessionId);
        Log($"Left Vivox voice channel: {sessionId}");
    }

    private void StartNetcodeAsHost()
    {
        var netcode = NetworkManager.Singleton;
        if (netcode == null)
        {
            LogWarning("No NetworkManager found in scene.");
            return;
        }

        if (!netcode.IsListening)
        {
            netcode.StartHost();
            Log("Started Netcode Host.");
        }
    }

    private void StartNetcodeAsClient()
    {
        var netcode = NetworkManager.Singleton;
        if (netcode == null)
        {
            LogWarning("No NetworkManager found in scene.");
            return;
        }

        if (!netcode.IsListening)
        {
            netcode.StartClient();
            Log("Started Netcode Client.");
        }
    }

    private void StopNetcode()
    {
        var netcode = NetworkManager.Singleton;
        if (netcode != null && netcode.IsListening)
        {
            netcode.Shutdown();
            Log("Stopped Netcode.");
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

    public async Task KickPlayerAsync(string playerId)
    {
        if (_isBusy)
            return;

        if (string.IsNullOrWhiteSpace(playerId))
        {
            LogWarning("Cannot kick player: playerId is empty.");
            return;
        }

        if (_activeSession == null)
        {
            LogWarning("No active session to kick a player from.");
            return;
        }

        if (playerId == AuthenticationService.Instance.PlayerId)
        {
            LogWarning("Use LeaveSessionAsync() instead of kicking yourself.");
            return;
        }

        // Check current host ID (accounts for host migration if a previous host left)
        if (_activeSession.Host != AuthenticationService.Instance.PlayerId)
        {
            LogWarning($"Only the current host ({_activeSession.Host}) can kick players.");
            return;
        }

        if (!_activeSession.HasPlayer(playerId))
        {
            LogWarning($"Player '{playerId}' is not currently in session '{_activeSession.Id}'.");
            return;
        }

        _isBusy = true;
        try
        {
            IHostSession hostSession = _activeSession.AsHost();
            await hostSession.RemovePlayerAsync(playerId);
            Log($"Kicked player '{playerId}' from session '{_activeSession.Id}'.");
        }
        catch (SessionException e)
        {
            LogException(e);
        }
        finally
        {
            _isBusy = false;
        }
    }

    private void AttachSessionEvents(ISession session)
    {
        if (session == null)
            return;

        session.PlayerJoined -= HandlePlayerJoined;
        session.PlayerJoined += HandlePlayerJoined;

        session.PlayerHasLeft -= HandlePlayerHasLeft;
        session.PlayerHasLeft += HandlePlayerHasLeft;

        session.RemovedFromSession -= HandleRemovedFromSession;
        session.RemovedFromSession += HandleRemovedFromSession;

        session.Changed -= HandleSessionChanged;
        session.Changed += HandleSessionChanged;

        session.Deleted -= HandleSessionDeleted;
        session.Deleted += HandleSessionDeleted;
    }

    private void DetachSessionEvents(ISession session)
    {
        if (session == null)
            return;

        session.PlayerJoined -= HandlePlayerJoined;
        session.PlayerHasLeft -= HandlePlayerHasLeft;
        session.RemovedFromSession -= HandleRemovedFromSession;
        session.Changed -= HandleSessionChanged;
        session.Deleted -= HandleSessionDeleted;
    }

    private void HandleSessionDeleted()
    {
        SessionDeleted?.Invoke();
    }

    private void HandleSessionChanged()
    {
        SessionChanged?.Invoke();
    }

    private async void HandleRemovedFromSession()
    {
        ISession removedSession = _activeSession;
        string sessionId = removedSession?.Id;

        DetachSessionEvents(removedSession);
        _activeSession = null;
        ActiveSessionIdChanged?.Invoke(null);
        SessionChanged?.Invoke();

        Log($"Removed from session '{sessionId}'. Cleaning up Vivox and Netcode...");

        try
        {
            await LeaveVivoxChannelAsync(sessionId);
        }
        catch (Exception e)
        {
            LogException(e);
        }

        StopNetcode();
    }

    private void HandlePlayerJoined(string playerId)
    {
        string playerName = playerId;

        if (_activeSession?.Players != null)
        {
            foreach (var player in _activeSession.Players)
            {
                if (player.Id == playerId)
                {
                    if (player.Properties != null &&
                        player.Properties.TryGetValue("name", out PlayerProperty nameProp) &&
                        !string.IsNullOrWhiteSpace(nameProp.Value))
                    {
                        playerName = nameProp.Value;
                    }
                    break;
                }
            }
        }

        int count = _activeSession?.Players?.Count ?? 0;
        int max = _activeSession?.MaxPlayers ?? 0;
        Log($"Player joined session '{_activeSession?.Name}': {playerName} ({playerId}) ({count}/{max} players)");
    }

    private void HandlePlayerHasLeft(string playerId)
    {
        int count = _activeSession?.Players?.Count ?? 0;
        int max = _activeSession?.MaxPlayers ?? 0;
        Log($"Player left session '{_activeSession?.Name}': {playerId} ({count}/{max} players)");
    }

    public async Task LeaveSessionAsHostAsync()
    {
        if (_isBusy)
            return;

        if (_activeSession == null)
        {
            Log("No active session to leave.");
            return;
        }

        if (!IsCurrentPlayerHost)
        {
            LogWarning("Only the host can call LeaveSessionAsHostAsync. Falling back to LeaveSessionAsync.");
            await LeaveSessionAsync();
            return;
        }

        _isBusy = true;
        string sessionId = _activeSession.Id;
        string localPlayerId = AuthenticationService.Instance.PlayerId;

        try
        {
            IHostSession hostSession = _activeSession.AsHost();

            // Snapshot non-host player IDs first to avoid collection modification errors while kicking
            List<string> playersToKick = new List<string>();
            if (_activeSession.Players != null)
            {
                foreach (var player in _activeSession.Players)
                {
                    if (player.Id != localPlayerId)
                    {
                        playersToKick.Add(player.Id);
                    }
                }
            }

            foreach (string playerId in playersToKick)
            {
                try
                {
                    await hostSession.RemovePlayerAsync(playerId);
                    Log($"Kicked player '{playerId}' before closing session.");
                }
                catch (SessionException e)
                {
                    LogException(e);
                }
            }

            await LeaveVivoxChannelAsync(sessionId);
            StopNetcode();

            // DeleteAsync permanently removes the session from the backend and disconnects the host
            await hostSession.DeleteAsync();
            Log($"Deleted session {sessionId}.");
        }
        catch (SessionException e)
        {
            LogException(e);
        }
        finally
        {
            DetachSessionEvents(_activeSession);
            _activeSession = null;
            ActiveSessionIdChanged?.Invoke(null);
            SessionChanged?.Invoke();
            _isBusy = false;
        }
    }

    public async Task LeaveCurrentSessionAsync()
    {
        if (_activeSession == null)
            return;

        if (IsCurrentPlayerHost)
        {
            await LeaveSessionAsHostAsync();
        }
        else
        {
            await LeaveSessionAsync();
        }
    }
}