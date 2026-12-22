using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Netcode;
using UnityEngine;

namespace LudoVibe
{
    /// <summary>
    /// Host-authoritative NGO NetworkBehaviour hosting AuthoritativeLudoSession and routing validated
    /// RPC traffic between connected clients and the single authoritative LudoEngine.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class NetworkLudoAuthorityBehaviour : NetworkBehaviour
    {
        public const float HeartbeatIntervalSeconds = 3.5f;

        public static NetworkLudoAuthorityBehaviour ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => ActiveInstance = null;

        public static NetworkLudoAuthorityBehaviour FindFor(NetworkManager nm)
        {
            if (nm == null || nm.SpawnManager == null) return null;
            var list = nm.SpawnManager.SpawnedObjectsList;
            if (list == null) return null;
            foreach (var netObj in list)
            {
                if (netObj != null && netObj.IsSpawned && netObj.TryGetComponent<NetworkLudoAuthorityBehaviour>(out var auth))
                    return auth;
            }
            return null;
        }

        private readonly Dictionary<ulong, string> _clientToPlayer = new Dictionary<ulong, string>();
        private readonly Dictionary<string, ulong> _playerToClient = new Dictionary<string, ulong>();
        private readonly HashSet<ulong> _activeClientIds = new HashSet<ulong>();
        private readonly Dictionary<string, string> _seatReconnectNonces = new Dictionary<string, string>();
        private readonly Dictionary<ulong, ClientRpcRateWindow> _clientRateWindows = new Dictionary<ulong, ClientRpcRateWindow>();

        private sealed class ClientRpcRateWindow
        {
            public readonly Queue<double> AllTimestamps = new Queue<double>(16);
            public readonly Queue<double> CommandTimestamps = new Queue<double>(10);
            public double LastSnapshotRequestTime = -100d;
            public double LastEmojiTime = -100d;
        }

        public const int MaxCommandsPerWindow = 8;
        public const int MaxTotalRpcsPerWindow = 14;
        public const double RpcWindowSeconds = 2.0d;
        public const double MinSnapshotRequestIntervalSeconds = 2.0d;
        public const double MinEmojiIntervalSeconds = 1.5d;

        private AuthoritativeLudoSession _session;
        private OnlineLobbyRosterPayload _latestRoster;
        private float _heartbeatElapsed;

        public AuthoritativeLudoSession ServerSession => _session;
        public OnlineLobbyRosterPayload LatestRoster => _latestRoster;
        public string LatestReconnectToken { get; private set; } = string.Empty;
        public int ActiveConnectedCount => _activeClientIds.Count;

        public event Action<AuthoritativePacket> OnClientPacketReceived;
        public event Action<OnlineLobbyRosterPayload> OnClientRosterReceived;
        public event Action<PlayerColor, int> OnClientEmojiReceived;
        public event Action OnClientPingReceived;
        public event Action<string> OnClientReconnectTokenReceived;
        public event Action<ulong, string> OnServerClientDisconnected;

        public override void OnNetworkSpawn()
        {
            ActiveInstance = this;
            if (IsServer)
            {
                if (_session == null) _session = new AuthoritativeLudoSession();
                _session.OnBroadcast -= HandleSessionBroadcast;
                _session.OnBroadcast += HandleSessionBroadcast;
                _session.OnSendToPlayer -= HandleSessionDirect;
                _session.OnSendToPlayer += HandleSessionDirect;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_session != null)
            {
                _session.OnBroadcast -= HandleSessionBroadcast;
                _session.OnSendToPlayer -= HandleSessionDirect;
            }
            _activeClientIds.Clear();
            _seatReconnectNonces.Clear();
            _clientRateWindows.Clear();
            LatestReconnectToken = string.Empty;
            _heartbeatElapsed = 0f;
            if (ActiveInstance == this) ActiveInstance = null;
        }

        private void Update()
        {
            if (IsSpawned && IsServer && _session != null && _session.Engine.IsActive)
            {
                float dt = Time.unscaledDeltaTime;
                _session.TickServer(dt);
                _heartbeatElapsed += dt;
                if (_heartbeatElapsed >= HeartbeatIntervalSeconds)
                {
                    _heartbeatElapsed = 0f;
                    BroadcastHeartbeatNow();
                }
            }
        }

        public void BroadcastHeartbeatNow()
        {
            if (!IsSpawned || !IsServer || _session == null) return;
            string pingWire = OnlineProtocolVersion.SerializePing(_session.Engine.MatchId, _session.CurrentSequence);
            if (!string.IsNullOrEmpty(pingWire))
                BroadcastWireClientRpc(pingWire);
        }

        public void BindClientIdentity(ulong ngoClientId, string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return;
            _clientToPlayer[ngoClientId] = playerId;
            _playerToClient[playerId] = ngoClientId;
            _activeClientIds.Add(ngoClientId);
        }

        public bool IsPlayerActivelyConnected(string playerId, ulong excludingClientId = ulong.MaxValue)
        {
            if (string.IsNullOrEmpty(playerId)) return false;
            if (!_playerToClient.TryGetValue(playerId, out ulong existingClientId)) return false;
            if (existingClientId == excludingClientId) return false;
            return _activeClientIds.Contains(existingClientId);
        }

        public string IssueReconnectNonce(string playerId, ulong clientId, bool sendOverNetwork = true)
        {
            if (string.IsNullOrEmpty(playerId)) return string.Empty;
            byte[] bytes = new byte[16];
            RandomNumberGenerator.Fill(bytes);
            string nonce = BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();
            _seatReconnectNonces[playerId] = nonce;

            if (sendOverNetwork && IsSpawned && IsServer)
            {
                string wire = OnlineProtocolVersion.SerializeReconnectToken(_session != null ? _session.Engine.MatchId : string.Empty, nonce);
                if (!string.IsNullOrEmpty(wire))
                    SendDirectWireClientRpc(wire, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            }
            return nonce;
        }

        public bool HasIssuedReconnectNonce(string playerId)
            => !string.IsNullOrEmpty(playerId) && _seatReconnectNonces.ContainsKey(playerId);

        public bool ValidateAndConsumeReconnectNonce(string playerId, string presentedNonce)
        {
            if (string.IsNullOrEmpty(playerId) || string.IsNullOrEmpty(presentedNonce)) return false;
            if (!_seatReconnectNonces.TryGetValue(playerId, out string expected) || string.IsNullOrEmpty(expected))
                return false;
            if (!FixedTimeEquals(expected, presentedNonce))
                return false;

            // Single-use replay protection: consume immediately; fresh rotated nonce is issued once connected
            _seatReconnectNonces.Remove(playerId);
            return true;
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        public bool CheckClientRateLimit(ulong clientId, OnlineWireKind kind, double nowSeconds)
        {
            if (!_clientRateWindows.TryGetValue(clientId, out var win))
                _clientRateWindows[clientId] = win = new ClientRpcRateWindow();

            double cutoff = nowSeconds - RpcWindowSeconds;
            while (win.AllTimestamps.Count > 0 && win.AllTimestamps.Peek() < cutoff)
                win.AllTimestamps.Dequeue();
            while (win.CommandTimestamps.Count > 0 && win.CommandTimestamps.Peek() < cutoff)
                win.CommandTimestamps.Dequeue();

            if (win.AllTimestamps.Count >= MaxTotalRpcsPerWindow)
                return false;

            if (kind == OnlineWireKind.Command)
            {
                if (win.CommandTimestamps.Count >= MaxCommandsPerWindow)
                    return false;
                win.CommandTimestamps.Enqueue(nowSeconds);
            }
            else if (kind == OnlineWireKind.RequestSnapshot)
            {
                if (nowSeconds - win.LastSnapshotRequestTime < MinSnapshotRequestIntervalSeconds)
                    return false;
                win.LastSnapshotRequestTime = nowSeconds;
            }
            else if (kind == OnlineWireKind.EmojiReaction)
            {
                if (nowSeconds - win.LastEmojiTime < MinEmojiIntervalSeconds)
                    return false;
                win.LastEmojiTime = nowSeconds;
            }

            win.AllTimestamps.Enqueue(nowSeconds);
            return true;
        }

        public bool TryGetPlayerId(ulong ngoClientId, out string playerId)
            => _clientToPlayer.TryGetValue(ngoClientId, out playerId);

        public void NotifyClientDisconnectedOnServer(ulong ngoClientId)
        {
            if (!IsServer) return;
            _activeClientIds.Remove(ngoClientId);
            if (_clientToPlayer.TryGetValue(ngoClientId, out string playerId))
            {
                _session?.HandlePlayerDisconnect(playerId);
                OnServerClientDisconnected?.Invoke(ngoClientId, playerId);
            }
        }

        public void NotifyClientReconnectedOnServer(ulong ngoClientId, string playerId)
        {
            if (!IsServer || string.IsNullOrEmpty(playerId)) return;
            BindClientIdentity(ngoClientId, playerId);
            _session?.HandlePlayerReconnect(playerId);
            if (_latestRoster != null)
                SendDirectRoster(ngoClientId, _latestRoster);
        }

        public void StartAuthoritativeMatch(
            MatchSetupConfig cfg,
            List<(string PlayerId, string DisplayName, int AvatarIdx)> participants,
            OnlineLobbyRosterPayload roster,
            LudoRuleSet ruleSet = null,
            string matchId = null,
            int? deterministicSeed = null,
            bool allowAiFill = false)
        {
            if (!IsServer) return;
            if (_session == null) _session = new AuthoritativeLudoSession();

            _session.OnBroadcast -= HandleSessionBroadcast;
            _session.OnBroadcast += HandleSessionBroadcast;
            _session.OnSendToPlayer -= HandleSessionDirect;
            _session.OnSendToPlayer += HandleSessionDirect;

            string resolvedMatchId = string.IsNullOrEmpty(matchId) ? Guid.NewGuid().ToString("N") : matchId;

            Dictionary<string, string> tokenSkins = null;
            if (roster != null)
            {
                roster.MatchStarted = true;
                roster.ActiveMatchId = resolvedMatchId;
                int seatBasis = allowAiFill
                    ? Mathf.Clamp(cfg != null ? cfg.PlayerCount : roster.Capacity, 2, 4)
                    : (participants != null ? participants.Count : roster.Seats.Count);
                var expectedColors = MultiplayerSessionService.GetSeatColors(seatBasis);
                tokenSkins = new Dictionary<string, string>(roster.Seats.Count);
                for (int i = 0; i < roster.Seats.Count; i++)
                {
                    var seat = roster.Seats[i];
                    int pIdx = participants != null ? participants.FindIndex(p => p.PlayerId == seat.PlayerId) : i;
                    int colorIdx = pIdx >= 0 ? pIdx : i;
                    if (colorIdx < expectedColors.Length)
                        seat.Color = expectedColors[colorIdx];
                    if (!string.IsNullOrEmpty(seat.PlayerId) && !string.IsNullOrEmpty(seat.TokenSkinId))
                        tokenSkins[seat.PlayerId] = seat.TokenSkinId;
                }
                PublishRoster(roster);
            }

            _heartbeatElapsed = 0f;
            _session.CreateSession(cfg, participants, ruleSet, resolvedMatchId, deterministicSeed, allowAiFill: allowAiFill, tokenSkinsByPlayer: tokenSkins);

            if (roster != null)
            {
                for (int i = 0; i < roster.Seats.Count; i++)
                {
                    if (_session.TryGetSeatColor(roster.Seats[i].PlayerId, out var c))
                        roster.Seats[i].Color = c;
                }
                _latestRoster = roster;
            }
        }

        public void PublishRoster(OnlineLobbyRosterPayload roster)
        {
            if (!IsServer || roster == null) return;
            _latestRoster = roster;
            string wire = OnlineProtocolVersion.SerializeRoster(roster);
            BroadcastWireClientRpc(wire);
        }

        public void SendDirectRoster(ulong clientId, OnlineLobbyRosterPayload roster)
        {
            if (!IsServer || roster == null) return;
            string wire = OnlineProtocolVersion.SerializeRoster(roster);
            SendDirectWireClientRpc(wire, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        public void AbortMatchFromServer(string reason)
        {
            if (!IsServer || _session == null) return;
            _session.AbortMatch(reason);
        }

        public void SendClientCommandWire(string wireJson)
        {
            if (!IsSpawned) return;
            SubmitWireServerRpc(wireJson);
        }

        public void RequestSnapshotWire(string matchId)
        {
            if (!IsSpawned) return;
            string wire = OnlineProtocolVersion.SerializeSnapshotRequest(matchId);
            SubmitWireServerRpc(wire);
        }

        public void SendEmojiWire(string matchId, PlayerColor color, int emojiIndex)
        {
            if (!IsSpawned) return;
            string wire = OnlineProtocolVersion.SerializeEmoji(matchId, color, emojiIndex);
            SubmitWireServerRpc(wire);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitWireServerRpc(string wireJson, RpcParams rpcParams = default)
        {
            if (!IsServer) return;
            ulong senderClientId = rpcParams.Receive.SenderClientId;

            if (!_clientToPlayer.TryGetValue(senderClientId, out string senderPlayerId) || string.IsNullOrEmpty(senderPlayerId))
            {
                Debug.LogWarning($"[LudoVibe.Online] Rejected command from unauthenticated NGO ClientId={senderClientId}.");
                return;
            }

            if (!OnlineProtocolVersion.ValidateAndDeserialize(wireJson, out var msg, out string err))
            {
                Debug.LogWarning($"[LudoVibe.Online] Rejected malformed wire from {senderPlayerId}: {err}");
                return;
            }

            // Enforce per-client sliding-window RPC flood protection (MP-010 / SEC-001)
            if (senderClientId != NetworkManager.ServerClientId &&
                !CheckClientRateLimit(senderClientId, msg.Kind, Time.realtimeSinceStartupAsDouble))
            {
                Debug.LogWarning($"[LudoVibe.Online] Rate-limited {msg.Kind} RPC from {senderPlayerId} (ClientId={senderClientId}).");
                return;
            }

            if (msg.Kind == OnlineWireKind.Command)
            {
                var cmd = OnlineProtocolVersion.ExtractCommand(msg);
                _session?.HandleClientCommand(senderPlayerId, cmd);
            }
            else if (msg.Kind == OnlineWireKind.RequestSnapshot)
            {
                if (_session != null)
                {
                    if (_session.IsSeatDisconnectedOrBot(senderPlayerId))
                        _session.HandlePlayerReconnect(senderPlayerId);
                    else if (_session.TryGetSeatColor(senderPlayerId, out _))
                        _session.SendSnapshotToPlayer(senderPlayerId);
                }
            }
            else if (msg.Kind == OnlineWireKind.EmojiReaction)
            {
                if (_session != null &&
                    msg.EmojiIndex >= 0 && msg.EmojiIndex <= OnlineProtocolVersion.MaxEmojiIndex &&
                    _session.TryGetSeatColor(senderPlayerId, out var ownedColor))
                {
                    string safeEmoji = OnlineProtocolVersion.SerializeEmoji(_session.Engine.MatchId, ownedColor, msg.EmojiIndex);
                    BroadcastWireClientRpc(safeEmoji);
                }
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        private void BroadcastWireClientRpc(string wireJson)
        {
            ProcessInboundClientWire(wireJson);
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void SendDirectWireClientRpc(string wireJson, RpcParams rpcParams = default)
        {
            ProcessInboundClientWire(wireJson);
        }

        private void ProcessInboundClientWire(string wireJson)
        {
            if (!OnlineProtocolVersion.ValidateAndDeserialize(wireJson, out var msg, out string err))
            {
                Debug.LogWarning($"[LudoVibe.Online] Dropped invalid server wire payload: {err}");
                return;
            }

            if (msg.Kind == OnlineWireKind.AuthoritativePacket)
            {
                if (OnlineProtocolVersion.TryBuildPacketFromWire(msg, out var pkt, out string pktErr))
                    OnClientPacketReceived?.Invoke(pkt);
                else
                    Debug.LogWarning($"[LudoVibe.Online] Dropped invalid packet: {pktErr}");
            }
            else if (msg.Kind == OnlineWireKind.LobbyRoster)
            {
                try
                {
                    var roster = JsonUtility.FromJson<OnlineLobbyRosterPayload>(msg.RosterJson);
                    if (roster != null)
                    {
                        _latestRoster = roster;
                        OnClientRosterReceived?.Invoke(roster);
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"[LudoVibe.Online] Failed to parse lobby roster: {e.Message}");
                }
            }
            else if (msg.Kind == OnlineWireKind.EmojiReaction)
            {
                if (msg.EmojiIndex >= 0 && msg.EmojiIndex <= OnlineProtocolVersion.MaxEmojiIndex)
                    OnClientEmojiReceived?.Invoke((PlayerColor)msg.ActorColor, msg.EmojiIndex);
            }
            else if (msg.Kind == OnlineWireKind.Ping)
            {
                OnClientPingReceived?.Invoke();
            }
            else if (msg.Kind == OnlineWireKind.ReconnectToken)
            {
                if (!string.IsNullOrEmpty(msg.ReconnectToken))
                {
                    LatestReconnectToken = msg.ReconnectToken;
                    OnClientReconnectTokenReceived?.Invoke(msg.ReconnectToken);
                }
            }
        }

        private void HandleSessionBroadcast(AuthoritativePacket pkt)
        {
            if (!IsServer || !IsSpawned || pkt == null) return;
            string wire = OnlineProtocolVersion.SerializePacket(pkt);
            if (!string.IsNullOrEmpty(wire))
                BroadcastWireClientRpc(wire);
        }

        private void HandleSessionDirect(string targetPlayerId, AuthoritativePacket pkt)
        {
            if (!IsServer || !IsSpawned || pkt == null || string.IsNullOrEmpty(targetPlayerId)) return;
            if (!_playerToClient.TryGetValue(targetPlayerId, out ulong clientId)) return;

            string wire = OnlineProtocolVersion.SerializePacket(pkt);
            if (!string.IsNullOrEmpty(wire))
                SendDirectWireClientRpc(wire, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }
    }
}
