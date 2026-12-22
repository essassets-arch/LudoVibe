using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class PublicQuickMatchTests
    {
        [Test]
        public void BuildQuickMatchQueueKey_IncludesWireProtocolAndClampsCapacity()
        {
            Assert.AreEqual($"quick_v{OnlineProtocolVersion.WireProtocolVersion}_2p", MultiplayerSessionService.BuildQuickMatchQueueKey(2));
            Assert.AreEqual($"quick_v{OnlineProtocolVersion.WireProtocolVersion}_4p", MultiplayerSessionService.BuildQuickMatchQueueKey(4));
            Assert.AreEqual($"quick_v{OnlineProtocolVersion.WireProtocolVersion}_2p", MultiplayerSessionService.BuildQuickMatchQueueKey(1));
            Assert.AreEqual($"quick_v{OnlineProtocolVersion.WireProtocolVersion}_4p", MultiplayerSessionService.BuildQuickMatchQueueKey(8));
        }

        [Test]
        public void ClientRoomCodeAuthorization_EnforcesPrivateCodeAndPublicQuickMatchBoundaries()
        {
            // Private rooms strictly require exact room code; QUICK_MATCH token must be rejected.
            Assert.IsTrue(MultiplayerSessionService.IsClientRoomCodeAuthorized("AB12CD", "AB12CD", isPrivateSession: true, matchStarted: false));
            Assert.IsTrue(MultiplayerSessionService.IsClientRoomCodeAuthorized("ab12cd", "AB12CD", isPrivateSession: true, matchStarted: false));
            Assert.IsFalse(MultiplayerSessionService.IsClientRoomCodeAuthorized(
                MultiplayerSessionService.PublicQuickMatchPayloadToken, "AB12CD", isPrivateSession: true, matchStarted: false));
            Assert.IsFalse(MultiplayerSessionService.IsClientRoomCodeAuthorized("WRONG1", "AB12CD", isPrivateSession: true, matchStarted: false));

            // Public Quick Match pre-match allows QUICK_MATCH token or exact session code, never arbitrary wrong codes.
            Assert.IsTrue(MultiplayerSessionService.IsClientRoomCodeAuthorized(
                MultiplayerSessionService.PublicQuickMatchPayloadToken, "QM9988", isPrivateSession: false, matchStarted: false));
            Assert.IsTrue(MultiplayerSessionService.IsClientRoomCodeAuthorized("QM9988", "QM9988", isPrivateSession: false, matchStarted: false));
            Assert.IsFalse(MultiplayerSessionService.IsClientRoomCodeAuthorized("WRONG1", "QM9988", isPrivateSession: false, matchStarted: false));

            // Once match starts, reconnect must always present exact session code (not QUICK_MATCH).
            Assert.IsFalse(MultiplayerSessionService.IsClientRoomCodeAuthorized(
                MultiplayerSessionService.PublicQuickMatchPayloadToken, "QM9988", isPrivateSession: false, matchStarted: true));
            Assert.IsTrue(MultiplayerSessionService.IsClientRoomCodeAuthorized("QM9988", "QM9988", isPrivateSession: false, matchStarted: true));
        }

        [Test]
        public void AuthoritativeSession_AllowAiFill_SupportsMixedHumanAndBotQuickMatchAndTicksBots()
        {
            var session = new AuthoritativeLudoSession { AllowForcedDiceForTesting = true };
            var broadcasts = new List<AuthoritativePacket>();
            session.OnBroadcast += p => broadcasts.Add(p);

            // 2 real humans join a 4P Public Quick Match -> host fills remaining 2 seats with AI bots.
            session.CreateSession(
                new MatchSetupConfig { PlayerCount = 4, Mode = GameMode.LocalMultiplayer, IsPractice = true },
                new List<(string, string, int)> { ("host_1", "HostPlayer", 0), ("guest_2", "GuestPlayer", 1) },
                matchId: "qm_4p_mix",
                deterministicSeed: 42,
                allowAiFill: true);

            Assert.AreEqual(4, session.Engine.Players.Count);
            Assert.IsTrue(session.Engine.Players[0].IsHuman && !session.Engine.Players[0].IsBot);
            Assert.IsTrue(session.Engine.Players[1].IsHuman && !session.Engine.Players[1].IsBot);
            Assert.IsTrue(session.Engine.Players[2].IsBot && !session.Engine.Players[2].IsHuman);
            Assert.IsTrue(session.Engine.Players[3].IsBot && !session.Engine.Players[3].IsHuman);
            StringAssert.StartsWith("AI BOT", session.Engine.Players[2].Name);
            StringAssert.StartsWith("AI BOT", session.Engine.Players[3].Name);

            // Advance turns for Red (human 1) and Green (human 2) by rolling 2 (no token leaves yard -> turn advances to Yellow AI bot)
            var r1 = session.HandleClientCommand("host_1",
                GameCommand.CreateRoll("qm_4p_mix", session.Engine.TurnNumber, session.Engine.StateVersion, PlayerColor.Red, forcedDice: 2));
            Assert.AreEqual(AuthoritativePacketType.RollApplied, r1.Type);
            Assert.AreEqual(PlayerColor.Green, session.Engine.CurrentPlayer.Color);

            var r2 = session.HandleClientCommand("guest_2",
                GameCommand.CreateRoll("qm_4p_mix", session.Engine.TurnNumber, session.Engine.StateVersion, PlayerColor.Green, forcedDice: 2));
            Assert.AreEqual(AuthoritativePacketType.RollApplied, r2.Type);
            Assert.AreEqual(PlayerColor.Yellow, session.Engine.CurrentPlayer.Color);
            Assert.IsTrue(session.Engine.CurrentPlayer.IsBot);

            // TickServer must automatically roll for Yellow AI bot without human input!
            int beforeVer = session.Engine.StateVersion;
            session.TickServer(session.BotRollDelaySeconds + 0.1f);
            Assert.Greater(session.Engine.StateVersion, beforeVer, "Authoritative host must automatically execute turns for AI-filled Quick Match seats.");
        }

        [Test]
        public void AuthoritativeSession_PrivateMode_StillRejectsSingleHumanWhenAllowAiFillFalse()
        {
            var session = new AuthoritativeLudoSession();
            Assert.Throws<InvalidOperationException>(() =>
                session.CreateSession(
                    new MatchSetupConfig { PlayerCount = 2 },
                    new List<(string, string, int)> { ("solo_host", "Solo", 0) },
                    allowAiFill: false));
        }

        [Test]
        public void WireProtocol_RoundTripsPublicQuickMatchRosterFlag()
        {
            var roster = new OnlineLobbyRosterPayload
            {
                RoomCode = "PUB123",
                Capacity = 4,
                IsPublicQuickMatch = true,
                Seats = new List<OnlineSeatRosterEntry>
                {
                    new OnlineSeatRosterEntry { PlayerId = "p1", DisplayName = "Alice", Color = PlayerColor.Red, IsHost = true, IsReady = true, IsConnected = true }
                }
            };

            string wire = OnlineProtocolVersion.SerializeRoster(roster);
            Assert.IsTrue(OnlineProtocolVersion.ValidateAndDeserialize(wire, out var msg, out string err), err);
            Assert.AreEqual(OnlineWireKind.LobbyRoster, msg.Kind);

            var parsed = UnityEngine.JsonUtility.FromJson<OnlineLobbyRosterPayload>(msg.RosterJson);
            Assert.IsNotNull(parsed);
            Assert.IsTrue(parsed.IsPublicQuickMatch);
            Assert.AreEqual(4, parsed.Capacity);
            Assert.AreEqual("PUB123", parsed.RoomCode);
        }
    }
}
