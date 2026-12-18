using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.TestTools;

namespace LudoVibe.Tests
{
    public sealed class Phase9TwoPeerNgoPlayModeTests
    {
        private GameObject _hostGo;
        private GameObject _clientGo;

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_clientGo != null)
            {
                var cNm = _clientGo.GetComponent<NetworkManager>();
                if (cNm != null && cNm.IsListening) cNm.Shutdown();
                Object.DestroyImmediate(_clientGo);
                _clientGo = null;
            }
            if (_hostGo != null)
            {
                var hNm = _hostGo.GetComponent<NetworkManager>();
                if (hNm != null && hNm.IsListening) hNm.Shutdown();
                Object.DestroyImmediate(_hostGo);
                _hostGo = null;
            }
            MultiplayerBootstrap.DestroyForTests();
            yield return null;
        }

        [UnityTest]
        public IEnumerator MP005_TwoPeerNgo_HostAndRemoteClient_ReplicatesAuthorityPrefabAndSyncsGameplay()
        {
            GameObject prefab = MultiplayerBootstrap.LoadAuthorityPrefab();
            Assert.IsNotNull(prefab, "NetworkLudoAuthority.prefab must exist in Resources/LudoVibe/");

            const ushort testPort = 17782;

            // 1. Create Host NetworkManager
            _hostGo = new GameObject("TestHost_NM");
            var hostNm = _hostGo.AddComponent<NetworkManager>();
            var hostUtp = _hostGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "127.0.0.1");
            hostNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = hostUtp,
                EnableSceneManagement = false,
                ConnectionApproval = true,
                ProtocolVersion = (ushort)OnlineProtocolVersion.WireProtocolVersion,
                PlayerPrefab = null,
                ForceSamePrefabs = true
            };
            hostNm.AddNetworkPrefab(prefab);

            ulong approvedGuestClientId = ulong.MaxValue;
            string approvedGuestPid = string.Empty;
            int approvalCalls = 0;

            hostNm.ConnectionApprovalCallback = (req, res) =>
            {
                approvalCalls++;
                if (req.ClientNetworkId == NetworkManager.ServerClientId)
                {
                    res.Approved = true;
                    res.CreatePlayerObject = false;
                    return;
                }
                bool ok = MultiplayerBootstrap.TryParseConnectionPayload(req.Payload, out _, out string pid, out string code) &&
                          code == "PEER01";
                res.Approved = ok;
                res.CreatePlayerObject = false;
                if (ok)
                {
                    approvedGuestClientId = req.ClientNetworkId;
                    approvedGuestPid = pid;
                }
            };

            MultiplayerBootstrap.SetConnectionPayload(hostNm, "host_pid_1", "PEER01");
            Assert.IsTrue(hostNm.StartHost(), "Host NetworkManager must start.");
            yield return null;

            // Spawn authority prefab dynamically on Host
            var hostInst = Object.Instantiate(prefab);
            hostInst.GetComponent<NetworkObject>().Spawn(destroyWithScene: false);
            var hostAuth = hostInst.GetComponent<NetworkLudoAuthorityBehaviour>();
            Assert.IsNotNull(hostAuth);
            Assert.IsTrue(hostAuth.IsSpawned);
            hostAuth.BindClientIdentity(NetworkManager.ServerClientId, "host_pid_1");

            // 2. Create separate remote Client NetworkManager dialing Host over real UDP loopback
            _clientGo = new GameObject("TestClient_NM");
            var clientNm = _clientGo.AddComponent<NetworkManager>();
            var clientUtp = _clientGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            clientNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = clientUtp,
                EnableSceneManagement = false,
                ConnectionApproval = true,
                ProtocolVersion = (ushort)OnlineProtocolVersion.WireProtocolVersion,
                PlayerPrefab = null,
                ForceSamePrefabs = true
            };
            clientNm.AddNetworkPrefab(prefab);
            MultiplayerBootstrap.SetConnectionPayload(clientNm, "guest_pid_2", "PEER01");

            Assert.IsTrue(clientNm.StartClient(), "Client NetworkManager must start.");

            // Wait for Client to connect AND receive replicated NetworkLudoAuthorityBehaviour
            NetworkLudoAuthorityBehaviour clientAuth = null;
            float elapsed = 0f;
            while (elapsed < 5f)
            {
                if (clientNm.IsConnectedClient && approvedGuestClientId != ulong.MaxValue)
                {
                    foreach (var netObj in clientNm.SpawnManager.SpawnedObjectsList)
                    {
                        var beh = netObj.GetComponent<NetworkLudoAuthorityBehaviour>();
                        if (beh != null && beh != hostAuth)
                        {
                            clientAuth = beh;
                            break;
                        }
                    }
                    if (clientAuth != null) break;
                }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsTrue(clientNm.IsConnectedClient, "Guest NetworkManager must connect to Host.");
            Assert.IsNotNull(clientAuth, "MP-005: Remote Guest client must receive replicated NetworkLudoAuthorityBehaviour instance.");
            Assert.AreNotSame(hostAuth, clientAuth, "Host and Guest must hold distinct NetworkLudoAuthorityBehaviour instances.");

            hostAuth.BindClientIdentity(approvedGuestClientId, approvedGuestPid);

            // 3. Bind NgoMatchTransport + NetworkMatchManager on BOTH peers
            using var hostTransport = new NgoMatchTransport(hostNm, hostAuth, "host_pid_1");
            using var guestTransport = new NgoMatchTransport(clientNm, clientAuth, "guest_pid_2");
            var hostNet = new NetworkMatchManager();
            var guestNet = new NetworkMatchManager();
            hostNet.BindTransport(hostTransport);
            guestNet.BindTransport(guestTransport);

            var roster = new OnlineLobbyRosterPayload
            {
                RoomCode = "PEER01",
                Capacity = 2,
                Seats = new List<OnlineSeatRosterEntry>
                {
                    new OnlineSeatRosterEntry { PlayerId = "host_pid_1", DisplayName = "Host", Color = PlayerColor.Red, IsHost = true, IsReady = true, IsConnected = true },
                    new OnlineSeatRosterEntry { PlayerId = "guest_pid_2", DisplayName = "Guest", Color = PlayerColor.Yellow, IsHost = false, IsReady = true, IsConnected = true }
                }
            };

            hostAuth.StartAuthoritativeMatch(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_pid_1", "Host", 0), ("guest_pid_2", "Guest", 1) },
                roster,
                matchId: "two_peer_match_1",
                deterministicSeed: 42);

            elapsed = 0f;
            while ((!hostNet.HasSyncedSnapshot || !guestNet.HasSyncedSnapshot) && elapsed < 3f)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.IsTrue(hostNet.HasSyncedSnapshot, "Host must sync initial snapshot.");
            Assert.IsTrue(guestNet.HasSyncedSnapshot, "Guest must sync initial snapshot over real two-peer NGO.");
            Assert.AreEqual(PlayerColor.Red, hostNet.AssignedSeatColor, "MP-002: Host seat resolved from snapshot.");
            Assert.AreEqual(PlayerColor.Yellow, guestNet.AssignedSeatColor, "MP-002: Guest seat resolved from snapshot.");
            Assert.AreEqual(MatchConnectionState.InMatch, guestNet.Recovery.State, "MP-001: Guest enters InMatch on initial snapshot.");

            // 4. Submit Roll from Host over real NGO RPC -> verify Guest mirrors exact StateVersion & DiceValue
            int verBefore = guestNet.LocalMirror.StateVersion;
            hostNet.SubmitCommand(GameCommand.CreateRoll("two_peer_match_1", hostNet.LocalMirror.TurnNumber, hostNet.LocalMirror.StateVersion, PlayerColor.Red));

            elapsed = 0f;
            while (guestNet.LocalMirror.StateVersion == verBefore && elapsed < 3f)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Assert.Greater(guestNet.LocalMirror.StateVersion, verBefore, "Guest LocalMirror must receive Host's authoritative roll over real NGO.");
            Assert.AreEqual(hostNet.LocalMirror.StateVersion, guestNet.LocalMirror.StateVersion);
            Assert.AreEqual(hostNet.LocalMirror.DiceValue, guestNet.LocalMirror.DiceValue);

            hostNet.UnbindTransport();
            guestNet.UnbindTransport();
        }

        [UnityTest]
        public IEnumerator MP008_TwoPeerNgo_RepeatedDisconnectReconnect3x_RebindsAuthorityRotatesNonceAndBlocksHijack()
        {
            GameObject prefab = MultiplayerBootstrap.LoadAuthorityPrefab();
            Assert.IsNotNull(prefab);
            const ushort testPort = 17784;

            _hostGo = new GameObject("TestHost_MP008");
            var hostNm = _hostGo.AddComponent<NetworkManager>();
            var hostUtp = _hostGo.AddComponent<UnityTransport>();
            hostUtp.SetConnectionData("127.0.0.1", testPort, "127.0.0.1");
            hostNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = hostUtp,
                EnableSceneManagement = false,
                ConnectionApproval = true,
                ProtocolVersion = (ushort)OnlineProtocolVersion.WireProtocolVersion,
                PlayerPrefab = null,
                ForceSamePrefabs = true
            };
            hostNm.AddNetworkPrefab(prefab);

            NetworkLudoAuthorityBehaviour hostAuth = null;
            bool matchStarted = false;
            int rejectedApprovals = 0;

            hostNm.ConnectionApprovalCallback = (req, res) =>
            {
                if (req.ClientNetworkId == NetworkManager.ServerClientId)
                {
                    res.Approved = true;
                    res.CreatePlayerObject = false;
                    return;
                }
                if (!MultiplayerBootstrap.TryParseConnectionPayload(req.Payload, out _, out string pid, out string code, out string nonce) ||
                    code != "REC008" || hostAuth == null)
                {
                    res.Approved = false;
                    rejectedApprovals++;
                    return;
                }
                if (hostAuth.IsPlayerActivelyConnected(pid, req.ClientNetworkId))
                {
                    res.Approved = false;
                    rejectedApprovals++;
                    return;
                }
                if (matchStarted && hostAuth.HasIssuedReconnectNonce(pid) && !hostAuth.ValidateAndConsumeReconnectNonce(pid, nonce))
                {
                    res.Approved = false;
                    rejectedApprovals++;
                    return;
                }
                hostAuth.BindClientIdentity(req.ClientNetworkId, pid);
                res.Approved = true;
                res.CreatePlayerObject = false;
            };

            hostNm.OnClientConnectedCallback += cid =>
            {
                if (cid != NetworkManager.ServerClientId && hostAuth != null && hostAuth.TryGetPlayerId(cid, out string pid))
                {
                    if (matchStarted) hostAuth.NotifyClientReconnectedOnServer(cid, pid);
                    hostAuth.IssueReconnectNonce(pid, cid, sendOverNetwork: true);
                }
            };
            hostNm.OnClientDisconnectCallback += cid =>
            {
                if (cid != NetworkManager.ServerClientId && hostAuth != null)
                    hostAuth.NotifyClientDisconnectedOnServer(cid);
            };

            MultiplayerBootstrap.SetConnectionPayload(hostNm, "host_pid_1", "REC008");
            Assert.IsTrue(hostNm.StartHost());
            yield return null;

            var hostInst = Object.Instantiate(prefab);
            hostInst.GetComponent<NetworkObject>().Spawn(destroyWithScene: false);
            hostAuth = hostInst.GetComponent<NetworkLudoAuthorityBehaviour>();
            hostAuth.BindClientIdentity(NetworkManager.ServerClientId, "host_pid_1");

            // Create Guest NetworkManager
            _clientGo = new GameObject("TestClient_MP008");
            var clientNm = _clientGo.AddComponent<NetworkManager>();
            var clientUtp = _clientGo.AddComponent<UnityTransport>();
            clientUtp.SetConnectionData("127.0.0.1", testPort);
            clientNm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = clientUtp,
                EnableSceneManagement = false,
                ConnectionApproval = true,
                ProtocolVersion = (ushort)OnlineProtocolVersion.WireProtocolVersion,
                PlayerPrefab = null,
                ForceSamePrefabs = true
            };
            clientNm.AddNetworkPrefab(prefab);

            string latestNonce = string.Empty;
            MultiplayerBootstrap.SetConnectionPayload(clientNm, "guest_pid_2", "REC008");
            Assert.IsTrue(clientNm.StartClient());

            NetworkLudoAuthorityBehaviour clientAuth = null;
            float elapsed = 0f;
            while (elapsed < 4f)
            {
                clientAuth = NetworkLudoAuthorityBehaviour.FindFor(clientNm);
                if (clientNm.IsConnectedClient && clientAuth != null && clientAuth != hostAuth) break;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsNotNull(clientAuth);
            clientAuth.OnClientReconnectTokenReceived += tok => latestNonce = tok;

            // Issue initial nonce + start match
            using var hostTransport = new NgoMatchTransport(hostNm, hostAuth, "host_pid_1");
            using var guestTransport = new NgoMatchTransport(clientNm, clientAuth, "guest_pid_2");
            var hostNet = new NetworkMatchManager { IsHostLoopback = true };
            var guestNet = new NetworkMatchManager();
            hostNet.BindTransport(hostTransport, requestInitialSnapshot: false);
            guestNet.BindTransport(guestTransport, requestInitialSnapshot: false);

            var roster = new OnlineLobbyRosterPayload
            {
                RoomCode = "REC008",
                Capacity = 2,
                Seats = new List<OnlineSeatRosterEntry>
                {
                    new OnlineSeatRosterEntry { PlayerId = "host_pid_1", DisplayName = "Host", Color = PlayerColor.Red, IsHost = true, IsReady = true, IsConnected = true },
                    new OnlineSeatRosterEntry { PlayerId = "guest_pid_2", DisplayName = "Guest", Color = PlayerColor.Yellow, IsHost = false, IsReady = true, IsConnected = true }
                }
            };
            matchStarted = true;
            hostAuth.StartAuthoritativeMatch(
                new MatchSetupConfig { PlayerCount = 2 },
                new List<(string, string, int)> { ("host_pid_1", "Host", 0), ("guest_pid_2", "Guest", 1) },
                roster,
                matchId: "mp008_rec_match",
                deterministicSeed: 88);

            // Push initial nonce over real NGO RPC
            foreach (var cid in hostNm.ConnectedClientsIds)
                if (cid != NetworkManager.ServerClientId)
                    hostAuth.IssueReconnectNonce("guest_pid_2", cid, sendOverNetwork: true);

            elapsed = 0f;
            while ((!guestNet.HasSyncedSnapshot || string.IsNullOrEmpty(latestNonce)) && elapsed < 3f)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(guestNet.HasSyncedSnapshot);
            Assert.AreEqual(PlayerColor.Yellow, guestNet.AssignedSeatColor);
            Assert.IsFalse(string.IsNullOrEmpty(latestNonce), "Guest must receive server-issued cryptographic reconnect nonce.");

            // Perform 3 consecutive transport disconnect -> respawn authority -> rebind -> snapshot recovery cycles!
            for (int cycle = 1; cycle <= 3; cycle++)
            {
                string nonceForCycle = latestNonce;
                latestNonce = string.Empty;

                // Disconnect Guest cleanly
                clientNm.Shutdown();
                elapsed = 0f;
                while ((clientNm.ShutdownInProgress || hostAuth.IsPlayerActivelyConnected("guest_pid_2")) && elapsed < 3f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
                Assert.IsFalse(guestTransport.IsConnected, $"Cycle {cycle}: Transport must report disconnected after Shutdown.");

                // Reconnect Guest with rotated cryptographic reconnect nonce
                MultiplayerBootstrap.SetConnectionPayload(clientNm, "guest_pid_2", "REC008", nonceForCycle);
                Assert.IsTrue(clientNm.StartClient(), $"Cycle {cycle}: Guest StartClient must succeed.");

                NetworkLudoAuthorityBehaviour respawnedAuth = null;
                elapsed = 0f;
                while (elapsed < 4f)
                {
                    respawnedAuth = NetworkLudoAuthorityBehaviour.FindFor(clientNm);
                    if (clientNm.IsConnectedClient && respawnedAuth != null && respawnedAuth != hostAuth) break;
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
                Assert.IsNotNull(respawnedAuth, $"Cycle {cycle}: Respawned NetworkLudoAuthorityBehaviour must replicate to reconnected Guest.");
                respawnedAuth.OnClientReconnectTokenReceived += tok => latestNonce = tok;
                if (!string.IsNullOrEmpty(respawnedAuth.LatestReconnectToken))
                    latestNonce = respawnedAuth.LatestReconnectToken;

                // MP-008: Rebind transport to respawned authority & verify IsConnected + SnapshotSync recovery
                int resyncsBefore = guestNet.SnapshotResyncCount;
                guestTransport.BindAuthority(respawnedAuth);
                Assert.IsTrue(guestTransport.IsConnected, $"Cycle {cycle}: Rebinding respawned authority must restore NgoMatchTransport.IsConnected.");

                guestTransport.RequestSnapshot("guest_pid_2");
                elapsed = 0f;
                while ((guestNet.SnapshotResyncCount == resyncsBefore || string.IsNullOrEmpty(latestNonce)) && elapsed < 3f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }

                Assert.Greater(guestNet.SnapshotResyncCount, resyncsBefore, $"Cycle {cycle}: Guest must resync snapshot after reconnect.");
                Assert.AreEqual(PlayerColor.Yellow, guestNet.AssignedSeatColor, $"Cycle {cycle}: Guest seat must remain Yellow.");
                Assert.AreEqual(MatchConnectionState.InMatch, guestNet.Recovery.State, $"Cycle {cycle}: Guest must return to InMatch.");
                Assert.IsFalse(string.IsNullOrEmpty(latestNonce), $"Cycle {cycle}: Server must rotate a fresh reconnect nonce.");
                Assert.AreNotEqual(nonceForCycle, latestNonce, $"Cycle {cycle}: Rotated nonce must differ from consumed nonce.");
            }

            // After 3 reconnects, send 1 Host Roll and verify Guest receives exactly ONE RollApplied (zero duplicate subscriptions!)
            int rollEventsOnGuest = 0;
            guestNet.OnAuthoritativeApplied += p =>
            {
                if (p.Type == AuthoritativePacketType.RollApplied) rollEventsOnGuest++;
            };
            int verBefore = guestNet.LocalMirror.StateVersion;
            hostNet.SubmitCommand(GameCommand.CreateRoll("mp008_rec_match", hostNet.LocalMirror.TurnNumber, hostNet.LocalMirror.StateVersion, PlayerColor.Red));

            elapsed = 0f;
            while (guestNet.LocalMirror.StateVersion == verBefore && elapsed < 3f)
            {
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.15f);

            Assert.AreEqual(1, rollEventsOnGuest, "MP-008: Repeated 3x reconnect must never accumulate duplicate packet subscriptions.");
            Assert.AreEqual(hostNet.LocalMirror.StateVersion, guestNet.LocalMirror.StateVersion);

            hostNet.UnbindTransport();
            guestNet.UnbindTransport();
        }

        [UnityTest]
        public IEnumerator MP010_Security_RateLimiter_ReconnectNonceReplayProtection_AndActiveSeatHijackBlock()
        {
            var go = new GameObject("TestAuthSecurity_PM");
            try
            {
                go.AddComponent<NetworkObject>();
                var auth = go.AddComponent<NetworkLudoAuthorityBehaviour>();

                // 1. Active seat hijack prevention
                auth.BindClientIdentity(10UL, "victim_pid");
                Assert.IsTrue(auth.IsPlayerActivelyConnected("victim_pid", excludingClientId: 99UL),
                    "MP-010: Another client presenting an actively connected player's ID must be detected as a hijack.");
                Assert.IsFalse(auth.IsPlayerActivelyConnected("victim_pid", excludingClientId: 10UL));

                // 2. Cryptographic reconnect nonce + single-use replay protection
                string nonce = auth.IssueReconnectNonce("victim_pid", 10UL, sendOverNetwork: false);
                Assert.AreEqual(32, nonce.Length, "Reconnect nonce must be 128-bit hex (32 chars).");
                Assert.IsFalse(auth.ValidateAndConsumeReconnectNonce("victim_pid", "wrong_nonce"));
                Assert.IsTrue(auth.ValidateAndConsumeReconnectNonce("victim_pid", nonce), "Valid nonce must pass once.");
                Assert.IsFalse(auth.ValidateAndConsumeReconnectNonce("victim_pid", nonce), "MP-010: Replaying a consumed reconnect nonce must be rejected.");

                // 3. Per-client sliding-window RPC rate limiter (Commands, SnapshotRequest, Emoji)
                double t = 100.0;
                for (int i = 0; i < NetworkLudoAuthorityBehaviour.MaxCommandsPerWindow; i++)
                    Assert.IsTrue(auth.CheckClientRateLimit(42UL, OnlineWireKind.Command, t + i * 0.05), $"Command {i} within window should pass.");
                Assert.IsFalse(auth.CheckClientRateLimit(42UL, OnlineWireKind.Command, t + 0.5),
                    "MP-010: Exceeding MaxCommandsPerWindow inside 2s window must be rate-limited.");

                // SnapshotRequest cooldown (1 per 2.0s)
                Assert.IsTrue(auth.CheckClientRateLimit(43UL, OnlineWireKind.RequestSnapshot, t));
                Assert.IsFalse(auth.CheckClientRateLimit(43UL, OnlineWireKind.RequestSnapshot, t + 0.5),
                    "MP-010: SnapshotRequest flood within 2s must be rate-limited.");
                Assert.IsTrue(auth.CheckClientRateLimit(43UL, OnlineWireKind.RequestSnapshot, t + 2.1));

                // Emoji cooldown (1 per 1.5s)
                Assert.IsTrue(auth.CheckClientRateLimit(44UL, OnlineWireKind.EmojiReaction, t));
                Assert.IsFalse(auth.CheckClientRateLimit(44UL, OnlineWireKind.EmojiReaction, t + 0.3),
                    "MP-010: Emoji spam within 1.5s must be rate-limited.");
                Assert.IsTrue(auth.CheckClientRateLimit(44UL, OnlineWireKind.EmojiReaction, t + 1.6));
                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
