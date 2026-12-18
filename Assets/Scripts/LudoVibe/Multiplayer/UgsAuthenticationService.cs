using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

namespace LudoVibe
{
    public enum AuthAccountKind
    {
        SignedOut = 0,
        Guest = 1,
        Google = 2
    }

    public readonly struct AuthEnsureResult
    {
        public readonly bool Succeeded;
        public readonly string PlayerId;
        public readonly string FailureReason;

        public AuthEnsureResult(bool succeeded, string playerId, string failureReason)
        {
            Succeeded = succeeded;
            PlayerId = playerId ?? string.Empty;
            FailureReason = failureReason ?? string.Empty;
        }
    }

    public readonly struct AuthActionResult
    {
        public readonly bool Succeeded;
        public readonly bool Cancelled;
        public readonly bool AccountAlreadyLinked;
        public readonly AuthAccountKind AccountKind;
        public readonly string PlayerId;
        public readonly string SuggestedDisplayName;
        public readonly string Email;
        public readonly string UserMessage;
        public readonly string PendingGoogleIdToken;

        public AuthActionResult(
            bool succeeded,
            bool cancelled,
            bool accountAlreadyLinked,
            AuthAccountKind accountKind,
            string playerId,
            string suggestedDisplayName,
            string email,
            string userMessage,
            string pendingGoogleIdToken = null)
        {
            Succeeded = succeeded;
            Cancelled = cancelled;
            AccountAlreadyLinked = accountAlreadyLinked;
            AccountKind = accountKind;
            PlayerId = playerId ?? string.Empty;
            SuggestedDisplayName = suggestedDisplayName ?? string.Empty;
            Email = email ?? string.Empty;
            UserMessage = userMessage ?? string.Empty;
            PendingGoogleIdToken = pendingGoogleIdToken ?? string.Empty;
        }

        public static AuthActionResult Ok(AuthAccountKind kind, string playerId, string msg, string suggestedName = null, string email = null)
            => new AuthActionResult(true, false, false, kind, playerId, suggestedName, email, msg);

        public static AuthActionResult Cancel(AuthAccountKind currentKind, string msg = "Sign-in was cancelled.")
            => new AuthActionResult(false, true, false, currentKind, string.Empty, string.Empty, string.Empty, msg);

        public static AuthActionResult AlreadyLinkedConflict(string idToken, string suggestedName, string email)
            => new AuthActionResult(
                false, false, true, AuthAccountKind.Guest, string.Empty, suggestedName, email,
                "This Google account is already linked to another Ludo Vibe profile. Switch to that Google account instead?",
                idToken);

        public static AuthActionResult Fail(AuthAccountKind currentKind, string msg)
            => new AuthActionResult(false, false, false, currentKind, string.Empty, string.Empty, string.Empty, msg);
    }

    public enum AuthBackendLinkOutcome
    {
        Linked = 0,
        AlreadyLinked = 1
    }

    /// <summary>
    /// Low-level auth service seam backed by Unity.Services.Authentication in production
    /// and injectable in automated EditMode/PlayMode tests.
    /// </summary>
    public interface IUgsAuthBackend
    {
        bool IsInitialized { get; }
        bool IsSignedIn { get; }
        bool SessionTokenExists { get; }
        string PlayerId { get; }
        Task EnsureInitializedAsync();
        Task SignInAnonymouslyAsync();
        Task SignInWithGoogleAsync(string idToken);
        Task<AuthBackendLinkOutcome> LinkWithGoogleAsync(string idToken);
        Task<bool> HasGoogleIdentityAsync();
        void SignOut(bool clearCredentials);
        Task DeleteCloudSaveAndAccountAsync();
    }

    public sealed class UnityUgsAuthBackend : IUgsAuthBackend
    {
        public bool IsInitialized => UnityServices.State == ServicesInitializationState.Initialized;

        public bool IsSignedIn
        {
            get
            {
                try { return IsInitialized && AuthenticationService.Instance.IsSignedIn; }
                catch { return false; }
            }
        }

        public bool SessionTokenExists
        {
            get
            {
                try { return IsInitialized && AuthenticationService.Instance.SessionTokenExists; }
                catch { return false; }
            }
        }

        public string PlayerId
        {
            get
            {
                if (!IsSignedIn) return string.Empty;
                try { return AuthenticationService.Instance.PlayerId ?? string.Empty; }
                catch { return string.Empty; }
            }
        }

