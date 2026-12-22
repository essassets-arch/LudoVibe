using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace LudoVibe
{
    public enum RoomJoinErrorKind
    {
        None = 0,
        InvalidCode = 1,
        RoomFull = 2,
        RoomClosed = 3,
        ConnectionError = 4,
        AuthFailed = 5,
        NotEnoughReadyPlayers = 6
    }

    public readonly struct RoomOperationResult
    {
        public readonly bool Succeeded;
        public readonly RoomJoinErrorKind ErrorKind;
        public readonly string Message;
        public readonly string RoomCode;

        public RoomOperationResult(bool succeeded, RoomJoinErrorKind errorKind = RoomJoinErrorKind.None, string message = null, string roomCode = null)
        {
            Succeeded = succeeded;
            ErrorKind = errorKind;
            Message = message ?? string.Empty;
            RoomCode = roomCode ?? string.Empty;
        }
    }

    /// <summary>
    /// Manages private 2-4 player Relay rooms via Unity Multiplayer Services Sessions (v2.4.1).
    /// Enforces human-only seats, server-side connection approval, ready checks, and safe cleanup.
    /// </summary>
    public sealed class MultiplayerSessionService
    {
        private const string PropName = "name";
        private const string PropAvatar = "avatar";
        private const string PropSkin = "skin";
        private const string PropReady = "ready";
        public const string PropQueueKey = "queue";
        public const string PublicQuickMatchPayloadToken = "QUICK_MATCH";
        public const int SessionRequestTimeoutMs = 15000;
        public const int QuickJoinLookupTimeoutSeconds = 3;

        public static string BuildQuickMatchQueueKey(int capacity) =>
            $"quick_v{OnlineProtocolVersion.WireProtocolVersion}_{Mathf.Clamp(capacity, 2, 4)}p";

        public static bool IsClientRoomCodeAuthorized(string presentedCode, string sessionCode, bool isPrivateSession, bool matchStarted)
        {
            if (!string.IsNullOrEmpty(sessionCode) &&
                string.Equals(presentedCode, sessionCode, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!isPrivateSession && !matchStarted &&
                string.Equals(presentedCode, PublicQuickMatchPayloadToken, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static async Task<T> WithTimeoutAsync<T>(Task<T> task, int timeoutMs, string timeoutMessage, CancellationToken ct = default)
        {
            var delayTask = Task.Delay(timeoutMs, ct);
            var completed = await Task.WhenAny(task, delayTask);
            if (completed == delayTask)
            {
                ct.ThrowIfCancellationRequested();
                throw new TimeoutException(timeoutMessage);
            }
            return await task;
        }

        private readonly UgsAuthenticationService _auth;
        private ISession _session;
        private NetworkLudoAuthorityBehaviour _authority;
        private OnlineLobbyRosterPayload _roster = new OnlineLobbyRosterPayload();
        private string _localReconnectNonce = string.Empty;
        private bool _isTransitioningMatchStart;
        private bool _isShuttingDown;

        public bool IsInSession => _session != null;
        public bool IsHost => _session != null && _session.IsHost;
        public bool IsPublicQuickMatch { get; private set; }
        public string RoomCode => _session?.Code ?? _roster?.RoomCode ?? string.Empty;
        public string SessionId => _session?.Id ?? string.Empty;
        public OnlineLobbyRosterPayload CurrentRoster => _roster;
        public NetworkLudoAuthorityBehaviour Authority => _authority;

        public bool AllSeatedPlayersConnected()
        {
            if (_roster == null || _roster.Seats == null || _roster.Seats.Count == 0) return false;
            for (int i = 0; i < _roster.Seats.Count; i++)
                if (!_roster.Seats[i].IsConnected) return false;
            return true;
        }

        public bool IsQuickMatchRoomFull =>
            IsPublicQuickMatch &&
            _roster != null &&
            !_roster.MatchStarted &&
            _roster.Seats != null &&
            _roster.Seats.Count >= Mathf.Clamp(_roster.Capacity, 2, 4) &&
            AllSeatedPlayersConnected();

        public bool CanStartQuickMatchNow(bool allowAiFill, out string reason)
        {
            if (!IsHost || !IsPublicQuickMatch)
            {
                reason = "Only the match host can start Quick Match.";
                return false;
            }
            if (_roster == null || _roster.MatchStarted)
            {
                reason = "Match has already started.";
                return false;
            }
            int minPlayers = allowAiFill ? 1 : 2;
            if (_roster.Seats == null || _roster.Seats.Count < minPlayers)
            {
                reason = allowAiFill ? "Waiting for player seat." : "Waiting for online players to join...";
                return false;
            }
            if (!AllSeatedPlayersConnected())
            {
                reason = "Waiting for all players to connect...";
                return false;
            }
            reason = string.Empty;
            return true;
        }

        public event Action<OnlineLobbyRosterPayload> OnRosterUpdated;
        public event Action<string> OnSessionClosed;
        public event Action<string> OnSessionConnectionLost;

        public MultiplayerSessionService(UgsAuthenticationService auth)
        {
            _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        }

        public bool CanHostStartMatch(out string reason)
        {
            if (!IsHost)
            {
                reason = "Only the room host can start the match.";
                return false;
            }
            if (_roster == null || _roster.Seats == null || _roster.Seats.Count < 2)
            {
                reason = "Waiting for at least 2 human players to join.";
                return false;
            }
            int connectedReady = 0;
            for (int i = 0; i < _roster.Seats.Count; i++)
            {
                var s = _roster.Seats[i];
                if (!s.IsConnected)
                {
                    reason = $"{s.DisplayName} is currently disconnected.";
                    return false;
                }
                if (!s.IsReady)
                {
                    reason = $"Waiting for {s.DisplayName} to tap Ready.";
                    return false;
                }
                connectedReady++;
            }
            if (connectedReady < 2)
            {
                reason = "Need at least 2 connected ready players.";
                return false;
            }
            reason = string.Empty;
            return true;
        }

        public async Task<RoomOperationResult> CreatePrivateRoomAsync(int capacity, string displayName, int avatarIndex, string tokenSkin)
        {
            int cap = Mathf.Clamp(capacity, 2, 4);
            var authRes = await _auth.EnsureSignedInAsync();
            if (!authRes.Succeeded)
                return new RoomOperationResult(false, RoomJoinErrorKind.AuthFailed, authRes.FailureReason);

            await LeaveRoomInternalAsync(silent: true);

            try
            {
                var nm = MultiplayerBootstrap.EnsureNetworkManager(ValidateClientApproval);
                MultiplayerBootstrap.SetConnectionPayload(nm, authRes.PlayerId, "CREATE");

                var opts = new SessionOptions
                {
                    Name = $"LudoVibe_{cap}P",
                    MaxPlayers = cap,
                    IsPrivate = true,
                    IsLocked = false,
                    PlayerProperties = BuildPlayerProps(displayName, avatarIndex, tokenSkin, ready: false)
                }.WithRelayNetwork();

                IHostSession hostSession = await WithTimeoutAsync(
                    MultiplayerService.Instance.CreateSessionAsync(opts),
                    SessionRequestTimeoutMs,
                    "Creating private room timed out. Please check your internet connection.");
                _session = hostSession;
                IsPublicQuickMatch = false;
                _isShuttingDown = false;
                SubscribeSessionEvents(_session);

                _authority = MultiplayerBootstrap.SpawnAuthorityOnServer(nm);
                if (_authority == null)
                {
                    await LeaveRoomInternalAsync(silent: true);
                    return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Failed to spawn network authority.");
                }

                _authority.BindClientIdentity(NetworkManager.ServerClientId, authRes.PlayerId);
                BindServerTransportEvents(nm);
                RebuildHostRoster(cap, matchStarted: false, activeMatchId: string.Empty);

                return new RoomOperationResult(true, RoomJoinErrorKind.None, string.Empty, _session.Code);
            }
            catch (SessionException ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return ClassifySessionException(ex);
            }
            catch (Exception ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Unable to create room: {ex.Message}");
            }
        }

        public async Task<RoomOperationResult> JoinPrivateRoomAsync(string roomCode, string displayName, int avatarIndex, string tokenSkin)
        {
            string cleanCode = (roomCode ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(cleanCode) || cleanCode.Length < 4 || cleanCode.Length > OnlineProtocolVersion.MaxRoomCodeLength)
            {
                return new RoomOperationResult(false, RoomJoinErrorKind.InvalidCode, "Enter a valid room code.");
            }

            var authRes = await _auth.EnsureSignedInAsync();
            if (!authRes.Succeeded)
                return new RoomOperationResult(false, RoomJoinErrorKind.AuthFailed, authRes.FailureReason);

            await LeaveRoomInternalAsync(silent: true);

            try
            {
                var nm = MultiplayerBootstrap.EnsureNetworkManager(null);
                MultiplayerBootstrap.SetConnectionPayload(nm, authRes.PlayerId, cleanCode);

                var joinOpts = new JoinSessionOptions
                {
                    PlayerProperties = BuildPlayerProps(displayName, avatarIndex, tokenSkin, ready: false)
                };

                _session = await WithTimeoutAsync(
                    MultiplayerService.Instance.JoinSessionByCodeAsync(cleanCode, joinOpts),
                    SessionRequestTimeoutMs,
                    "Joining private room timed out. Please check your internet connection.");
                IsPublicQuickMatch = false;
                _isShuttingDown = false;
                SubscribeSessionEvents(_session);

                // Wait briefly for NetworkLudoAuthorityBehaviour to replicate from Host
                int waitedMs = 0;
                while (NetworkLudoAuthorityBehaviour.ActiveInstance == null && waitedMs < 6000)
                {
                    await Task.Delay(50);
                    waitedMs += 50;
                }

                _authority = NetworkLudoAuthorityBehaviour.ActiveInstance;
                if (_authority == null)
                {
                    await LeaveRoomInternalAsync(silent: true);
                    return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Connected to room, but host authority timed out.");
                }

                BindClientAuthorityEvents(_authority);
                SyncRosterFromSessionSnapshot();
                return new RoomOperationResult(true, RoomJoinErrorKind.None, string.Empty, _session.Code);
            }
            catch (SessionException ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return ClassifySessionException(ex);
            }
            catch (Exception ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Failed to join room: {ex.Message}");
            }
        }

        /// <summary>
        /// Public Quick Match via Unity Multiplayer Services Quick Join + Relay.
        /// Searches open public rooms matching player capacity &amp; wire protocol; automatically
        /// creates an open public room if none is available right now so other players can join seamlessly.
        /// </summary>
        public async Task<RoomOperationResult> JoinOrCreateQuickMatchAsync(
            int capacity,
            string displayName,
            int avatarIndex,
            string tokenSkin,
            CancellationToken ct = default)
        {
            int cap = Mathf.Clamp(capacity, 2, 4);
            var authRes = await _auth.EnsureSignedInAsync();
            if (!authRes.Succeeded)
                return new RoomOperationResult(false, RoomJoinErrorKind.AuthFailed, authRes.FailureReason);

            await LeaveRoomInternalAsync(silent: true);

            try
            {
                ct.ThrowIfCancellationRequested();
                var nm = MultiplayerBootstrap.EnsureNetworkManager(ValidateClientApproval);
                MultiplayerBootstrap.SetConnectionPayload(nm, authRes.PlayerId, PublicQuickMatchPayloadToken);

                string queueKey = BuildQuickMatchQueueKey(cap);
                var sessionOpts = new SessionOptions
                {
                    Name = $"LUDORA_QM_{cap}P",
                    MaxPlayers = cap,
                    IsPrivate = false,
                    IsLocked = false,
                    SessionProperties = new Dictionary<string, SessionProperty>
                    {
                        [PropQueueKey] = new SessionProperty(queueKey, VisibilityPropertyOptions.Public, PropertyIndex.String1)
                    },
                    PlayerProperties = BuildPlayerProps(displayName, avatarIndex, tokenSkin, ready: true)
                }.WithRelayNetwork();

                var quickJoinOpts = new QuickJoinOptions
                {
                    Timeout = TimeSpan.FromSeconds(QuickJoinLookupTimeoutSeconds),
                    CreateSession = true,
                    Filters = new List<FilterOption>
                    {
                        new FilterOption(FilterField.StringIndex1, queueKey, FilterOperation.Equal),
                        new FilterOption(FilterField.AvailableSlots, "1", FilterOperation.GreaterOrEqual)
                    }
                };

                _session = await WithTimeoutAsync(
                    MultiplayerService.Instance.MatchmakeSessionAsync(quickJoinOpts, sessionOpts, ct),
                    SessionRequestTimeoutMs,
                    "Finding an online match timed out. Please check your internet connection.",
                    ct);

                IsPublicQuickMatch = true;
                _isShuttingDown = false;
                SubscribeSessionEvents(_session);

                if (_session.IsHost)
                {
                    _authority = MultiplayerBootstrap.SpawnAuthorityOnServer(nm);
                    if (_authority == null)
                    {
                        await LeaveRoomInternalAsync(silent: true);
                        return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Could not start online match host.");
                    }

                    _authority.BindClientIdentity(NetworkManager.ServerClientId, authRes.PlayerId);
                    BindServerTransportEvents(nm);
                    RebuildHostRoster(cap, matchStarted: false, activeMatchId: string.Empty);
                }
                else
                {
                    int waitedMs = 0;
                    while (NetworkLudoAuthorityBehaviour.ActiveInstance == null && waitedMs < 6000)
                    {
                        ct.ThrowIfCancellationRequested();
                        await Task.Delay(50, ct);
                        waitedMs += 50;
                    }

                    _authority = NetworkLudoAuthorityBehaviour.ActiveInstance;
                    if (_authority == null)
                    {
                        await LeaveRoomInternalAsync(silent: true);
                        return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Connected to public room, but host did not respond in time.");
                    }

                    BindClientAuthorityEvents(_authority);
                    SyncRosterFromSessionSnapshot();
                }

                return new RoomOperationResult(true, RoomJoinErrorKind.None, string.Empty, _session.Code);
            }
            catch (OperationCanceledException)
            {
                await LeaveRoomInternalAsync(silent: true);
                return new RoomOperationResult(false, RoomJoinErrorKind.None, "Matchmaking cancelled.");
            }
            catch (SessionException ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return ClassifySessionException(ex);
            }
            catch (Exception ex)
            {
                await LeaveRoomInternalAsync(silent: true);
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Unable to find online match: {ex.Message}");
            }
        }

        public async Task<RoomOperationResult> StartQuickMatchAsync(bool allowAiFill = false)
        {
            if (!IsHost || _session == null || _authority == null)
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomClosed, "Online host session is not active.");
            if (_isTransitioningMatchStart)
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Match start already in progress.");

            if (!CanStartQuickMatchNow(allowAiFill, out string gateReason))
                return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, gateReason);

            _isTransitioningMatchStart = true;
            try
            {
                await _session.RefreshAsync();
                RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
                if (!CanStartQuickMatchNow(allowAiFill, out string recheckReason))
                    return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, recheckReason);

                var host = _session.AsHost();
                host.IsLocked = true;
                await host.SavePropertiesAsync();

                RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
                if (!CanStartQuickMatchNow(allowAiFill, out string finalReason))
                {
                    host.IsLocked = false;
                    await host.SavePropertiesAsync();
                    return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, finalReason);
                }

                var participants = new List<(string PlayerId, string DisplayName, int AvatarIdx)>(_roster.Seats.Count);
                for (int i = 0; i < _roster.Seats.Count; i++)
                {
                    var s = _roster.Seats[i];
                    participants.Add((s.PlayerId, s.DisplayName, s.AvatarIndex));
                }

                int totalPlayers = allowAiFill ? Mathf.Clamp(_roster.Capacity, Math.Max(2, participants.Count), 4) : participants.Count;
                var cfg = new MatchSetupConfig
                {
                    Mode = GameMode.LocalMultiplayer,
                    PlayerCount = totalPlayers,
                    HumanColor = PlayerColor.Red,
                    FeeIndex = 0,
                    IsPractice = true
                };

                _authority.StartAuthoritativeMatch(cfg, participants, _roster, allowAiFill: allowAiFill);

                var nm = MultiplayerBootstrap.ActiveNetworkManager;
                if (nm != null && nm.IsServer)
                {
                    foreach (var cid in nm.ConnectedClientsIds)
                    {
                        if (cid == NetworkManager.ServerClientId) continue;
                        if (_authority.TryGetPlayerId(cid, out string pid))
                            _authority.IssueReconnectNonce(pid, cid, sendOverNetwork: true);
                    }
                }
                return new RoomOperationResult(true);
            }
            catch (Exception e)
            {
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Failed to start quick match: {e.Message}");
            }
            finally
            {
                _isTransitioningMatchStart = false;
            }
        }

        public async Task<RoomOperationResult> SetReadyAsync(bool ready)
        {
            if (_session == null || _session.CurrentPlayer == null)
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomClosed, "Not currently in a room.");
            if (_roster != null && _roster.MatchStarted)
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomClosed, "Match already started.");

            try
            {
                _session.CurrentPlayer.SetProperty(PropReady, new PlayerProperty(ready ? "1" : "0"));
                await _session.SaveCurrentPlayerDataAsync();
                if (IsHost)
                    RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
                else
                    SyncRosterFromSessionSnapshot();

                return new RoomOperationResult(true);
            }
            catch (Exception e)
            {
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Unable to update ready status: {e.Message}");
            }
        }

        public async Task<RoomOperationResult> StartOnlineMatchAsync()
        {
            if (!IsHost || _session == null || _authority == null)
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomClosed, "Host session is not active.");
            if (_isTransitioningMatchStart)
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, "Match start already in progress.");

            if (!CanHostStartMatch(out string gateReason))
                return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, gateReason);

            _isTransitioningMatchStart = true;
            try
            {
                // Refresh from UGS and lock room so nobody joins or drops unseen during start transition
                await _session.RefreshAsync();
                RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
                if (!CanHostStartMatch(out string recheckReason))
                    return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, recheckReason);

                var host = _session.AsHost();
                host.IsLocked = true;
                await host.SavePropertiesAsync();

                // Final safety check right before locking seats into LudoEngine
                RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
                if (!CanHostStartMatch(out string finalReason))
                {
                    host.IsLocked = false;
                    await host.SavePropertiesAsync();
                    return new RoomOperationResult(false, RoomJoinErrorKind.NotEnoughReadyPlayers, finalReason);
                }

                var participants = new List<(string PlayerId, string DisplayName, int AvatarIdx)>(_roster.Seats.Count);
                for (int i = 0; i < _roster.Seats.Count; i++)
                {
                    var s = _roster.Seats[i];
                    participants.Add((s.PlayerId, s.DisplayName, s.AvatarIndex));
                }

                var cfg = new MatchSetupConfig
                {
                    Mode = GameMode.LocalMultiplayer,
                    PlayerCount = participants.Count,
                    HumanColor = PlayerColor.Red,
                    FeeIndex = 0,
                    IsPractice = true
                };

                _authority.StartAuthoritativeMatch(cfg, participants, _roster);

                // Issue cryptographic per-seat reconnect nonces to every connected remote client once match locks (MP-010)
                var nm = MultiplayerBootstrap.ActiveNetworkManager;
                if (nm != null && nm.IsServer)
                {
                    foreach (var cid in nm.ConnectedClientsIds)
                    {
                        if (cid == NetworkManager.ServerClientId) continue;
                        if (_authority.TryGetPlayerId(cid, out string pid))
                            _authority.IssueReconnectNonce(pid, cid, sendOverNetwork: true);
                    }
                }
                return new RoomOperationResult(true);
            }
            catch (Exception e)
            {
                return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Failed to start online match: {e.Message}");
            }
            finally
            {
                _isTransitioningMatchStart = false;
            }
        }

        public async Task<bool> TryReconnectSessionAsync()
        {
            if (_session == null) return false;
            try
            {
                var nm = MultiplayerBootstrap.ActiveNetworkManager;
                if (nm != null)
                    MultiplayerBootstrap.SetConnectionPayload(nm, _auth.PlayerId, RoomCode, _localReconnectNonce);

                await _session.ReconnectAsync();
                return await RefreshAuthorityAfterReconnectAsync(6000);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[LudoVibe.Online] Session ReconnectAsync failed: {e.Message}");
                return false;
            }
        }

        public async Task<bool> RefreshAuthorityAfterReconnectAsync(int timeoutMs = 6000)
        {
            var nm = MultiplayerBootstrap.ActiveNetworkManager;
            int waitedMs = 0;
            NetworkLudoAuthorityBehaviour fresh = null;
            while (waitedMs < timeoutMs)
            {
                fresh = NetworkLudoAuthorityBehaviour.FindFor(nm) ?? NetworkLudoAuthorityBehaviour.ActiveInstance;
                if (fresh != null && fresh.IsSpawned)
                    break;
                await Task.Delay(50);
                waitedMs += 50;
            }

            if (fresh == null || !fresh.IsSpawned)
                return false;

            if (_authority != null && _authority != fresh)
                UnbindClientAuthorityEvents(_authority);

            _authority = fresh;
            BindClientAuthorityEvents(_authority);
            return true;
        }

        public Task LeaveRoomAsync() => LeaveRoomInternalAsync(silent: false);

        private async Task LeaveRoomInternalAsync(bool silent)
        {
            if (_isShuttingDown) return;
            _isShuttingDown = true;
            try
            {
                var nm = MultiplayerBootstrap.ActiveNetworkManager;
                UnbindServerTransportEvents(nm);
                if (_authority != null)
                    UnbindClientAuthorityEvents(_authority);

                if (_session != null)
                {
                    UnsubscribeSessionEvents(_session);
                    if (_session.IsHost && _authority != null && _authority.IsSpawned && _roster != null && _roster.MatchStarted)
                        _authority.AbortMatchFromServer("Host ended the room.");

                    try
                    {
                        if (_session.IsHost) await _session.AsHost().DeleteAsync();
                        else await _session.LeaveAsync();
                    }
                    catch { /* Best-effort leave on network drop */ }
                    _session = null;
                }

                _authority = null;
                IsPublicQuickMatch = false;
                _localReconnectNonce = string.Empty;
                _roster = new OnlineLobbyRosterPayload();
                MultiplayerBootstrap.ShutdownNetwork();
                if (!silent) OnSessionClosed?.Invoke("Left the room.");
            }
            finally
            {
                _isShuttingDown = false;
            }
        }

        private bool ValidateClientApproval(byte[] payload, ulong clientNetworkId)
        {
            if (clientNetworkId == NetworkManager.ServerClientId)
                return true;

            if (!MultiplayerBootstrap.TryParseConnectionPayload(payload, out _, out string playerId, out string roomCode, out string reconnectNonce))
                return false;
            if (_session == null)
                return false;
            bool matchStarted = _roster != null && _roster.MatchStarted;
            if (!IsClientRoomCodeAuthorized(roomCode, _session.Code, _session.IsPrivate, matchStarted))
                return false;
            // Reject hijacking an already actively connected player identity
            if (_authority != null && _authority.IsPlayerActivelyConnected(playerId, clientNetworkId))
                return false;

            if (_roster != null && _roster.MatchStarted)
            {
                // Allow ONLY original seated human players to reconnect during an active match
                bool seated = _roster.Seats.Exists(s => s.PlayerId == playerId);
                if (!seated) return false;

                // Enforce cryptographic single-use reconnect nonce if issued for this seat (MP-010 / SEC-004)
                if (_authority != null && _authority.HasIssuedReconnectNonce(playerId) &&
                    !_authority.ValidateAndConsumeReconnectNonce(playerId, reconnectNonce))
                {
                    Debug.LogWarning($"[LudoVibe.Online] Rejected active-match reconnect for {playerId}: missing/replayed reconnect nonce.");
                    return false;
                }
            }
            else
            {
                bool knownMember = _session.HasPlayer(playerId);
                int maxPlayers = _session.MaxPlayers > 0 ? _session.MaxPlayers : 4;
                int observedCount = Math.Max(
                    _session.Players != null ? _session.Players.Count : 0,
                    _authority != null ? _authority.ActiveConnectedCount : 0);
                if (!knownMember && observedCount >= maxPlayers)
                    return false;
            }

            // Bind identity only during connection approval; NEVER invoke RPCs before NGO finishes connecting.
            // Single reconnect sync is issued in OnServerNgoClientConnected once the client is live.
            _authority?.BindClientIdentity(clientNetworkId, playerId);
            return true;
        }

        private void BindServerTransportEvents(NetworkManager nm)
        {
            if (nm == null) return;
            nm.OnClientConnectedCallback -= OnServerNgoClientConnected;
            nm.OnClientConnectedCallback += OnServerNgoClientConnected;
            nm.OnClientDisconnectCallback -= OnServerNgoClientDisconnected;
            nm.OnClientDisconnectCallback += OnServerNgoClientDisconnected;
        }

        private void UnbindServerTransportEvents(NetworkManager nm)
        {
            if (nm == null) return;
            nm.OnClientConnectedCallback -= OnServerNgoClientConnected;
            nm.OnClientDisconnectCallback -= OnServerNgoClientDisconnected;
        }

        private void OnServerNgoClientConnected(ulong clientId)
        {
            if (!IsHost || _authority == null) return;
            if (_roster != null && _roster.MatchStarted)
            {
                if (_authority.TryGetPlayerId(clientId, out string pid))
                {
                    _authority.NotifyClientReconnectedOnServer(clientId, pid);
                    // Rotate fresh cryptographic reconnect nonce after successful reconnect (MP-010)
                    if (clientId != NetworkManager.ServerClientId)
                        _authority.IssueReconnectNonce(pid, clientId, sendOverNetwork: true);
                }
            }
            else
            {
                RebuildHostRoster(_session != null ? _session.MaxPlayers : 4, matchStarted: false, activeMatchId: string.Empty);
                _authority.SendDirectRoster(clientId, _roster);
                if (clientId != NetworkManager.ServerClientId && _authority.TryGetPlayerId(clientId, out string pid))
                    _authority.IssueReconnectNonce(pid, clientId, sendOverNetwork: true);
            }
        }

        private void OnServerNgoClientDisconnected(ulong clientId)
        {
            if (!IsHost || _authority == null) return;
            if (_roster != null && _roster.MatchStarted)
            {
                _authority.NotifyClientDisconnectedOnServer(clientId);
                if (_authority.TryGetPlayerId(clientId, out string pid))
                {
                    var seat = _roster.Seats.Find(s => s.PlayerId == pid);
                    if (seat != null) seat.IsConnected = false;
                    OnRosterUpdated?.Invoke(_roster);
                }
            }
            else if (_session != null)
            {
                RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
            }
        }

        private void BindClientAuthorityEvents(NetworkLudoAuthorityBehaviour authBeh)
        {
            if (authBeh == null) return;
            authBeh.OnClientRosterReceived -= HandleAuthorityRosterReceived;
            authBeh.OnClientRosterReceived += HandleAuthorityRosterReceived;
            authBeh.OnClientReconnectTokenReceived -= HandleAuthorityReconnectTokenReceived;
            authBeh.OnClientReconnectTokenReceived += HandleAuthorityReconnectTokenReceived;
            if (authBeh.LatestRoster != null)
                HandleAuthorityRosterReceived(authBeh.LatestRoster);
            if (!string.IsNullOrEmpty(authBeh.LatestReconnectToken))
                HandleAuthorityReconnectTokenReceived(authBeh.LatestReconnectToken);
        }

        private void UnbindClientAuthorityEvents(NetworkLudoAuthorityBehaviour authBeh)
        {
            if (authBeh == null) return;
            authBeh.OnClientRosterReceived -= HandleAuthorityRosterReceived;
            authBeh.OnClientReconnectTokenReceived -= HandleAuthorityReconnectTokenReceived;
        }

        private void HandleAuthorityReconnectTokenReceived(string nonce)
        {
            if (!string.IsNullOrEmpty(nonce))
                _localReconnectNonce = nonce;
        }

        private void HandleAuthorityRosterReceived(OnlineLobbyRosterPayload roster)
        {
            if (roster == null) return;
            _roster = roster;
            IsPublicQuickMatch = roster.IsPublicQuickMatch;
            OnRosterUpdated?.Invoke(_roster);
        }

        public static List<OnlineSeatRosterEntry> BuildDeterministicRosterSeats(
            IReadOnlyList<OnlineSeatRosterEntry> unsorted,
            string hostPlayerId,
            int roomCapacity,
            bool matchStarted)
        {
            var result = new List<OnlineSeatRosterEntry>(4);
            if (unsorted == null || unsorted.Count == 0) return result;

            for (int i = 0; i < unsorted.Count; i++)
            {
                var src = unsorted[i];
                if (src == null || string.IsNullOrEmpty(src.PlayerId)) continue;
                result.Add(new OnlineSeatRosterEntry
                {
                    PlayerId = src.PlayerId,
                    DisplayName = OnlineProtocolVersion.SanitizeDisplayName(src.DisplayName),
                    AvatarIndex = src.AvatarIndex,
                    TokenSkinId = string.IsNullOrEmpty(src.TokenSkinId) ? "pin" : src.TokenSkinId,
                    IsHost = src.IsHost || (!string.IsNullOrEmpty(hostPlayerId) && src.PlayerId == hostPlayerId),
                    IsReady = src.IsReady,
                    IsConnected = src.IsConnected,
                    ReplacedByBot = src.ReplacedByBot
                });
            }

            // Deterministic ordering: Host always Seat 0, then remaining players by PlayerId (MP-009)
            result.Sort((a, b) =>
            {
                if (a.IsHost != b.IsHost) return a.IsHost ? -1 : 1;
                return string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });

            if (result.Count > 4)
                result.RemoveRange(4, result.Count - 4);

            // In pre-match lobby, use roomCapacity colors so partial 4P rooms never duplicate Yellow across seats (MP-009).
            // Once match starts, use actual participant count matching LudoEngine seat colors.
            int colorBasis = matchStarted ? Mathf.Clamp(result.Count, 2, 4) : Mathf.Clamp(roomCapacity, 2, 4);
            PlayerColor[] assignedOrder = GetSeatColors(colorBasis);
            for (int i = 0; i < result.Count; i++)
                result[i].Color = i < assignedOrder.Length ? assignedOrder[i] : PlayerColor.Red;

            return result;
        }

        private void RebuildHostRoster(int capacity, bool matchStarted, string activeMatchId)
        {
            if (_session == null) return;
            var rawSeats = new List<OnlineSeatRosterEntry>(4);
            var players = _session.Players;

            for (int i = 0; i < players.Count && i < 4; i++)
            {
                var p = players[i];
                string disp = OnlineProtocolVersion.SanitizeDisplayName(GetProp(p, PropName, $"PLAYER {i + 1}"));
                int av = int.TryParse(GetProp(p, PropAvatar, "0"), out int parsedAv) ? parsedAv : 0;
                string skin = GetProp(p, PropSkin, "pin");
                bool isReady = GetProp(p, PropReady, "0") == "1";

                bool isConnected = true;
                if (matchStarted && _roster != null)
                {
                    var prev = _roster.Seats.Find(s => s.PlayerId == p.Id);
                    if (prev != null) isConnected = prev.IsConnected;
                }

                rawSeats.Add(new OnlineSeatRosterEntry
                {
                    PlayerId = p.Id,
                    DisplayName = disp,
                    AvatarIndex = av,
                    TokenSkinId = skin,
                    IsHost = p.Id == _session.Host,
                    IsReady = isReady,
                    IsConnected = isConnected,
                    ReplacedByBot = false
                });
            }

            int clampedCap = Mathf.Clamp(capacity, 2, 4);
            var seats = BuildDeterministicRosterSeats(rawSeats, _session.Host, clampedCap, matchStarted);

            _roster = new OnlineLobbyRosterPayload
            {
                RoomCode = _session.Code ?? string.Empty,
                Capacity = clampedCap,
                IsPublicQuickMatch = IsPublicQuickMatch,
                MatchStarted = matchStarted,
                ActiveMatchId = activeMatchId ?? string.Empty,
                Seats = seats
            };

            if (IsHost && _authority != null && _authority.IsSpawned)
                _authority.PublishRoster(_roster);

            OnRosterUpdated?.Invoke(_roster);
        }

        private void SyncRosterFromSessionSnapshot()
        {
            if (_session == null) return;
            if (_authority != null && _authority.LatestRoster != null && _authority.LatestRoster.MatchStarted)
            {
                _roster = _authority.LatestRoster;
                OnRosterUpdated?.Invoke(_roster);
                return;
            }
            RebuildHostRoster(_session.MaxPlayers, matchStarted: false, activeMatchId: string.Empty);
        }

        private void SubscribeSessionEvents(ISession s)
        {
            s.Changed += HandleSessionChanged;
            s.PlayerJoined += HandlePlayerChanged;
            s.PlayerHasLeft += HandlePlayerChanged;
            s.PlayerPropertiesChanged += HandleSessionChanged;
            s.Deleted += HandleSessionDeleted;
            s.RemovedFromSession += HandleRemovedFromSession;
            s.SessionHostChanged += HandleHostChanged;
        }

        private void UnsubscribeSessionEvents(ISession s)
        {
            s.Changed -= HandleSessionChanged;
            s.PlayerJoined -= HandlePlayerChanged;
            s.PlayerHasLeft -= HandlePlayerChanged;
            s.PlayerPropertiesChanged -= HandleSessionChanged;
            s.Deleted -= HandleSessionDeleted;
            s.RemovedFromSession -= HandleRemovedFromSession;
            s.SessionHostChanged -= HandleHostChanged;
        }

        private void HandleSessionChanged()
        {
            if (_isShuttingDown || _session == null) return;
            if (IsHost)
                RebuildHostRoster(_session.MaxPlayers, _roster != null && _roster.MatchStarted, _roster?.ActiveMatchId);
            else
                SyncRosterFromSessionSnapshot();
        }

        private void HandlePlayerChanged(string playerId) => HandleSessionChanged();

        private void HandleSessionDeleted()
        {
            if (_isShuttingDown) return;
            OnSessionClosed?.Invoke("The room was closed by the host.");
        }

        private void HandleRemovedFromSession()
        {
            if (_isShuttingDown) return;
            OnSessionClosed?.Invoke("You were disconnected from the room.");
        }

        private void HandleHostChanged(string newHostId)
        {
            // Host migration is intentionally disabled in v1 — abort safely if host left during match
            if (_isShuttingDown) return;
            OnSessionConnectionLost?.Invoke("Original host disconnected. Host migration is not enabled in this release.");
        }

        public static PlayerColor[] GetSeatColors(int playerCount)
        {
            if (playerCount <= 2) return new[] { PlayerColor.Red, PlayerColor.Yellow };
            if (playerCount == 3) return new[] { PlayerColor.Red, PlayerColor.Green, PlayerColor.Yellow };
            return new[] { PlayerColor.Red, PlayerColor.Green, PlayerColor.Yellow, PlayerColor.Blue };
        }

        private static Dictionary<string, PlayerProperty> BuildPlayerProps(string displayName, int avatarIdx, string skin, bool ready)
        {
            return new Dictionary<string, PlayerProperty>
            {
                [PropName]   = new PlayerProperty(OnlineProtocolVersion.SanitizeDisplayName(displayName)),
                [PropAvatar] = new PlayerProperty(avatarIdx.ToString()),
                [PropSkin]   = new PlayerProperty(string.IsNullOrEmpty(skin) ? "pin" : skin),
                [PropReady]  = new PlayerProperty(ready ? "1" : "0")
            };
        }

        private static string GetProp(IReadOnlyPlayer player, string key, string fallback)
        {
            if (player?.Properties != null && player.Properties.TryGetValue(key, out var prop) && !string.IsNullOrEmpty(prop?.Value))
                return prop.Value;
            return fallback;
        }

        private static RoomOperationResult ClassifySessionException(SessionException ex)
        {
            string msg = ex.Message ?? string.Empty;
            string lower = msg.ToLowerInvariant();

            if (ex.Error == SessionError.SessionNotFound || ex.Error == SessionError.InvalidSessionIdentifier || lower.Contains("not found") || lower.Contains("invalid code"))
                return new RoomOperationResult(false, RoomJoinErrorKind.InvalidCode, "Room code not found or expired.");
            if (lower.Contains("full") || lower.Contains("max player"))
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomFull, "This room is already full.");
            if (ex.Error == SessionError.SessionDeleted || lower.Contains("locked") || lower.Contains("closed"))
                return new RoomOperationResult(false, RoomJoinErrorKind.RoomClosed, "This room is closed or match already started.");
            if (ex.Error == SessionError.NotAuthorized)
                return new RoomOperationResult(false, RoomJoinErrorKind.AuthFailed, "Authentication failed. Please retry.");
            return new RoomOperationResult(false, RoomJoinErrorKind.ConnectionError, $"Connection error ({ex.Error}): {msg}");
        }
    }
}
