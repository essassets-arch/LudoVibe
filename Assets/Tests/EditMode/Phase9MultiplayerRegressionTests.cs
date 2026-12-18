using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class Phase9MultiplayerRegressionTests
    {
        [Test]
        public void MP005_AuthorityPrefab_IsNotMarkedInScenePlaced()
        {
            string prefabPath = Path.GetFullPath("Assets/Resources/LudoVibe/NetworkLudoAuthority.prefab");
            Assert.IsTrue(File.Exists(prefabPath), "NetworkLudoAuthority.prefab must exist.");
            string yaml = File.ReadAllText(prefabPath);

            StringAssert.Contains("m_InScenePlaced: 0", yaml,
                "MP-005: Dynamically spawned NetworkLudoAuthority.prefab must serialize m_InScenePlaced: 0 for reliable remote client replication.");
            StringAssert.DoesNotContain("m_InScenePlaced: 1", yaml,
                "MP-005: m_InScenePlaced: 1 breaks remote prefab replication for dynamically spawned NetworkObjects.");
        }

        [Test]
        public void MP002_SnapshotSyncAlone_ReconstructsAssignedSeatAndLocalOwnership_WithoutPriorRoster()
        {
            var server = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp002_match",
                deterministicSeed: 77);

            var guestTransport = new LocalMatchTransport(server, "guest_p2");
            try
            {
                var guestNet = new NetworkMatchManager();
                // Intentionally DO NOT call SetAssignedSeat() prior to SnapshotSync — simulates SnapshotSync arriving before PublishRoster or BindTransport wiping AssignedSeatColor
                guestNet.BindTransport(guestTransport);

                Assert.IsTrue(guestNet.HasSyncedSnapshot, "Guest must sync initial snapshot.");
                Assert.AreEqual(PlayerColor.Yellow, guestNet.AssignedSeatColor,
                    "MP-002: SnapshotSync must carry authoritative seat bindings so AssignedSeatColor is recovered without waiting on LobbyRoster.");
                Assert.IsTrue(guestNet.LocalMirror.FindPlayer(PlayerColor.Yellow).IsLocalOwner,
                    "MP-002: Guest seat must have IsLocalOwner == true immediately on SnapshotSync.");
                Assert.IsFalse(guestNet.LocalMirror.FindPlayer(PlayerColor.Red).IsLocalOwner,
                    "MP-002: Host seat must not be local owner on Guest.");
            }
            finally
            {
                guestTransport.Dispose();
            }
        }

        [Test]
        public void MP001_InitialSnapshotSync_EntersInMatch_AndHeartbeatDoesNotFalseTimeoutOn15sTurn()
        {
            var server = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp001_match",
                deterministicSeed: 99);

            var guestTransport = new LocalMatchTransport(server, "guest_p2");
            try
            {
                var guestNet = new NetworkMatchManager();
                guestNet.BindTransport(guestTransport);

                // 1. Initial validated SnapshotSync MUST transition ConnectionRecoveryManager from Connected -> InMatch
                Assert.AreEqual(MatchConnectionState.InMatch, guestNet.Recovery.State,
                    "MP-001: First validated SnapshotSync must transition ConnectionRecoveryManager into MatchConnectionState.InMatch.");

                // 2. HeartbeatTimeoutSeconds must exceed the 15s turn timer (no 12s false-positive timeout!)
                Assert.Greater(guestNet.Recovery.HeartbeatTimeoutSeconds, server.TurnTimer.TurnDurationSeconds,
                    "MP-001: HeartbeatTimeoutSeconds must exceed the 15s TurnDurationSeconds so a legal thinking turn never triggers a false disconnect.");

                // 3. Ticking 14s while server sends periodic keepalive pings keeps connection healthy
                for (int sec = 1; sec <= 14; sec++)
                {
                    guestNet.Recovery.Tick(1f);
                    if (sec % 3 == 0)
                        guestNet.Recovery.RecordPacketReceived();
                }
                Assert.AreEqual(MatchConnectionState.InMatch, guestNet.Recovery.State);
                Assert.IsFalse(guestNet.IsReconnecting);

                // 4. Genuine silence beyond HeartbeatTimeoutSeconds still triggers Reconnecting on Guest
                guestNet.Recovery.Tick(guestNet.Recovery.HeartbeatTimeoutSeconds + 0.5f);
                Assert.AreEqual(MatchConnectionState.Reconnecting, guestNet.Recovery.State,
                    "MP-001: Truly silent Guest connection must still enter Reconnecting.");
            }
            finally
            {
                guestTransport.Dispose();
            }
        }

        [Test]
        public void MP001_HostLoopback_NeverSelfAborts_AndTransportHeartbeatResetsGuestTimer()
        {
            var server = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp001_host_match",
                deterministicSeed: 101);

            var hostTransport = new LocalMatchTransport(server, "host_p1");
            var guestTransport = new LocalMatchTransport(server, "guest_p2");
            try
            {
                var hostNet = new NetworkMatchManager { IsHostLoopback = true };
                var guestNet = new NetworkMatchManager();
                hostNet.BindTransport(hostTransport);
                guestNet.BindTransport(guestTransport);

                // Even after 60s of zero traffic, Host loopback NEVER enters Reconnecting or Abandoned
                for (int i = 0; i < 60; i++)
                    hostNet.Recovery.Tick(1f);
                Assert.AreEqual(MatchConnectionState.InMatch, hostNet.Recovery.State,
                    "MP-001: Host loopback must never self-disconnect or self-abort via guest heartbeat timeout.");

                // Guest ticking 10s + receiving a transport Ping heartbeat resets SecondsSinceLastPacket to 0
                guestNet.Recovery.Tick(10f);
                Assert.GreaterOrEqual(guestNet.Recovery.SecondsSinceLastPacket, 9.9f);
                guestTransport.SimulateHeartbeat();
                Assert.AreEqual(0f, guestNet.Recovery.SecondsSinceLastPacket, 0.001f,
                    "MP-001: Receiving IMatchTransport.OnHeartbeatReceived must reset guest heartbeat timer.");
                Assert.AreEqual(MatchConnectionState.InMatch, guestNet.Recovery.State);
            }
            finally
            {
                hostTransport.Dispose();
                guestTransport.Dispose();
            }
        }

        [Test]
        public void MP006_HandlePlayerReconnect_IsIdempotent_AndEmitsSinglePlayerReconnected()
        {
            var server = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp006_match",
                deterministicSeed: 102);

            int reconnectedBroadcasts = 0;
            int directSnapshots = 0;
            server.OnBroadcast += pkt =>
            {
                if (pkt.Type == AuthoritativePacketType.PlayerReconnected) reconnectedBroadcasts++;
            };
            server.OnSendToPlayer += (pid, pkt) =>
            {
                if (pid == "guest_p2" && pkt.Type == AuthoritativePacketType.SnapshotSync) directSnapshots++;
            };

            server.HandlePlayerDisconnect("guest_p2");
            server.HandlePlayerReconnect("guest_p2");
            // Second duplicate call (e.g. accidental double hook) must NOT emit a second PlayerReconnected
            server.HandlePlayerReconnect("guest_p2");

            Assert.AreEqual(1, reconnectedBroadcasts,
                "MP-006: Reconnecting an already-disconnected seat must emit exactly ONE PlayerReconnected broadcast.");
            Assert.GreaterOrEqual(directSnapshots, 1,
                "MP-006: Reconnecting seat must receive a direct SnapshotSync.");
        }

        [Test]
        public void MP003_BotTakeover_PacesTurnsInsteadOfExecutingMultipleTurnsIn160Ms()
        {
            var server = new AuthoritativeLudoSession
            {
                AllowForcedDiceForTesting = true,
                DisconnectGraceSeconds = 30f
            };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp003_match",
                deterministicSeed: 42);

            // Put both players in bot-takeover after grace period so every active turn belongs to a bot
            server.HandlePlayerDisconnect("host_p1");
            server.HandlePlayerDisconnect("guest_p2");
            server.TickServer(30.5f); // Promotes both to bot takeover (executes at most 1 initial step)

            int rollsIn160ms = 0;
            int movesIn160ms = 0;
            server.OnBroadcast += pkt =>
            {
                if (pkt.Type == AuthoritativePacketType.RollApplied) rollsIn160ms++;
                if (pkt.Type == AuthoritativePacketType.MoveApplied) movesIn160ms++;
            };

            // Simulate 10 real frames at 60 FPS (160ms total) — must NOT spam 10 turns at frame rate!
            for (int f = 0; f < 10; f++)
                server.TickServer(0.016f);

            Assert.LessOrEqual(rollsIn160ms, 1,
                $"MP-003: Bot takeover must pace turns across real seconds, not spam {rollsIn160ms} rolls in 160ms.");
            Assert.LessOrEqual(movesIn160ms, 1,
                $"MP-003: Bot takeover must separate roll & move with pacing delay, not spam {movesIn160ms} moves in 160ms.");

            // Advancing 3.0 seconds in 0.1s steps MUST still make steady paced bot progress
            int verBefore = server.Engine.StateVersion;
            for (int step = 0; step < 30; step++)
                server.TickServer(0.1f);
            Assert.Greater(server.Engine.StateVersion, verBefore,
                "MP-003: Paced bot takeover must continue advancing match state cleanly over 3 seconds.");
        }

        [Test]
        public void MP010_WireProtocol_RejectsOutOfRangeEmojiIndex()
        {
            string badHigh = OnlineProtocolVersion.SerializeEmoji("mp010_match", PlayerColor.Red, 99);
            string badNeg = OnlineProtocolVersion.SerializeEmoji("mp010_match", PlayerColor.Red, -1);

            Assert.IsFalse(OnlineProtocolVersion.ValidateAndDeserialize(badHigh, out _, out _),
                "MP-010: Out-of-range EmojiIndex=99 must be rejected at the wire boundary.");
            Assert.IsFalse(OnlineProtocolVersion.ValidateAndDeserialize(badNeg, out _, out _),
                "MP-010: Negative EmojiIndex=-1 must be rejected at the wire boundary.");
        }

        [Test]
        public void MP011_ControlPacketSequenceGap_TriggersSnapshotResync_AndInvalidMatchSettledBlocked()
        {
            var stub = new StubRecordingTransport("guest_p2");
            var net = new NetworkMatchManager();
            net.BindTransport(stub, requestInitialSnapshot: false);

            // Seed valid initial SnapshotSync at Sequence = 1
            var tempEngine = new LudoEngine();
            tempEngine.StartMatch(new MatchSetupConfig { PlayerCount = 2, Mode = GameMode.LocalMultiplayer, IsPractice = true }, "Host", 0, matchId: "mp011_match");
            var snap = tempEngine.ExportSnapshot();
            snap.SeatBindings.Add(new SeatBindingSnapshot { PlayerId = "host_p1", Color = PlayerColor.Red });
            snap.SeatBindings.Add(new SeatBindingSnapshot { PlayerId = "guest_p2", Color = PlayerColor.Yellow });

            stub.InjectPacket(new AuthoritativePacket
            {
                Sequence = 1,
                MatchId = "mp011_match",
                StateVersion = 1,
                Type = AuthoritativePacketType.SnapshotSync,
                Snapshot = snap
            });
            Assert.AreEqual(1, net.LastAppliedSequence);
            Assert.AreEqual(0, stub.SnapshotRequests);

            // Inject PlayerDisconnected with Sequence = 4 (gap over sequences 2 & 3!)
            stub.InjectPacket(new AuthoritativePacket
            {
                Sequence = 4,
                MatchId = "mp011_match",
                StateVersion = 1,
                Type = AuthoritativePacketType.PlayerDisconnected,
                Color = PlayerColor.Red,
                PlayerId = "host_p1"
            });

            Assert.Greater(stub.SnapshotRequests, 0,
                "MP-011: Sequence gap on PlayerDisconnected/SeatControlChanged must request authoritative SnapshotSync instead of silently jumping LastAppliedSequence.");
            Assert.AreEqual(1, net.LastAppliedSequence,
                "MP-011: LastAppliedSequence must not advance past missing packets on a control-packet gap.");

            // Malformed MatchSettled with null Snapshot must NEVER invoke OnAuthoritativeApplied
            bool appliedBadSettle = false;
            net.OnAuthoritativeApplied += p =>
            {
                if (p.Type == AuthoritativePacketType.MatchSettled) appliedBadSettle = true;
            };
            stub.InjectPacket(new AuthoritativePacket
            {
                Sequence = 2,
                MatchId = "mp011_match",
                StateVersion = 99,
                Type = AuthoritativePacketType.MatchSettled,
                Color = PlayerColor.Red,
                Snapshot = null
            });
            Assert.IsFalse(appliedBadSettle,
                "MP-011: Malformed MatchSettled without a validated snapshot must never propagate to UI/Victory.");
        }

        [Test]
        public void MP009_DeterministicRosterOrdering_PlacesHostFirst_UniqueColorsInPartial4PRoom_AndSanitizesNames()
        {
            var unsorted = new List<OnlineSeatRosterEntry>
            {
                new OnlineSeatRosterEntry { PlayerId = "guest_z", DisplayName = "<size=500>Hacker</size>", IsHost = false, IsReady = true, IsConnected = true },
                new OnlineSeatRosterEntry { PlayerId = "host_a",  DisplayName = "  <b>Boss</b>  ", IsHost = true,  IsReady = true, IsConnected = true }
            };

            var seats = MultiplayerSessionService.BuildDeterministicRosterSeats(unsorted, "host_a", roomCapacity: 4, matchStarted: false);
            Assert.AreEqual(2, seats.Count);
            Assert.AreEqual("host_a", seats[0].PlayerId, "MP-009: Host must always be Seat 0 regardless of UGS list order.");
            Assert.AreEqual("guest_z", seats[1].PlayerId);
            Assert.AreEqual(PlayerColor.Red, seats[0].Color);
            Assert.AreEqual(PlayerColor.Green, seats[1].Color, "MP-009: Seat 1 in a 4P lobby must be Green (matching capacity slot 1), preventing duplicate Yellow.");
            Assert.AreEqual("Boss", seats[0].DisplayName, "MP-010: TMP tags must be stripped from player display names.");
            Assert.AreEqual("Hacker", seats[1].DisplayName, "MP-010: TMP tags must be stripped from player display names.");
        }

        [Test]
        public void MP010_SanitizeDisplayName_StripsTmpTagsControlCharsAndCapsLength()
        {
            Assert.AreEqual("PlayerOne", OnlineProtocolVersion.SanitizeDisplayName("<size=999><color=#f00>PlayerOne</color></size>"));
            Assert.AreEqual("PLAYER", OnlineProtocolVersion.SanitizeDisplayName("   <sprite=0>   "));
            string longClean = OnlineProtocolVersion.SanitizeDisplayName("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789");
            Assert.LessOrEqual(longClean.Length, OnlineProtocolVersion.MaxDisplayNameLength);
        }

        [Test]
        public void MP014_SilentLocalMirrorCorruption_DetectedByStateHashMismatch_TriggersSnapshotResync()
        {
            var server = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp014_hash",
                deterministicSeed: 314);

            var guestTransport = new LocalMatchTransport(server, "guest_p2");
            try
            {
                var guestNet = new NetworkMatchManager();
                guestNet.BindTransport(guestTransport);
                Assert.IsTrue(guestNet.HasSyncedSnapshot);
                Assert.AreEqual(server.Engine.ComputeStateHash(), guestNet.LastVerifiedStateHash);

                int resyncsBefore = guestNet.SnapshotResyncCount;

                // Silently corrupt a token in Guest's LocalMirror without altering StateVersion (simulating silent desync!)
                guestNet.LocalMirror.FindPlayer(PlayerColor.Red).Tokens[0] = 22;
                Assert.AreNotEqual(server.Engine.ComputeStateHash(), guestNet.LocalMirror.ComputeStateHash());

                // Host executes valid Roll -> Guest applies Roll, detects StateHash mismatch, and auto-resyncs full snapshot!
                server.HandleClientCommand("host_p1",
                    GameCommand.CreateRoll("mp014_hash", server.Engine.TurnNumber, server.Engine.StateVersion, PlayerColor.Red, forcedDice: 4));

                Assert.Greater(guestNet.StateHashMismatchCount, 0,
                    "MP-014: Silent token divergence must be caught via StateHash mismatch on incremental packet.");
                Assert.Greater(guestNet.SnapshotResyncCount, resyncsBefore,
                    "MP-014: StateHash mismatch must trigger immediate authoritative SnapshotSync recovery.");
                Assert.AreEqual(-1, guestNet.LocalMirror.FindPlayer(PlayerColor.Red).Tokens[0],
                    "MP-014: Auto-resynced snapshot must heal the silently corrupted token back to authoritative yard (-1).");
                Assert.AreEqual(server.Engine.ComputeStateHash(), guestNet.LocalMirror.ComputeStateHash());
            }
            finally
            {
                guestTransport.Dispose();
            }
        }

        [Test]
        public void MP015_AuthoritativeSession_PreservesPerSeatRemoteTokenSkinsInSnapshot()
        {
            var server = new AuthoritativeLudoSession();
            var skins = new Dictionary<string, string>
            {
                ["host_p1"] = "crown",
                ["guest_p2"] = "gem"
            };
            server.CreateSession(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_p1", "Host", 0), ("guest_p2", "Guest", 1) },
                matchId: "mp015_skins",
                deterministicSeed: 15,
                allowAiFill: false,
                tokenSkinsByPlayer: skins);

            var snap = server.ExportAuthoritativeSnapshot();
            Assert.AreEqual("crown", snap.Players.Find(p => p.Color == PlayerColor.Red).TokenSkinId);
            Assert.AreEqual("gem", snap.Players.Find(p => p.Color == PlayerColor.Yellow).TokenSkinId);
        }

        private sealed class StubRecordingTransport : IMatchTransport
        {
            public string LocalPlayerId { get; }
            public bool IsConnected => true;
            public int SnapshotRequests { get; private set; }
            public int CommandsSent { get; private set; }

            public event System.Action<AuthoritativePacket> OnPacketReceived;
            public event System.Action<bool> OnTransportConnectivityChanged;
            public event System.Action OnHeartbeatReceived;

            public StubRecordingTransport(string localPlayerId) => LocalPlayerId = localPlayerId;

            public void InjectPacket(AuthoritativePacket pkt) => OnPacketReceived?.Invoke(pkt);
            public void TriggerHeartbeat() => OnHeartbeatReceived?.Invoke();
            public void TriggerConnectivity(bool c) => OnTransportConnectivityChanged?.Invoke(c);

            public void SendCommand(string senderPlayerId, GameCommand command) => CommandsSent++;
            public void RequestSnapshot(string senderPlayerId) => SnapshotRequests++;
        }
    }
}
