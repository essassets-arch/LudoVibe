using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class GoogleAndGuestAuthTests
    {
        [Test]
        public void PkceAndState_GeneratesValidRfc7636S256Pair_AndRejectsCsrfStateMismatch()
        {
            GoogleOAuthCryptoHelper.GeneratePkcePair(out string verifier, out string challenge);
            Assert.GreaterOrEqual(verifier.Length, 43);
            Assert.GreaterOrEqual(challenge.Length, 43);
            Assert.AreNotEqual(verifier, challenge);
            StringAssert.DoesNotContain("+", verifier);
            StringAssert.DoesNotContain("/", verifier);
            StringAssert.DoesNotContain("=", verifier);

            string state = GoogleOAuthCryptoHelper.GenerateStateNonce();
            Assert.AreEqual(48, state.Length);

            string authUrl = GoogleOAuthCryptoHelper.BuildAuthorizationUrl("client-123", "http://127.0.0.1:5000/callback/", challenge, state);
            StringAssert.Contains("https://accounts.google.com/o/oauth2/v2/auth", authUrl);
            StringAssert.Contains("code_challenge_method=S256", authUrl);
            StringAssert.Contains("prompt=select_account", authUrl);

            // Valid callback passes
            Assert.IsTrue(GoogleOAuthCryptoHelper.TryParseCallbackQuery($"?state={state}&code=auth_code_xyz", state, out string code, out bool cancelled, out string err));
            Assert.AreEqual("auth_code_xyz", code);
            Assert.IsFalse(cancelled);

            // CSRF state mismatch rejected
            Assert.IsFalse(GoogleOAuthCryptoHelper.TryParseCallbackQuery("?state=forged_state&code=auth_code_xyz", state, out _, out _, out _));

            // User cancel detected cleanly
            Assert.IsFalse(GoogleOAuthCryptoHelper.TryParseCallbackQuery($"?state={state}&error=access_denied", state, out _, out bool wasCancelled, out _));
            Assert.IsTrue(wasCancelled);
        }

        [Test]
        public void JwtProfileExtractor_DecodesDisplayNameAndEmail_AndSanitizesTmpTags()
        {
            string payloadJson = "{\"given_name\":\"<b>Aarav</b>\",\"email\":\"aarav@example.com\",\"sub\":\"12345\"}";
            string b64Payload = GoogleOAuthCryptoHelper.Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
            string fakeJwt = $"eyJhbGciOiJSUzI1NiJ9.{b64Payload}.sig";

            Assert.IsTrue(GoogleOAuthCryptoHelper.TryExtractProfileFromIdToken(fakeJwt, out string name, out string email));
            Assert.AreEqual("Aarav", name);
            Assert.AreEqual("aarav@example.com", email);
        }

        [Test]
        public async Task SignInAsGuest_AuthenticatesSetsGuestAccountKindAndPersistsChoice()
        {
            var backend = new FakeAuthBackend();
            var google = new FakeGoogleProvider(configured: false);
            var svc = new UgsAuthenticationService(backend, google, usePlayerPrefs: false);

            Assert.IsTrue(svc.NeedsWelcomeChoice);
            var res = await svc.SignInAsGuestAsync();

            Assert.IsTrue(res.Succeeded);
            Assert.AreEqual(AuthAccountKind.Guest, res.AccountKind);
            Assert.AreEqual(AuthAccountKind.Guest, svc.AccountKind);
            Assert.IsTrue(svc.IsGuest);
            Assert.IsFalse(svc.IsGoogleLinked);
            Assert.IsTrue(svc.HasSavedAuthChoice);
            Assert.IsFalse(svc.NeedsWelcomeChoice);
            Assert.IsFalse(string.IsNullOrEmpty(svc.PlayerId));
        }

        [Test]
        public async Task SignInWithGoogle_ValidatesConfig_ExchangesTokenAndSetsGoogleAccountKind()
        {
            var backend = new FakeAuthBackend();
            var unconfigured = new FakeGoogleProvider(configured: false);
            var svcUnconfigured = new UgsAuthenticationService(backend, unconfigured, usePlayerPrefs: false);

            var failRes = await svcUnconfigured.SignInWithGoogleAsync();
            Assert.IsFalse(failRes.Succeeded);
            StringAssert.Contains("not set up", failRes.UserMessage);

            var configured = new FakeGoogleProvider(configured: true, token: "google_id_token_abc", name: "Riya", email: "riya@gmail.com");
            var svc = new UgsAuthenticationService(backend, configured, usePlayerPrefs: false);

            var okRes = await svc.SignInWithGoogleAsync();
            Assert.IsTrue(okRes.Succeeded);
            Assert.AreEqual(AuthAccountKind.Google, okRes.AccountKind);
            Assert.IsTrue(svc.IsGoogleLinked);
            Assert.AreEqual("Riya", okRes.SuggestedDisplayName);
            Assert.AreEqual("riya@gmail.com", svc.LinkedGoogleLabel);
            Assert.AreEqual("google_id_token_abc", backend.LastGoogleIdToken);
        }

        [Test]
        public async Task LinkGuestWithGoogle_UpgradesAccountInPlacePreservingPlayerId()
        {
            var backend = new FakeAuthBackend();
            var google = new FakeGoogleProvider(configured: true, token: "link_token_1", name: "Dev", email: "dev@gmail.com");
            var svc = new UgsAuthenticationService(backend, google, usePlayerPrefs: false);

            var guestRes = await svc.SignInAsGuestAsync();
            string originalGuestId = guestRes.PlayerId;
            Assert.IsTrue(svc.IsGuest);

            var linkRes = await svc.LinkGuestWithGoogleAsync();
            Assert.IsTrue(linkRes.Succeeded);
            Assert.AreEqual(AuthAccountKind.Google, svc.AccountKind);
            Assert.AreEqual(originalGuestId, svc.PlayerId, "Linking Guest -> Google must keep the exact same PlayerId and progress.");
            Assert.AreEqual(1, backend.LinkCalls);
        }

        [Test]
        public async Task LinkGuestWithGoogle_HandlesAlreadyLinkedConflict_AndSwitchesCleanly()
        {
            var backend = new FakeAuthBackend { SimulateAlreadyLinkedOnLink = true };
            var google = new FakeGoogleProvider(configured: true, token: "existing_google_tok", name: "Kiran", email: "kiran@gmail.com");
            var svc = new UgsAuthenticationService(backend, google, usePlayerPrefs: false);

            await svc.SignInAsGuestAsync();
            var conflict = await svc.LinkGuestWithGoogleAsync();

            Assert.IsFalse(conflict.Succeeded);
            Assert.IsTrue(conflict.AccountAlreadyLinked);
            Assert.AreEqual("existing_google_tok", conflict.PendingGoogleIdToken);

            // User confirms switching to their existing Google account
            var switched = await svc.SwitchToExistingGoogleAccountAsync(conflict.PendingGoogleIdToken, conflict.SuggestedDisplayName, conflict.Email);
            Assert.IsTrue(switched.Succeeded);
            Assert.AreEqual(AuthAccountKind.Google, svc.AccountKind);
            Assert.AreEqual("google_player_existing", svc.PlayerId);
        }

        [Test]
        public async Task SignOut_BlocksAccidentalGuestCredentialLoss_AllowsGoogleAndConfirmedGuestSignOut()
        {
            var backend = new FakeAuthBackend();
            var google = new FakeGoogleProvider(configured: true, token: "tok_ok", name: "Sam", email: "sam@gmail.com");
            var svc = new UgsAuthenticationService(backend, google, usePlayerPrefs: false);

            await svc.SignInAsGuestAsync();
            // Unconfirmed sign-out on Guest must be refused to prevent accidental permanent account loss
            Assert.IsFalse(svc.SignOut(allowGuestCredentialClear: false));
            Assert.IsTrue(svc.IsSignedIn);

            // Confirmed Guest sign-out succeeds
            Assert.IsTrue(svc.SignOut(allowGuestCredentialClear: true));
            Assert.IsFalse(svc.IsSignedIn);
            Assert.AreEqual(AuthAccountKind.SignedOut, svc.AccountKind);

            // Google-linked account signs out cleanly without requiring Guest warning override
            await svc.SignInWithGoogleAsync();
            Assert.IsTrue(svc.SignOut(allowGuestCredentialClear: false));
            Assert.IsFalse(svc.IsSignedIn);
            Assert.AreEqual(AuthAccountKind.SignedOut, svc.AccountKind);
        }

        [Test]
        public async Task DeleteAccount_DeletesCloudSaveBeforeAuthAccount_AndResetsState()
        {
            var backend = new FakeAuthBackend();
            var google = new FakeGoogleProvider(configured: true, token: "del_tok", name: "Alex", email: "alex@gmail.com");
            var svc = new UgsAuthenticationService(backend, google, usePlayerPrefs: false);

            await svc.SignInWithGoogleAsync();
            var delRes = await svc.DeleteAccountAsync();

            Assert.IsTrue(delRes.Succeeded);
            Assert.AreEqual(1, backend.DeleteCalls);
            Assert.IsFalse(svc.IsSignedIn);
            Assert.AreEqual(AuthAccountKind.SignedOut, svc.AccountKind);
            Assert.AreEqual(string.Empty, svc.LinkedGoogleLabel);
            Assert.IsFalse(svc.HasSavedAuthChoice);
        }

        private sealed class FakeGoogleProvider : IGoogleTokenProvider
        {
            public bool IsConfigured { get; }
            private readonly string _token;
            private readonly string _name;
            private readonly string _email;

            public FakeGoogleProvider(bool configured, string token = null, string name = null, string email = null)
            {
                IsConfigured = configured;
                _token = token;
                _name = name;
                _email = email;
            }

            public Task<GoogleTokenResult> AcquireIdTokenAsync(CancellationToken ct = default)
            {
                if (!IsConfigured) return Task.FromResult(GoogleTokenResult.Fail("Not configured."));
                return Task.FromResult(GoogleTokenResult.Success(_token, _name, _email));
            }
        }

        private sealed class FakeAuthBackend : IUgsAuthBackend
        {
            public bool IsInitialized { get; private set; }
            public bool IsSignedIn { get; private set; }
            public bool SessionTokenExists { get; private set; }
            public string PlayerId { get; private set; } = string.Empty;
            public bool HasGoogle { get; private set; }
            public string LastGoogleIdToken { get; private set; } = string.Empty;
            public int LinkCalls { get; private set; }
            public int DeleteCalls { get; private set; }
            public bool SimulateAlreadyLinkedOnLink { get; set; }

            public Task EnsureInitializedAsync()
            {
                IsInitialized = true;
                return Task.CompletedTask;
            }

            public Task SignInAnonymouslyAsync()
            {
                IsSignedIn = true;
                SessionTokenExists = true;
                if (string.IsNullOrEmpty(PlayerId)) PlayerId = "guest_player_001";
                return Task.CompletedTask;
            }

            public Task SignInWithGoogleAsync(string idToken)
            {
                IsSignedIn = true;
                SessionTokenExists = true;
                HasGoogle = true;
                LastGoogleIdToken = idToken;
                PlayerId = SimulateAlreadyLinkedOnLink ? "google_player_existing" : "google_player_001";
                return Task.CompletedTask;
            }

            public Task<AuthBackendLinkOutcome> LinkWithGoogleAsync(string idToken)
            {
                LinkCalls++;
                if (SimulateAlreadyLinkedOnLink)
                    return Task.FromResult(AuthBackendLinkOutcome.AlreadyLinked);
                HasGoogle = true;
                LastGoogleIdToken = idToken;
                return Task.FromResult(AuthBackendLinkOutcome.Linked);
            }

            public Task<bool> HasGoogleIdentityAsync() => Task.FromResult(HasGoogle);

            public void SignOut(bool clearCredentials)
            {
                IsSignedIn = false;
                if (clearCredentials)
                {
                    SessionTokenExists = false;
                    HasGoogle = false;
                    PlayerId = string.Empty;
                }
            }

            public Task DeleteCloudSaveAndAccountAsync()
            {
                DeleteCalls++;
                SignOut(clearCredentials: true);
                return Task.CompletedTask;
            }
        }
    }
}