        public async Task EnsureInitializedAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                await UnityServices.InitializeAsync();
            }
            else
            {
                int waitMs = 0;
                while (UnityServices.State == ServicesInitializationState.Initializing && waitMs < 6000)
                {
                    await Task.Delay(50);
                    waitMs += 50;
                }
            }
        }

        public Task SignInAnonymouslyAsync() => AuthenticationService.Instance.SignInAnonymouslyAsync();

        public Task SignInWithGoogleAsync(string idToken) => AuthenticationService.Instance.SignInWithGoogleAsync(idToken);

        public async Task<AuthBackendLinkOutcome> LinkWithGoogleAsync(string idToken)
        {
            try
            {
                await AuthenticationService.Instance.LinkWithGoogleAsync(idToken);
                return AuthBackendLinkOutcome.Linked;
            }
            catch (AuthenticationException ex) when (ex.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked)
            {
                return AuthBackendLinkOutcome.AlreadyLinked;
            }
        }

        public async Task<bool> HasGoogleIdentityAsync()
        {
            if (!IsSignedIn) return false;
            try
            {
                var info = await AuthenticationService.Instance.GetPlayerInfoAsync();
                if (info == null) return false;
                if (!string.IsNullOrEmpty(info.GetGoogleId())) return true;
                if (info.Identities != null)
                {
                    for (int i = 0; i < info.Identities.Count; i++)
                    {
                        if (string.Equals(info.Identities[i].TypeId, "google.com", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public void SignOut(bool clearCredentials)
        {
            if (!IsInitialized) return;
            AuthenticationService.Instance.SignOut(clearCredentials);
        }

        public async Task DeleteCloudSaveAndAccountAsync()
        {
            await PlayerSave.DeleteAllAsync();
            await AuthenticationService.Instance.DeleteAccountAsync();
        }
    }

    /// <summary>
    /// Single-flight authentication coordinator supporting Google Sign-In OAuth 2.0, Play as Guest,
    /// Guest-to-Google account linking (preserving progress), safe Sign Out, and compliant Account Deletion.
    /// </summary>
    public sealed class UgsAuthenticationService
    {
        private const string GoogleLabelPrefsKey = "ludo_vibe_google_label_v1";

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly IUgsAuthBackend _backend;
        private readonly IGoogleTokenProvider _googleProvider;
        private readonly bool _usePlayerPrefs;
        private Task<AuthEnsureResult> _inFlightTask;
        private string _savedChoiceInMemory = string.Empty;
        private string _googleLabelInMemory = string.Empty;

        public AuthAccountKind AccountKind { get; private set; } = AuthAccountKind.SignedOut;
        public bool IsGoogleLinked => AccountKind == AuthAccountKind.Google;
        public bool IsGuest => AccountKind == AuthAccountKind.Guest;
        public bool IsGoogleSignInConfigured => _googleProvider != null && _googleProvider.IsConfigured;
        public string LastError { get; private set; } = string.Empty;

        public string LinkedGoogleLabel
        {
            get
            {
                if (!string.IsNullOrEmpty(_googleLabelInMemory)) return _googleLabelInMemory;
                return _usePlayerPrefs ? PlayerPrefs.GetString(GoogleLabelPrefsKey, string.Empty) : string.Empty;
            }
            private set
            {
                _googleLabelInMemory = value ?? string.Empty;
                if (_usePlayerPrefs)
                {
                    if (string.IsNullOrEmpty(_googleLabelInMemory)) PlayerPrefs.DeleteKey(GoogleLabelPrefsKey);
                    else PlayerPrefs.SetString(GoogleLabelPrefsKey, _googleLabelInMemory);
                    PlayerPrefs.Save();
                }
            }
        }

        public bool HasSavedAuthChoice =>
            !string.IsNullOrEmpty(GetSavedChoice());

        public bool NeedsWelcomeChoice =>
            !IsSignedIn && !HasSavedAuthChoice && !(_backend != null && _backend.SessionTokenExists);

        public event Action<AuthAccountKind> OnAccountStateChanged;

        public UgsAuthenticationService(
            IUgsAuthBackend backend = null,
            IGoogleTokenProvider googleProvider = null,
            bool usePlayerPrefs = true)
        {
            _backend = backend ?? new UnityUgsAuthBackend();
            _googleProvider = googleProvider ?? GoogleTokenProviderFactory.CreateDefault();
            _usePlayerPrefs = usePlayerPrefs;
        }

        public bool IsSignedIn
        {
            get
            {
                if (LudoVibeApp.SuppressLiveServicesForTests && _backend is UnityUgsAuthBackend) return false;
                return _backend != null && _backend.IsSignedIn;
            }
        }

        public string PlayerId
        {
            get
            {
                if (!IsSignedIn) return string.Empty;
                return _backend.PlayerId ?? string.Empty;
            }
        }

        public async Task RefreshAccountKindAsync()
        {
            if (!IsSignedIn)
            {
                SetAccountKind(AuthAccountKind.SignedOut);
                return;
            }
            bool linkedGoogle = await _backend.HasGoogleIdentityAsync();
            SetAccountKind(linkedGoogle ? AuthAccountKind.Google : AuthAccountKind.Guest);
            if (linkedGoogle) SetSavedChoice("google");
            else if (!HasSavedAuthChoice) SetSavedChoice("guest");
        }

        public Task<AuthEnsureResult> EnsureSignedInAsync()
        {
            if (LudoVibeApp.SuppressLiveServicesForTests && _backend is UnityUgsAuthBackend)
            {
                LastError = "Live sign-in is paused in test mode.";
                return Task.FromResult(new AuthEnsureResult(false, string.Empty, LastError));
            }

            if (IsSignedIn)
            {
                LastError = string.Empty;
                return Task.FromResult(new AuthEnsureResult(true, PlayerId, string.Empty));
            }

            lock (_gate)
            {
                if (_inFlightTask == null || _inFlightTask.IsCompleted)
                    _inFlightTask = EnsureSignedInInternalAsync();
                return _inFlightTask;
            }
        }

        private async Task<AuthEnsureResult> EnsureSignedInInternalAsync()
        {
            var action = await SignInAsGuestAsync();
            return new AuthEnsureResult(action.Succeeded, action.PlayerId, action.Succeeded ? string.Empty : action.UserMessage);
        }

        public async Task<AuthActionResult> SignInAsGuestAsync()
        {
            if (LudoVibeApp.SuppressLiveServicesForTests && _backend is UnityUgsAuthBackend)
            {
                LastError = "Live sign-in is paused in test mode.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }

            await _gate.WaitAsync();
            try
            {
                await _backend.EnsureInitializedAsync();
                if (!_backend.IsSignedIn)
                {
                    await _backend.SignInAnonymouslyAsync();
                }

                if (_backend.IsSignedIn)
                {
                    bool hasGoogle = await _backend.HasGoogleIdentityAsync();
                    var kind = hasGoogle ? AuthAccountKind.Google : AuthAccountKind.Guest;
                    SetSavedChoice(hasGoogle ? "google" : "guest");
                    SetAccountKind(kind);
                    PlayerAuthentication.NotifySignedIn();
                    LastError = string.Empty;
                    string msg = hasGoogle ? "Welcome back! Signed in with Google." : "Playing as Guest. You can link Google anytime in Profile.";
                    return AuthActionResult.Ok(kind, _backend.PlayerId, msg);
                }

                LastError = "Could not connect right now. Check your internet connection and try again.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            catch (Exception e)
            {
                LastError = MapUserFriendlyAuthError(e, "Could not sign in as Guest right now. Please try again.");
                Debug.LogWarning($"[LudoVibe.Auth] Guest sign-in failed: {e.Message}");
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<AuthActionResult> SignInWithGoogleAsync(CancellationToken ct = default)
        {
            if (LudoVibeApp.SuppressLiveServicesForTests && _backend is UnityUgsAuthBackend)
            {
                LastError = "Live sign-in is paused in test mode.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }

            if (_googleProvider == null || !_googleProvider.IsConfigured)
            {
                LastError = "Google sign-in is not set up for this build yet. Tap Play as Guest to start right away.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }

            await _gate.WaitAsync();
            try
            {
                await _backend.EnsureInitializedAsync();

                var tokenRes = await _googleProvider.AcquireIdTokenAsync(ct);
                if (tokenRes.Cancelled)
                    return AuthActionResult.Cancel(AccountKind, tokenRes.ErrorMessage);
                if (!tokenRes.Succeeded || string.IsNullOrEmpty(tokenRes.IdToken))
                {
                    LastError = tokenRes.ErrorMessage;
                    return AuthActionResult.Fail(AccountKind, LastError);
                }

                // If currently signed in as Guest, try linking first so player keeps their progress!
                if (_backend.IsSignedIn && !await _backend.HasGoogleIdentityAsync())
                {
                    return await LinkWithGoogleTokenCoreAsync(tokenRes.IdToken, tokenRes.DisplayName, tokenRes.Email);
                }

                if (_backend.IsSignedIn)
                    _backend.SignOut(clearCredentials: true);

                await _backend.SignInWithGoogleAsync(tokenRes.IdToken);
                SetSavedChoice("google");
                LinkedGoogleLabel = !string.IsNullOrEmpty(tokenRes.Email) ? tokenRes.Email : tokenRes.DisplayName;
                SetAccountKind(AuthAccountKind.Google);
                PlayerAuthentication.NotifySignedIn();
                LastError = string.Empty;
                return AuthActionResult.Ok(AuthAccountKind.Google, _backend.PlayerId, "Signed in with Google!", tokenRes.DisplayName, tokenRes.Email);
            }
            catch (Exception e)
            {
                LastError = MapUserFriendlyAuthError(e, "Google sign-in could not be completed. Please try again.");
                Debug.LogWarning($"[LudoVibe.Auth] Google sign-in failed: {e.Message}");
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<AuthActionResult> LinkGuestWithGoogleAsync(CancellationToken ct = default)
        {
            if (LudoVibeApp.SuppressLiveServicesForTests && _backend is UnityUgsAuthBackend)
            {
                LastError = "Live sign-in is paused in test mode.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }

            if (_googleProvider == null || !_googleProvider.IsConfigured)
            {
                LastError = "Google sign-in is not set up for this build yet.";
                return AuthActionResult.Fail(AccountKind, LastError);
            }

            await _gate.WaitAsync();
            try
            {
                await _backend.EnsureInitializedAsync();
                if (!_backend.IsSignedIn)
                    await _backend.SignInAnonymouslyAsync();

                if (await _backend.HasGoogleIdentityAsync())
                {
                    SetAccountKind(AuthAccountKind.Google);
                    return AuthActionResult.Ok(AuthAccountKind.Google, _backend.PlayerId, "Your Google account is already connected.");
                }

                var tokenRes = await _googleProvider.AcquireIdTokenAsync(ct);
                if (tokenRes.Cancelled)
                    return AuthActionResult.Cancel(AccountKind, tokenRes.ErrorMessage);
                if (!tokenRes.Succeeded || string.IsNullOrEmpty(tokenRes.IdToken))
                {
                    LastError = tokenRes.ErrorMessage;
                    return AuthActionResult.Fail(AccountKind, LastError);
                }

                return await LinkWithGoogleTokenCoreAsync(tokenRes.IdToken, tokenRes.DisplayName, tokenRes.Email);
            }
            catch (Exception e)
            {
                LastError = MapUserFriendlyAuthError(e, "Could not link your Google account right now. Please try again.");
                Debug.LogWarning($"[LudoVibe.Auth] LinkWithGoogle failed: {e.Message}");
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<AuthActionResult> LinkWithGoogleTokenCoreAsync(string idToken, string displayName, string email)
        {
            var outcome = await _backend.LinkWithGoogleAsync(idToken);
            if (outcome == AuthBackendLinkOutcome.AlreadyLinked)
            {
                LastError = "This Google account is already linked to another profile.";
                return AuthActionResult.AlreadyLinkedConflict(idToken, displayName, email);
            }

            SetSavedChoice("google");
            LinkedGoogleLabel = !string.IsNullOrEmpty(email) ? email : displayName;
            SetAccountKind(AuthAccountKind.Google);
            PlayerAuthentication.NotifySignedIn();
            LastError = string.Empty;
            return AuthActionResult.Ok(AuthAccountKind.Google, _backend.PlayerId, "Google account linked! Your coins and skins are now backed up.", displayName, email);
        }

        public async Task<AuthActionResult> SwitchToExistingGoogleAccountAsync(string idToken, string displayName = null, string email = null)
        {
            if (string.IsNullOrEmpty(idToken))
                return AuthActionResult.Fail(AccountKind, "Please tap Continue with Google again.");

            await _gate.WaitAsync();
            try
            {
                await _backend.EnsureInitializedAsync();
                if (_backend.IsSignedIn)
                    _backend.SignOut(clearCredentials: true);

                await _backend.SignInWithGoogleAsync(idToken);
                SetSavedChoice("google");
                LinkedGoogleLabel = !string.IsNullOrEmpty(email) ? email : displayName;
                SetAccountKind(AuthAccountKind.Google);
                PlayerAuthentication.NotifySignedIn();
                LastError = string.Empty;
                return AuthActionResult.Ok(AuthAccountKind.Google, _backend.PlayerId, "Switched to your Google account!", displayName, email);
            }
            catch (Exception e)
            {
                LastError = MapUserFriendlyAuthError(e, "Could not switch to your Google account. Please try again.");
                Debug.LogWarning($"[LudoVibe.Auth] SwitchToExistingGoogle failed: {e.Message}");
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// Safely signs out the active player. Blocks clearing cached credentials for Guest-only accounts
        /// unless allowGuestCredentialClear is explicitly confirmed, preventing accidental permanent data loss.
        /// </summary>
        public bool SignOut(bool allowGuestCredentialClear = false)
        {
            if (!IsSignedIn)
            {
                SetSavedChoice(string.Empty);
                SetAccountKind(AuthAccountKind.SignedOut);
                return true;
            }

            if (AccountKind == AuthAccountKind.Guest && !allowGuestCredentialClear)
            {
                LastError = "Guest progress is only stored on this device. Link Google first or confirm sign-out.";
                return false;
            }

            _backend.SignOut(clearCredentials: true);
            LinkedGoogleLabel = string.Empty;
            SetSavedChoice(string.Empty);
            PlayerAuthentication.ResetSignedIn();
            SetAccountKind(AuthAccountKind.SignedOut);
            LastError = string.Empty;
            return true;
        }

        public async Task<AuthActionResult> DeleteAccountAsync()
        {
            if (!IsSignedIn)
                return AuthActionResult.Fail(AuthAccountKind.SignedOut, "No active account to delete.");

            await _gate.WaitAsync();
            try
            {
                await _backend.DeleteCloudSaveAndAccountAsync();
                LinkedGoogleLabel = string.Empty;
                SetSavedChoice(string.Empty);
                PlayerAuthentication.ResetSignedIn();
                SetAccountKind(AuthAccountKind.SignedOut);
                LastError = string.Empty;
                return AuthActionResult.Ok(AuthAccountKind.SignedOut, string.Empty, "Your account and saved data have been deleted.");
            }
            catch (Exception e)
            {
                LastError = MapUserFriendlyAuthError(e, "Could not delete your account right now. Please check your connection and try again.");
                Debug.LogWarning($"[LudoVibe.Auth] DeleteAccount failed: {e.Message}");
                return AuthActionResult.Fail(AccountKind, LastError);
            }
            finally
            {
                _gate.Release();
            }
        }

        private string GetSavedChoice()
        {
            if (!_usePlayerPrefs) return _savedChoiceInMemory;
            return PlayerPrefs.GetString(PlayerAuthentication.AuthChoicePrefsKey, _savedChoiceInMemory);
        }

        private void SetSavedChoice(string choice)
        {
            _savedChoiceInMemory = choice ?? string.Empty;
            if (_usePlayerPrefs)
                PlayerAuthentication.SetSavedAuthChoice(_savedChoiceInMemory);
        }

        private void SetAccountKind(AuthAccountKind next)
        {
            if (AccountKind == next) return;
            AccountKind = next;
            OnAccountStateChanged?.Invoke(next);
        }

        private static string MapUserFriendlyAuthError(Exception ex, string fallback)
        {
            if (ex is AuthenticationException authEx)
            {
                if (authEx.ErrorCode == AuthenticationErrorCodes.InvalidProvider)
                    return "Google sign-in is not enabled on the game server yet. You can play as Guest right now.";
                if (authEx.ErrorCode == AuthenticationErrorCodes.BannedUser)
                    return "This account cannot sign in right now.";
                if (authEx.ErrorCode == AuthenticationErrorCodes.AccountAlreadyLinked)
                    return "This Google account is already linked to another player profile.";
                if (authEx.ErrorCode == AuthenticationErrorCodes.InvalidParameters)
                    return "Sign-in details were not accepted. Please try again.";
            }
            return fallback;
        }
    }
}
