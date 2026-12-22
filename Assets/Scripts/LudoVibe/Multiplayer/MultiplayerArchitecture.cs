using System;
using System.Collections.Generic;
using UnityEngine;

namespace LudoVibe
{
    public enum MatchConnectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Connected = 2,
        SyncingSnapshot = 3,
        InMatch = 4,
        Reconnecting = 5,
        Abandoned = 6
    }

    public enum AuthoritativePacketType
    {
        SnapshotSync = 0,
        RollApplied = 1,
        MoveApplied = 2,
        CommandRejected = 3,
        PlayerDisconnected = 4,
        PlayerReconnected = 5,
        MatchSettled = 6,
        SeatControlChanged = 7,
        MatchAborted = 8
    }

    public sealed class AuthoritativePacket
    {
        public int Sequence;
        public string MatchId;
        public string CommandId;
        public int StateVersion;
        public uint StateHash;
        public AuthoritativePacketType Type;
        public LudoRollResult RollResult;
        public LudoMoveResult MoveResult;
        public LudoMatchSnapshot Snapshot;
        public string PlayerId;
        public PlayerColor Color;
        public bool ReplacedByBot;
        public string RejectionReason;
        public int ServerAwardedWinnerPot;
    }

    public sealed class MatchSeatBinding
    {
        public string PlayerId;
        public PlayerColor Color;
        public bool IsConnected = true;
        public float DisconnectedSeconds;
        public bool ReplacedByBot;
    }

    /// <summary>
    /// Transport abstraction connecting a Unity client to an authoritative match host/server
    /// (Relay/Netcode/Dedicated Server adapter plugs in here without touching UI or board views).
    /// </summary>
    public interface IMatchTransport
    {
        string LocalPlayerId { get; }
        bool IsConnected { get; }
        event Action<AuthoritativePacket> OnPacketReceived;
        event Action<bool> OnTransportConnectivityChanged;
        event Action OnHeartbeatReceived;
        void SendCommand(string senderPlayerId, GameCommand command);
        void RequestSnapshot(string senderPlayerId);
    }

    /// <summary>
    /// Server-authoritative Ludo match authority. Owns canonical RNG, legal move validation, turn ownership
    /// authentication (PlayerId -> PlayerColor), duplicate CommandId rejection, disconnect grace window,
    /// bot takeover, replay log, and authoritative winner pot settlement.
    /// Neither client can forge dice values, move out of turn, or claim unverified prizes.
    /// </summary>
    public sealed class AuthoritativeLudoSession
    {
        public LudoEngine Engine { get; } = new LudoEngine();
        public GameCommandValidator Validator { get; } = new GameCommandValidator();
        public MatchReplayRecorder Replay { get; } = new MatchReplayRecorder();
        public TurnTimerManager TurnTimer { get; } = new TurnTimerManager();

        private readonly Dictionary<string, MatchSeatBinding> _seatsByPlayer = new Dictionary<string, MatchSeatBinding>();
        private readonly Dictionary<PlayerColor, MatchSeatBinding> _seatsByColor = new Dictionary<PlayerColor, MatchSeatBinding>();
        private int _sequence;
        private bool _settled;
        private bool _aborted;
        private bool _seatsLocked;

        public float DisconnectGraceSeconds { get; set; } = 30f;
        public float BotRollDelaySeconds { get; set; } = 0.95f;
        public float BotPickDelaySeconds { get; set; } = 0.85f;
        public float PostTurnAnimationGraceSeconds { get; set; } = 0.90f;
        public bool AllowForcedDiceForTesting { get; set; }
        public int CurrentSequence => _sequence;
        public bool IsSeatsLocked => _seatsLocked;
        public bool IsAborted => _aborted;

        private float _botActionCooldown;

        public event Action<AuthoritativePacket> OnBroadcast;
        public event Action<string, AuthoritativePacket> OnSendToPlayer;

        public void CreateSession(
            MatchSetupConfig cfg,
            List<(string PlayerId, string DisplayName, int AvatarIdx)> participants,
            LudoRuleSet ruleSet = null,
            string matchId = null,
            int? deterministicSeed = null,
            bool allowAiFill = false,
            Dictionary<string, string> tokenSkinsByPlayer = null)
        {
            int minHumans = allowAiFill ? 1 : 2;
            if (participants == null || participants.Count < minHumans || participants.Count > 4)
                throw new InvalidOperationException($"Authoritative Ludo requires {minHumans} to 4 human participants.");

            if (!allowAiFill)
                cfg.PlayerCount = participants.Count;
            else
                cfg.PlayerCount = Mathf.Clamp(Math.Max(cfg.PlayerCount, Math.Max(2, participants.Count)), 2, 4);
            cfg.Mode = GameMode.LocalMultiplayer;
            cfg.IsPractice = true; // Friendly online matches have zero entry fee & zero payout

            if (deterministicSeed.HasValue) Engine.SetDeterministicSeed(deterministicSeed.Value);
            string hostName = participants[0].DisplayName;
            int hostAv = participants[0].AvatarIdx;

            Engine.StartMatch(cfg, hostName, hostAv, ruleSet, matchId);
            Validator.Reset();
            Replay.BeginMatch(Engine.MatchId);
            _sequence = 0;
            _settled = false;
            _aborted = false;
            _seatsLocked = true;
            _botActionCooldown = 0f;
            _seatsByPlayer.Clear();
            _seatsByColor.Clear();

            var seenIds = new HashSet<string>();
            for (int i = 0; i < Engine.Players.Count; i++)
            {
                var p = Engine.Players[i];
                bool hasHuman = i < participants.Count;
                if (!hasHuman && !allowAiFill) continue;

                string pid = hasHuman ? participants[i].PlayerId : $"bot_{p.Color}";
                if (string.IsNullOrEmpty(pid) || !seenIds.Add(pid))
                    throw new InvalidOperationException($"Duplicate or empty PlayerId at seat {i}.");

                if (hasHuman)
                {
                    p.Name = OnlineProtocolVersion.SanitizeDisplayName(participants[i].DisplayName);
                    p.AvatarIndex = participants[i].AvatarIdx;
                    p.TokenSkinId = (tokenSkinsByPlayer != null && tokenSkinsByPlayer.TryGetValue(pid, out string skinId) && !string.IsNullOrEmpty(skinId))
                        ? skinId
                        : "pin";
                    p.IsBot = false;
                    p.IsHuman = true;
                    p.IsLocalOwner = false; // Reconstructed per-client from local PlayerId
                }
                else
                {
                    p.Name = $"AI BOT ({p.Color})";
                    p.AvatarIndex = (i + 1) % 4;
                    p.TokenSkinId = "pin";
                    p.IsBot = true;
                    p.IsHuman = false;
                    p.IsLocalOwner = false;
                }

                var binding = new MatchSeatBinding
                {
                    PlayerId = pid,
                    Color = p.Color,
                    IsConnected = true,
                    ReplacedByBot = !hasHuman
                };
                _seatsByPlayer[pid] = binding;
                _seatsByColor[p.Color] = binding;
            }

            TurnTimer.StartTurn();
            BroadcastSnapshot("session_start");
        }

        public bool TryGetSeatColor(string playerId, out PlayerColor color)
        {
            if (!string.IsNullOrEmpty(playerId) && _seatsByPlayer.TryGetValue(playerId, out var seat))
            {
                color = seat.Color;
                return true;
            }
            color = PlayerColor.Red;
            return false;
        }

        public bool IsSeatDisconnectedOrBot(string playerId)
        {
            return !string.IsNullOrEmpty(playerId) &&
                   _seatsByPlayer.TryGetValue(playerId, out var seat) &&
                   (!seat.IsConnected || seat.ReplacedByBot);
        }

        public AuthoritativePacket HandleClientCommand(string senderPlayerId, GameCommand cmd)
        {
            if (_aborted || _settled || !Engine.IsActive)
                return Reject(senderPlayerId, cmd, "Match has already ended or aborted.");

            // 1. Authenticate PlayerId -> seat color ownership
            if (string.IsNullOrEmpty(senderPlayerId) || !_seatsByPlayer.TryGetValue(senderPlayerId, out var seat))
                return Reject(senderPlayerId, cmd, "Unknown player identity.");
            if (!seat.IsConnected)
                return Reject(senderPlayerId, cmd, "Disconnected player cannot submit commands.");
            if (seat.ReplacedByBot)
                return Reject(senderPlayerId, cmd, "Seat is currently controlled by bot until reconnect reclaim completes.");
            if (seat.Color != cmd.ActorColor)
                return Reject(senderPlayerId, cmd, $"Turn ownership violation: {senderPlayerId} owns {seat.Color}, not {cmd.ActorColor}.");

            // 2. Validate duplicate CommandId, MatchId, StateVersion, phase, and legality
            var check = Validator.ValidateLudoCommand(
                Engine,
                cmd,
                GameRunState.Playing,
                ModalId.None,
                isAnimating: false,
                enforceHumanOnly: false,
                checkStateVersion: true);

            if (!check.IsValid)
                return Reject(senderPlayerId, cmd, check.Reason);

            Validator.MarkProcessed(cmd.CommandId);

            // 3. Authoritative execution (ALWAYS strip client-forged ForcedDiceValue in production!)
            if (cmd.Type == GameCommandType.RollDice)
            {
                int? rollInput = AllowForcedDiceForTesting ? cmd.ForcedDiceValue : null;
                var rollRes = Engine.ExecuteRoll(rollInput);
                if (!rollRes.Valid)
                    return Reject(senderPlayerId, cmd, rollRes.RejectionReason);

                Replay.Record(cmd, rollRes.DiceValue, -1, rollRes.StateVersion);
                TurnTimer.StartTurn();
                if (rollRes.TurnAdvanced) _botActionCooldown = BotRollDelaySeconds;

                var pkt = new AuthoritativePacket
                {
                    Sequence = ++_sequence,
                    MatchId = Engine.MatchId,
                    CommandId = cmd.CommandId,
                    StateVersion = rollRes.StateVersion,
                    StateHash = Engine.ComputeStateHash(),
                    Type = AuthoritativePacketType.RollApplied,
                    RollResult = rollRes,
                    PlayerId = senderPlayerId,
                    Color = seat.Color
                };
                OnBroadcast?.Invoke(pkt);
                return pkt;
            }

            if (cmd.Type == GameCommandType.PickToken)
            {
                var moveRes = Engine.ExecuteMove(cmd.TokenIndex);
                if (!moveRes.Valid)
                    return Reject(senderPlayerId, cmd, moveRes.RejectionReason);

                Replay.Record(cmd, Engine.DiceValue, cmd.TokenIndex, moveRes.StateVersion);

                var pkt = new AuthoritativePacket
                {
                    Sequence = ++_sequence,
                    MatchId = Engine.MatchId,
                    CommandId = cmd.CommandId,
                    StateVersion = moveRes.StateVersion,
                    StateHash = Engine.ComputeStateHash(),
                    Type = AuthoritativePacketType.MoveApplied,
                    MoveResult = moveRes,
                    PlayerId = senderPlayerId,
                    Color = seat.Color
                };
                OnBroadcast?.Invoke(pkt);

                if (moveRes.WonMatch)
                    SettleAuthoritativeWinner(seat.Color, senderPlayerId);
                else
                {
                    TurnTimer.StartTurn();
                    _botActionCooldown = BotRollDelaySeconds;
                }

                return pkt;
            }

            return Reject(senderPlayerId, cmd, $"Unsupported command type {cmd.Type}.");
        }

        public void HandlePlayerDisconnect(string playerId)
        {
            if (!_seatsByPlayer.TryGetValue(playerId, out var seat) || !seat.IsConnected) return;
            seat.IsConnected = false;
            seat.DisconnectedSeconds = 0f;
            OnBroadcast?.Invoke(new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                Type = AuthoritativePacketType.PlayerDisconnected,
                PlayerId = playerId,
                Color = seat.Color
            });
        }

        public void HandlePlayerReconnect(string playerId)
        {
            if (_aborted || _settled) return;
            if (!_seatsByPlayer.TryGetValue(playerId, out var seat)) return;

            // Idempotent reconnect guard: if already connected and human-controlled, just resync snapshot without duplicate events (MP-006)
            if (seat.IsConnected && !seat.ReplacedByBot)
            {
                SendSnapshotToPlayer(playerId);
                return;
            }

            bool wasBot = seat.ReplacedByBot;
            seat.IsConnected = true;
            seat.DisconnectedSeconds = 0f;
            seat.ReplacedByBot = false;
            var p = Engine.FindPlayer(seat.Color);
            if (p != null) { p.IsBot = false; p.IsHuman = true; }

            OnBroadcast?.Invoke(new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                Type = AuthoritativePacketType.PlayerReconnected,
                PlayerId = playerId,
                Color = seat.Color
            });

            if (wasBot)
            {
                OnBroadcast?.Invoke(new AuthoritativePacket
                {
                    Sequence = ++_sequence,
                    MatchId = Engine.MatchId,
                    StateVersion = Engine.StateVersion,
                    Type = AuthoritativePacketType.SeatControlChanged,
                    PlayerId = playerId,
                    Color = seat.Color,
                    ReplacedByBot = false,
                    RejectionReason = "player_reclaimed"
                });
            }

            SendSnapshotToPlayer(playerId);
        }

        public void AbortMatch(string reason)
        {
            if (_aborted || _settled) return;
            _aborted = true;
            _settled = true;
            TurnTimer.Stop();
            Engine.Stop();
            OnBroadcast?.Invoke(new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                Type = AuthoritativePacketType.MatchAborted,
                RejectionReason = string.IsNullOrEmpty(reason) ? "Match aborted due to host disconnect." : reason
            });
        }

        public LudoMatchSnapshot ExportAuthoritativeSnapshot()
        {
            var snap = Engine.ExportSnapshot();
            snap.TurnRemainingSeconds = TurnTimer.IsRunning ? TurnTimer.RemainingSeconds : -1f;
            snap.SeatBindings = new List<SeatBindingSnapshot>(_seatsByColor.Count);
            foreach (var kv in _seatsByColor)
            {
                snap.SeatBindings.Add(new SeatBindingSnapshot
                {
                    PlayerId = kv.Value.PlayerId,
                    Color = kv.Key
                });
            }
            return snap;
        }

        public void SendSnapshotToPlayer(string playerId)
        {
            var pkt = new AuthoritativePacket
            {
                Sequence = _sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                Type = AuthoritativePacketType.SnapshotSync,
                Snapshot = ExportAuthoritativeSnapshot(),
                PlayerId = playerId
            };
            OnSendToPlayer?.Invoke(playerId, pkt);
        }

        public void TickServer(float deltaTime)
        {
            if (!Engine.IsActive || _aborted || _settled) return;

            // Track disconnect grace windows for ALL disconnected seats without early-returning mid-loop
            bool activeTurnPromotedToBot = false;
            foreach (var seat in _seatsByColor.Values)
            {
                if (!seat.IsConnected && !seat.ReplacedByBot)
                {
                    seat.DisconnectedSeconds += deltaTime;
                    if (seat.DisconnectedSeconds >= DisconnectGraceSeconds)
                    {
                        seat.ReplacedByBot = true;
                        var p = Engine.FindPlayer(seat.Color);
                        if (p != null) { p.IsBot = true; p.IsHuman = false; }

                        OnBroadcast?.Invoke(new AuthoritativePacket
                        {
                            Sequence = ++_sequence,
                            MatchId = Engine.MatchId,
                            StateVersion = Engine.StateVersion,
                            Type = AuthoritativePacketType.SeatControlChanged,
                            PlayerId = seat.PlayerId,
                            Color = seat.Color,
                            ReplacedByBot = true,
                            RejectionReason = "disconnect_grace_expired"
                        });

                        if (Engine.CurrentPlayer != null && Engine.CurrentPlayer.Color == seat.Color)
                            activeTurnPromotedToBot = true;
                    }
                }
            }

            if (activeTurnPromotedToBot)
            {
                // Execute ONE paced authoritative step on takeover so match advances immediately without frame-rate spam
                ExecuteAuthoritativeBotStep();
                return;
            }

            // Paced server-side bot scheduling when current turn belongs to a bot-replaced seat
            var cur = Engine.CurrentPlayer;
            if (cur != null && _seatsByColor.TryGetValue(cur.Color, out var curSeat) && curSeat.ReplacedByBot)
            {
                _botActionCooldown -= deltaTime;
                if (_botActionCooldown <= 0f)
                    ExecuteAuthoritativeBotStep();
                return;
            }

            if (TurnTimer.Tick(deltaTime, paused: false))
            {
                ExecuteAuthoritativeAutoAction();
            }
        }

        /// <summary>
        /// Executes a single phase step (Roll OR PickToken) for a bot-replaced seat and arms the pacing cooldown.
        /// Prevents frame-rate turn flooding while keeping roll, move, and turn transitions cleanly separated.
        /// </summary>
        private void ExecuteAuthoritativeBotStep()
        {
            if (!Engine.IsActive || _aborted || _settled) return;
            var cur = Engine.CurrentPlayer;
            if (cur == null) return;

            if (Engine.Phase == LudoPhase.Roll)
            {
                var rollRes = Engine.ExecuteRoll();
                if (!rollRes.Valid) return;
                var rollPkt = new AuthoritativePacket
                {
                    Sequence = ++_sequence,
                    MatchId = Engine.MatchId,
                    CommandId = $"auto_roll_{_sequence}",
                    StateVersion = rollRes.StateVersion,
                    StateHash = Engine.ComputeStateHash(),
                    Type = AuthoritativePacketType.RollApplied,
                    RollResult = rollRes,
                    Color = cur.Color
                };
                OnBroadcast?.Invoke(rollPkt);

                if (Engine.Phase == LudoPhase.PickToken && rollRes.EligibleTokens.Count > 0)
                {
                    _botActionCooldown = BotPickDelaySeconds;
                }
                else
                {
                    _botActionCooldown = PostTurnAnimationGraceSeconds;
                    TurnTimer.StartTurn();
                }
            }
            else if (Engine.Phase == LudoPhase.PickToken)
            {
                var eligible = Engine.GetEligibleTokens(cur, Engine.DiceValue);
                if (eligible.Count > 0)
                {
                    int pick = Engine.ChooseBotToken(cur, eligible, Engine.DiceValue);
                    ExecuteAutoPick(cur, pick);
                }
                _botActionCooldown = PostTurnAnimationGraceSeconds;
            }
        }

        public void ExecuteAuthoritativeAutoAction()
        {
            if (!Engine.IsActive) return;
            var cur = Engine.CurrentPlayer;
            if (cur == null) return;

            if (Engine.Phase == LudoPhase.Roll)
            {
                var rollRes = Engine.ExecuteRoll();
                if (!rollRes.Valid) return;
                var rollPkt = new AuthoritativePacket
                {
                    Sequence = ++_sequence,
                    MatchId = Engine.MatchId,
                    CommandId = $"auto_roll_{_sequence}",
                    StateVersion = rollRes.StateVersion,
                    StateHash = Engine.ComputeStateHash(),
                    Type = AuthoritativePacketType.RollApplied,
                    RollResult = rollRes,
                    Color = cur.Color
                };
                OnBroadcast?.Invoke(rollPkt);

                if (Engine.Phase == LudoPhase.PickToken && rollRes.EligibleTokens.Count > 0)
                {
                    int pick = Engine.ChooseBotToken(cur, rollRes.EligibleTokens, rollRes.DiceValue);
                    ExecuteAutoPick(cur, pick);
                }
                else
                {
                    TurnTimer.StartTurn();
                }
            }
            else if (Engine.Phase == LudoPhase.PickToken)
            {
                var eligible = Engine.GetEligibleTokens(cur, Engine.DiceValue);
                if (eligible.Count > 0)
                {
                    int pick = Engine.ChooseBotToken(cur, eligible, Engine.DiceValue);
                    ExecuteAutoPick(cur, pick);
                }
            }
        }

        private void ExecuteAutoPick(LudoPlayerState cur, int tokenIndex)
        {
            var moveRes = Engine.ExecuteMove(tokenIndex);
            if (!moveRes.Valid) return;
            var movePkt = new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                CommandId = $"auto_move_{_sequence}",
                StateVersion = moveRes.StateVersion,
                StateHash = Engine.ComputeStateHash(),
                Type = AuthoritativePacketType.MoveApplied,
                MoveResult = moveRes,
                Color = cur.Color
            };
            OnBroadcast?.Invoke(movePkt);
            if (moveRes.WonMatch)
                SettleAuthoritativeWinner(cur.Color, _seatsByColor.TryGetValue(cur.Color, out var s) ? s.PlayerId : string.Empty);
            else
                TurnTimer.StartTurn();
        }

        private void SettleAuthoritativeWinner(PlayerColor winnerColor, string winnerPlayerId)
        {
            if (_settled) return;
            _settled = true;
            TurnTimer.Stop();
            OnBroadcast?.Invoke(new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                StateHash = Engine.ComputeStateHash(),
                Type = AuthoritativePacketType.MatchSettled,
                Color = winnerColor,
                PlayerId = winnerPlayerId,
                ServerAwardedWinnerPot = Engine.PotPrize,
                Snapshot = ExportAuthoritativeSnapshot()
            });
        }

        private void BroadcastSnapshot(string reason)
        {
            OnBroadcast?.Invoke(new AuthoritativePacket
            {
                Sequence = ++_sequence,
                MatchId = Engine.MatchId,
                StateVersion = Engine.StateVersion,
                StateHash = Engine.ComputeStateHash(),
                Type = AuthoritativePacketType.SnapshotSync,
                Snapshot = ExportAuthoritativeSnapshot(),
                RejectionReason = reason
            });
        }

        private AuthoritativePacket Reject(string playerId, GameCommand cmd, string reason)
        {
            var pkt = new AuthoritativePacket
            {
                Sequence = _sequence,
                MatchId = Engine.MatchId,
                CommandId = cmd.CommandId,
                StateVersion = Engine.StateVersion,
                Type = AuthoritativePacketType.CommandRejected,
                PlayerId = playerId,
                Color = cmd.ActorColor,
                RejectionReason = reason
            };
            OnSendToPlayer?.Invoke(playerId, pkt);
            return pkt;
        }
    }

    /// <summary>
    /// In-process transport adapter binding a client to an AuthoritativeLudoSession.
    /// Useful for deterministic offline validation, hot-seat verification, and automated multi-client tests.
    /// </summary>
    public sealed class LocalMatchTransport : IMatchTransport
    {
        private readonly AuthoritativeLudoSession _session;
        private bool _connected = true;

        public string LocalPlayerId { get; }
        public bool IsConnected => _connected;

        public event Action<AuthoritativePacket> OnPacketReceived;
        public event Action<bool> OnTransportConnectivityChanged;
        public event Action OnHeartbeatReceived;

        public void SimulateHeartbeat()
        {
            if (_connected) OnHeartbeatReceived?.Invoke();
        }

        public LocalMatchTransport(AuthoritativeLudoSession session, string localPlayerId)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            LocalPlayerId = localPlayerId;
            _session.OnBroadcast += HandleBroadcast;
            _session.OnSendToPlayer += HandleDirect;
        }

        public void SetSimulatedConnectivity(bool connected)
        {
            if (_connected == connected) return;
            _connected = connected;
            if (!connected) _session.HandlePlayerDisconnect(LocalPlayerId);
            else _session.HandlePlayerReconnect(LocalPlayerId);
            OnTransportConnectivityChanged?.Invoke(_connected);
        }

        public void SendCommand(string senderPlayerId, GameCommand command)
        {
            if (!_connected) return;
            _session.HandleClientCommand(senderPlayerId, command);
        }

        public void RequestSnapshot(string senderPlayerId)
        {
            if (!_connected) return;
            _session.SendSnapshotToPlayer(senderPlayerId);
        }

        private void HandleBroadcast(AuthoritativePacket pkt)
        {
            if (!_connected) return;
            OnPacketReceived?.Invoke(pkt);
        }

        private void HandleDirect(string targetPlayerId, AuthoritativePacket pkt)
        {
            if (!_connected || targetPlayerId != LocalPlayerId) return;
            OnPacketReceived?.Invoke(pkt);
        }

        public void Dispose()
        {
            _session.OnBroadcast -= HandleBroadcast;
            _session.OnSendToPlayer -= HandleDirect;
        }
    }

    /// <summary>
    /// Manages client connection health, heartbeat timeouts, exponential reconnect backoff, and snapshot recovery.
    /// </summary>
    public sealed class ConnectionRecoveryManager
    {
        public MatchConnectionState State { get; private set; } = MatchConnectionState.Disconnected;
        public int ReconnectAttempts { get; private set; }
        public int MaxReconnectAttempts { get; set; } = 5;
        public float BaseBackoffSeconds { get; set; } = 1.5f;
        public float HeartbeatTimeoutSeconds { get; set; } = 18f;
        public bool SuppressHeartbeatTimeout { get; set; }
        public float SecondsSinceLastPacket { get; private set; }
        public float NextRetryCountdown { get; private set; }

        public event Action<MatchConnectionState> OnStateChanged;
        public event Action OnRequestSnapshotSync;
        public event Action OnReconnectAttempt;

        public void MarkConnected(bool inMatch)
        {
            SecondsSinceLastPacket = 0f;
            ReconnectAttempts = 0;
            NextRetryCountdown = 0f;
            SetState(inMatch ? MatchConnectionState.InMatch : MatchConnectionState.Connected);
        }

        public void RecordPacketReceived()
        {
            SecondsSinceLastPacket = 0f;
            if (State == MatchConnectionState.SyncingSnapshot || State == MatchConnectionState.Reconnecting)
            {
                ReconnectAttempts = 0;
                SetState(MatchConnectionState.InMatch);
            }
        }

        public void NotifyDisconnected()
        {
            if (State == MatchConnectionState.Abandoned) return;
            ReconnectAttempts = 0;
            NextRetryCountdown = BaseBackoffSeconds;
            SetState(MatchConnectionState.Reconnecting);
        }

        public void NotifyReconnected()
        {
            SecondsSinceLastPacket = 0f;
            SetState(MatchConnectionState.SyncingSnapshot);
            OnRequestSnapshotSync?.Invoke();
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;

            if (State == MatchConnectionState.InMatch)
            {
                if (SuppressHeartbeatTimeout)
                {
                    SecondsSinceLastPacket = 0f;
                    return;
                }
                SecondsSinceLastPacket += deltaTime;
                if (SecondsSinceLastPacket >= HeartbeatTimeoutSeconds)
                {
                    NotifyDisconnected();
                }
            }
            else if (State == MatchConnectionState.Reconnecting)
            {
                NextRetryCountdown -= deltaTime;
                if (NextRetryCountdown <= 0f)
                {
                    ReconnectAttempts++;
                    if (ReconnectAttempts > MaxReconnectAttempts)
                    {
                        SetState(MatchConnectionState.Abandoned);
                        return;
                    }
                    NextRetryCountdown = BaseBackoffSeconds * Mathf.Pow(1.75f, ReconnectAttempts - 1);
                    OnReconnectAttempt?.Invoke();
                }
            }
        }

        private void SetState(MatchConnectionState next)
        {
            if (State == next) return;
            State = next;
            OnStateChanged?.Invoke(next);
        }
    }

    /// <summary>
    /// Client-side multiplayer coordinator that mirrors authoritative packets onto a local LudoEngine,
    /// detects sequence gaps (forcing snapshot resync), and publishes clean gameplay events.
    /// </summary>
    public sealed class NetworkMatchManager
    {
        public LudoEngine LocalMirror { get; } = new LudoEngine();
        public ConnectionRecoveryManager Recovery { get; } = new ConnectionRecoveryManager();
        public MatchEventDispatcher Events { get; }

        private IMatchTransport _transport;
        public string ActiveMatchId { get; private set; } = string.Empty;
        public PlayerColor? AssignedSeatColor { get; private set; }
        public bool HasSyncedSnapshot { get; private set; }
        public bool IsReconnecting => Recovery.State == MatchConnectionState.Reconnecting || Recovery.State == MatchConnectionState.SyncingSnapshot;
        public bool IsAborted { get; private set; }
        public string AbortReason { get; private set; } = string.Empty;
        public int LastAppliedSequence { get; private set; }
        public int SnapshotResyncCount { get; private set; }
        public uint LastVerifiedStateHash { get; private set; }
        public int StateHashMismatchCount { get; private set; }
        public string LastRejectionReason { get; private set; } = string.Empty;
        public float LastSnapshotTurnRemainingSeconds { get; private set; } = -1f;

        public float ConsumeSnapshotTurnRemainingSeconds()
        {
            float v = LastSnapshotTurnRemainingSeconds;
            LastSnapshotTurnRemainingSeconds = -1f;
            return v;
        }

        public event Action<AuthoritativePacket> OnAuthoritativeApplied;
        public event Action<PlayerColor, bool> OnSeatControlChanged;
        public event Action<string> OnMatchAborted;

        public NetworkMatchManager(MatchEventDispatcher events = null)
        {
            Events = events ?? new MatchEventDispatcher();
            Recovery.OnRequestSnapshotSync += () => _transport?.RequestSnapshot(_transport.LocalPlayerId);
        }

        public void SetAssignedSeat(string matchId, PlayerColor? seatColor)
        {
            if (!string.IsNullOrEmpty(matchId)) ActiveMatchId = matchId;
            AssignedSeatColor = seatColor;
            if (LocalMirror.Players.Count > 0)
                ReconstructLocalMirrorOwnership();
        }

        public bool IsHostLoopback
        {
            get => Recovery.SuppressHeartbeatTimeout;
            set => Recovery.SuppressHeartbeatTimeout = value;
        }

        public void BindTransport(IMatchTransport transport, bool requestInitialSnapshot = true)
        {
            UnbindTransport();
            _transport = transport;
            LastAppliedSequence = 0;
            HasSyncedSnapshot = false;
            IsAborted = false;
            AbortReason = string.Empty;
            ActiveMatchId = string.Empty;
            if (_transport == null)
            {
                AssignedSeatColor = null;
                return;
            }

            _transport.OnPacketReceived += HandlePacket;
            _transport.OnTransportConnectivityChanged += HandleConnectivity;
            _transport.OnHeartbeatReceived += HandleHeartbeat;

            if (_transport.IsConnected)
            {
                Recovery.MarkConnected(inMatch: false);
                if (requestInitialSnapshot)
                    _transport.RequestSnapshot(_transport.LocalPlayerId);
            }
        }

        public void UnbindTransport()
        {
            if (_transport == null) return;
            _transport.OnPacketReceived -= HandlePacket;
            _transport.OnTransportConnectivityChanged -= HandleConnectivity;
            _transport.OnHeartbeatReceived -= HandleHeartbeat;
            _transport = null;
            HasSyncedSnapshot = false;
        }

        private void HandleHeartbeat()
        {
            Recovery.RecordPacketReceived();
        }

        public void SubmitCommand(GameCommand cmd)
        {
            if (_transport == null || !_transport.IsConnected || !HasSyncedSnapshot || IsReconnecting || IsAborted) return;
            _transport.SendCommand(_transport.LocalPlayerId, cmd);
        }

        private void HandleConnectivity(bool connected)
        {
            if (!connected)
            {
                HasSyncedSnapshot = false;
                Recovery.NotifyDisconnected();
            }
            else
            {
                HasSyncedSnapshot = false;
                Recovery.NotifyReconnected();
            }
        }

        private void ReconstructLocalMirrorOwnership()
        {
            string localPid = _transport?.LocalPlayerId ?? string.Empty;
            for (int i = 0; i < LocalMirror.Players.Count; i++)
            {
                var p = LocalMirror.Players[i];
                bool isLocal = AssignedSeatColor.HasValue && p.Color == AssignedSeatColor.Value;
                p.IsLocalOwner = isLocal;
                p.IsHuman = !p.IsBot;
            }
        }

        private void HandlePacket(AuthoritativePacket pkt)
        {
            if (pkt == null) return;
            Recovery.RecordPacketReceived();

            // Ignore late packets belonging to a previous match
            if (!string.IsNullOrEmpty(ActiveMatchId) && !string.IsNullOrEmpty(pkt.MatchId) && pkt.MatchId != ActiveMatchId)
                return;

            if (pkt.Type == AuthoritativePacketType.CommandRejected)
            {
                LastRejectionReason = pkt.RejectionReason;
                Events.Publish(MatchEventType.InvalidAction, pkt.MatchId, pkt.Color, 0, pkt.RejectionReason);
                OnAuthoritativeApplied?.Invoke(pkt);
                return;
            }

            if (pkt.Type == AuthoritativePacketType.MatchAborted)
            {
                IsAborted = true;
                AbortReason = string.IsNullOrEmpty(pkt.RejectionReason) ? "Host disconnected from match." : pkt.RejectionReason;
                LocalMirror.Stop();
                OnAuthoritativeApplied?.Invoke(pkt);
                OnMatchAborted?.Invoke(AbortReason);
                return;
            }

            if (pkt.Type == AuthoritativePacketType.SeatControlChanged)
            {
                if (HasSyncedSnapshot && LastAppliedSequence > 0 && pkt.Sequence > LastAppliedSequence + 1)
                {
                    _transport?.RequestSnapshot(_transport.LocalPlayerId);
                    return;
                }
                if (pkt.Sequence > 0 && pkt.Sequence <= LastAppliedSequence)
                    return;
                if (pkt.Sequence > LastAppliedSequence) LastAppliedSequence = pkt.Sequence;
                var p = LocalMirror.FindPlayer(pkt.Color);
                if (p != null) { p.IsBot = pkt.ReplacedByBot; p.IsHuman = !pkt.ReplacedByBot; }
                OnSeatControlChanged?.Invoke(pkt.Color, pkt.ReplacedByBot);
                OnAuthoritativeApplied?.Invoke(pkt);
                return;
            }

            if (pkt.Type == AuthoritativePacketType.PlayerDisconnected || pkt.Type == AuthoritativePacketType.PlayerReconnected)
            {
                if (HasSyncedSnapshot && LastAppliedSequence > 0 && pkt.Sequence > LastAppliedSequence + 1)
                {
                    _transport?.RequestSnapshot(_transport.LocalPlayerId);
                    return;
                }
                if (pkt.Sequence > 0 && pkt.Sequence <= LastAppliedSequence)
                    return;
                if (pkt.Sequence > LastAppliedSequence) LastAppliedSequence = pkt.Sequence;
                OnAuthoritativeApplied?.Invoke(pkt);
                return;
            }

            if (pkt.Type == AuthoritativePacketType.SnapshotSync || pkt.Type == AuthoritativePacketType.MatchSettled)
            {
                if (pkt.Snapshot != null &&
                    OnlineProtocolVersion.ValidateSnapshotObject(pkt.Snapshot, pkt.MatchId, pkt.Type == AuthoritativePacketType.MatchSettled, out _))
                {
                    if (string.IsNullOrEmpty(ActiveMatchId)) ActiveMatchId = pkt.Snapshot.MatchId;

                    // Atomically resolve AssignedSeatColor from authoritative SeatBindings inside snapshot (MP-002)
                    string localPid = _transport?.LocalPlayerId ?? string.Empty;
                    if (!string.IsNullOrEmpty(localPid) && pkt.Snapshot.SeatBindings != null)
                    {
                        for (int i = 0; i < pkt.Snapshot.SeatBindings.Count; i++)
                        {
                            if (pkt.Snapshot.SeatBindings[i].PlayerId == localPid)
                            {
                                AssignedSeatColor = pkt.Snapshot.SeatBindings[i].Color;
                                break;
                            }
                        }
                    }

                    LocalMirror.ApplySnapshot(pkt.Snapshot);
                    ReconstructLocalMirrorOwnership();
                    HasSyncedSnapshot = true;
                    LastAppliedSequence = pkt.Sequence;
                    LastVerifiedStateHash = LocalMirror.ComputeStateHash();
                    LastSnapshotTurnRemainingSeconds = pkt.Snapshot.TurnRemainingSeconds;
                    SnapshotResyncCount++;

                    // First validated match snapshot transitions ConnectionRecoveryManager into InMatch (MP-001)
                    if (pkt.Type == AuthoritativePacketType.SnapshotSync && Recovery.State != MatchConnectionState.InMatch)
                        Recovery.MarkConnected(inMatch: true);

                    Events.Publish(
                        pkt.Type == AuthoritativePacketType.MatchSettled ? MatchEventType.MatchEnded : MatchEventType.StateReconciled,
                        pkt.MatchId,
                        pkt.Color,
                        pkt.ServerAwardedWinnerPot);
                    OnAuthoritativeApplied?.Invoke(pkt);
                }
                else
                {
                    // Never fire OnAuthoritativeApplied on malformed/null snapshot (MP-011 / SEC-003)
                    _transport?.RequestSnapshot(_transport.LocalPlayerId);
                }
                return;
            }

            // Require an initial validated snapshot before accepting incremental deltas
            if (!HasSyncedSnapshot)
            {
                _transport?.RequestSnapshot(_transport.LocalPlayerId);
                return;
            }

            // Detect dropped / out-of-order packets -> immediately request authoritative full snapshot
            if (LastAppliedSequence > 0 && pkt.Sequence > LastAppliedSequence + 1)
            {
                HasSyncedSnapshot = false;
                _transport?.RequestSnapshot(_transport.LocalPlayerId);
                return;
            }
            if (pkt.Sequence <= LastAppliedSequence) return; // Duplicate packet

            LastAppliedSequence = pkt.Sequence;

            if (pkt.Type == AuthoritativePacketType.RollApplied)
            {
                var res = LocalMirror.ExecuteRoll(pkt.RollResult.DiceValue);
                uint localHash = LocalMirror.ComputeStateHash();
                if (!res.Valid || res.StateVersion != pkt.StateVersion || (pkt.StateHash != 0u && localHash != pkt.StateHash))
                {
                    if (pkt.StateHash != 0u && localHash != pkt.StateHash)
                    {
                        StateHashMismatchCount++;
                        LastRejectionReason = $"State hash mismatch on RollApplied (local=0x{localHash:X8}, auth=0x{pkt.StateHash:X8}).";
                    }
                    HasSyncedSnapshot = false;
                    _transport?.RequestSnapshot(_transport.LocalPlayerId);
                    return;
                }
                LastVerifiedStateHash = localHash;
                pkt.RollResult = res;
                Events.Publish(MatchEventType.DiceRolled, pkt.MatchId, pkt.Color, res.DiceValue);
                OnAuthoritativeApplied?.Invoke(pkt);
            }
            else if (pkt.Type == AuthoritativePacketType.MoveApplied)
            {
                var res = LocalMirror.ExecuteMove(pkt.MoveResult.TokenIndex);
                uint localHash = LocalMirror.ComputeStateHash();
                if (!res.Valid || res.StateVersion != pkt.StateVersion || (pkt.StateHash != 0u && localHash != pkt.StateHash))
                {
                    if (pkt.StateHash != 0u && localHash != pkt.StateHash)
                    {
                        StateHashMismatchCount++;
                        LastRejectionReason = $"State hash mismatch on MoveApplied (local=0x{localHash:X8}, auth=0x{pkt.StateHash:X8}).";
                    }
                    HasSyncedSnapshot = false;
                    _transport?.RequestSnapshot(_transport.LocalPlayerId);
                    return;
                }
                LastVerifiedStateHash = localHash;
                pkt.MoveResult = res;
                Events.Publish(MatchEventType.TokenMoved, pkt.MatchId, pkt.Color, res.TokenIndex);
                OnAuthoritativeApplied?.Invoke(pkt);
            }
        }
    }
}
