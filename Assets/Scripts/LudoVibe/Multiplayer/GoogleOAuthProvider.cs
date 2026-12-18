using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace LudoVibe
{
    [Serializable]
    public sealed class GoogleAuthConfigData
    {
        public string WebClientId = string.Empty;
        public string DesktopClientId = string.Empty;
        public string DesktopClientSecret = string.Empty;

        public bool HasAndroidWebClientId => !string.IsNullOrWhiteSpace(WebClientId);
        public bool HasDesktopClientId => !string.IsNullOrWhiteSpace(DesktopClientId);

        public static GoogleAuthConfigData LoadFromResources()
        {
            try
            {
                var asset = Resources.Load<TextAsset>("LudoVibe/google_auth_config");
                if (asset == null || string.IsNullOrWhiteSpace(asset.text))
                    return new GoogleAuthConfigData();
                return JsonUtility.FromJson<GoogleAuthConfigData>(asset.text) ?? new GoogleAuthConfigData();
            }
            catch
            {
                return new GoogleAuthConfigData();
            }
        }
    }

    public readonly struct GoogleTokenResult
    {
        public readonly bool Succeeded;
        public readonly bool Cancelled;
        public readonly string IdToken;
        public readonly string DisplayName;
        public readonly string Email;
        public readonly string ErrorMessage;

        public GoogleTokenResult(bool succeeded, bool cancelled, string idToken, string displayName, string email, string errorMessage)
        {
            Succeeded = succeeded;
            Cancelled = cancelled;
            IdToken = idToken ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            Email = email ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
        }

        public static GoogleTokenResult Success(string idToken, string displayName = null, string email = null)
            => new GoogleTokenResult(true, false, idToken, displayName, email, string.Empty);

        public static GoogleTokenResult Cancel(string msg = "Google sign-in was cancelled.")
            => new GoogleTokenResult(false, true, string.Empty, string.Empty, string.Empty, msg);

        public static GoogleTokenResult Fail(string msg)
            => new GoogleTokenResult(false, false, string.Empty, string.Empty, string.Empty, msg);
    }

    public interface IGoogleTokenProvider
    {
        bool IsConfigured { get; }
        Task<GoogleTokenResult> AcquireIdTokenAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Pure RFC 7636 PKCE, anti-CSRF state, callback parsing, and JWT claim extraction helpers for Google OAuth 2.0.
    /// Cryptographic ID token signature verification is always performed server-side by Unity Authentication.
    /// </summary>
    public static class GoogleOAuthCryptoHelper
    {
        [Serializable]
        private sealed class GoogleTokenEndpointResponse
        {
            public string id_token;
            public string access_token;
            public string error;
            public string error_description;
        }

        [Serializable]
        private sealed class GoogleIdTokenPayload
        {
            public string name;
            public string given_name;
            public string email;
            public string sub;
        }

        public static void GeneratePkcePair(out string codeVerifier, out string codeChallenge)
        {
            byte[] bytes = new byte[32];
            RandomNumberGenerator.Fill(bytes);
            codeVerifier = Base64UrlEncode(bytes);
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.ASCII.GetBytes(codeVerifier));
                codeChallenge = Base64UrlEncode(hash);
            }
        }

        public static string GenerateStateNonce()
        {
            byte[] bytes = new byte[24];
            RandomNumberGenerator.Fill(bytes);
            return BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static string BuildAuthorizationUrl(string clientId, string redirectUri, string codeChallenge, string state)
        {
            return "https://accounts.google.com/o/oauth2/v2/auth" +
                   "?client_id=" + Uri.EscapeDataString(clientId ?? string.Empty) +
                   "&redirect_uri=" + Uri.EscapeDataString(redirectUri ?? string.Empty) +
                   "&response_type=code" +
                   "&scope=" + Uri.EscapeDataString("openid email profile") +
                   "&code_challenge=" + Uri.EscapeDataString(codeChallenge ?? string.Empty) +
                   "&code_challenge_method=S256" +
                   "&state=" + Uri.EscapeDataString(state ?? string.Empty) +
                   "&prompt=select_account";
        }

        public static bool TryParseCallbackQuery(string query, string expectedState, out string authCode, out bool cancelled, out string error)
        {
            authCode = string.Empty;
            cancelled = false;
            error = string.Empty;
            if (string.IsNullOrEmpty(query))
            {
                error = "No sign-in response received.";
                return false;
            }

            string trimmed = query.StartsWith("?") ? query.Substring(1) : query;
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] pairs = trimmed.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                if (string.IsNullOrEmpty(pairs[i])) continue;
                int eq = pairs[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = Uri.UnescapeDataString(pairs[i].Substring(0, eq));
                string v = Uri.UnescapeDataString(pairs[i].Substring(eq + 1).Replace('+', ' '));
                map[k] = v;
            }

            map.TryGetValue("state", out string returnedState);
            if (string.IsNullOrEmpty(expectedState) || !FixedTimeEquals(expectedState, returnedState))
            {
                error = "Sign-in verification check did not match. Please try again.";
                return false;
            }

            if (map.TryGetValue("error", out string oauthErr) && !string.IsNullOrEmpty(oauthErr))
            {
                cancelled = string.Equals(oauthErr, "access_denied", StringComparison.OrdinalIgnoreCase);
                error = cancelled ? "Google sign-in was cancelled." : "Google sign-in could not be completed.";
                return false;
            }

            if (!map.TryGetValue("code", out authCode) || string.IsNullOrEmpty(authCode))
            {
                error = "Sign-in did not return an authorization code.";
                return false;
            }
            return true;
        }

        public static bool TryParseTokenResponse(string json, out string idToken, out string error)
        {
            idToken = string.Empty;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Empty response from Google sign-in.";
                return false;
            }
            try
            {
                var parsed = JsonUtility.FromJson<GoogleTokenEndpointResponse>(json);
                if (parsed == null)
                {
                    error = "Could not read Google sign-in response.";
                    return false;
                }
                if (!string.IsNullOrEmpty(parsed.error))
                {
                    error = "Google sign-in was declined. Please check your Google settings and try again.";
                    return false;
                }
                if (string.IsNullOrEmpty(parsed.id_token))
                {
                    error = "Google sign-in did not return an account token.";
                    return false;
                }
                idToken = parsed.id_token;
                return true;
            }
            catch
            {
                error = "Unable to process Google sign-in response.";
                return false;
            }
        }

        public static bool TryExtractProfileFromIdToken(string jwt, out string displayName, out string email)
        {
            displayName = string.Empty;
            email = string.Empty;
            if (string.IsNullOrWhiteSpace(jwt)) return false;

            string[] parts = jwt.Split('.');
            if (parts.Length < 2) return false;
            try
            {
                byte[] payloadBytes = Base64UrlDecode(parts[1]);
                string payloadJson = Encoding.UTF8.GetString(payloadBytes);
                var claims = JsonUtility.FromJson<GoogleIdTokenPayload>(payloadJson);
                if (claims == null) return false;

                string rawName = !string.IsNullOrWhiteSpace(claims.given_name) ? claims.given_name : claims.name;
                if (!string.IsNullOrWhiteSpace(rawName))
                    displayName = OnlineProtocolVersion.SanitizeDisplayName(rawName, 16);
                email = claims.email ?? string.Empty;
                return !string.IsNullOrEmpty(displayName) || !string.IsNullOrEmpty(email);
            }
            catch
            {
                return false;
            }
        }

        public static string Base64UrlEncode(byte[] data)
        {
            return Convert.ToBase64String(data)
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');
        }

        public static byte[] Base64UrlDecode(string input)
        {
            string s = input.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
            }
            return Convert.FromBase64String(s);
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }

    /// <summary>
    /// Real OAuth 2.0 PKCE browser sign-in flow for Windows, macOS, and Unity Editor using an ephemeral
    /// 127.0.0.1 loopback callback. Exchanges the authorization code with Google for a real ID token.
    /// </summary>
    public sealed class DesktopGoogleOAuthProvider : IGoogleTokenProvider
    {
        private readonly Func<GoogleAuthConfigData> _configLoader;
        private const int CallbackTimeoutMs = 120000;

        public DesktopGoogleOAuthProvider(Func<GoogleAuthConfigData> configLoader = null)
        {
            _configLoader = configLoader ?? GoogleAuthConfigData.LoadFromResources;
        }

        public bool IsConfigured => (_configLoader()?.HasDesktopClientId ?? false);

        public async Task<GoogleTokenResult> AcquireIdTokenAsync(CancellationToken ct = default)
        {
            var cfg = _configLoader();
            if (cfg == null || !cfg.HasDesktopClientId)
                return GoogleTokenResult.Fail("Google sign-in is not set up for this build yet. You can play as Guest right now.");

            int port = GetAvailableLoopbackPort();
            string redirectUri = $"http://127.0.0.1:{port}/callback/";

            GoogleOAuthCryptoHelper.GeneratePkcePair(out string verifier, out string challenge);
            string state = GoogleOAuthCryptoHelper.GenerateStateNonce();
            string authUrl = GoogleOAuthCryptoHelper.BuildAuthorizationUrl(cfg.DesktopClientId.Trim(), redirectUri, challenge, state);

            using (var listener = new HttpListener())
            {
                try
                {
                    listener.Prefixes.Add(redirectUri);
                    listener.Start();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LudoVibe.Auth] Failed to start loopback listener: {ex.Message}");
                    return GoogleTokenResult.Fail("Could not open the sign-in listener. Please try again.");
                }

                Application.OpenURL(authUrl);

                HttpListenerContext ctx;
                try
                {
                    var getCtxTask = listener.GetContextAsync();
                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        linked.CancelAfter(CallbackTimeoutMs);
                        var delayTask = Task.Delay(Timeout.Infinite, linked.Token);
                        var finished = await Task.WhenAny(getCtxTask, delayTask);
                        if (finished != getCtxTask)
                        {
                            listener.Stop();
                            return ct.IsCancellationRequested
                                ? GoogleTokenResult.Cancel()
                                : GoogleTokenResult.Fail("Google sign-in timed out. Please try again.");
                        }
                        ctx = await getCtxTask;
                    }
                }
                catch (OperationCanceledException)
                {
                    return GoogleTokenResult.Cancel();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[LudoVibe.Auth] Loopback wait failed: {ex.Message}");
                    return GoogleTokenResult.Fail("Google sign-in was interrupted. Please try again.");
                }

                string query = ctx.Request.Url != null ? ctx.Request.Url.Query : string.Empty;
                bool ok = GoogleOAuthCryptoHelper.TryParseCallbackQuery(query, state, out string authCode, out bool cancelled, out string parseErr);
                WriteBrowserCompletionHtml(ctx.Response, ok);

                if (!ok)
                    return cancelled ? GoogleTokenResult.Cancel(parseErr) : GoogleTokenResult.Fail(parseErr);

                return await ExchangeCodeForIdTokenAsync(cfg, authCode, verifier, redirectUri, ct);
            }
        }

        private static async Task<GoogleTokenResult> ExchangeCodeForIdTokenAsync(
            GoogleAuthConfigData cfg,
            string authCode,
            string verifier,
            string redirectUri,
            CancellationToken ct)
        {
            var form = new WWWForm();
            form.AddField("code", authCode);
            form.AddField("client_id", cfg.DesktopClientId.Trim());
            if (!string.IsNullOrWhiteSpace(cfg.DesktopClientSecret))
                form.AddField("client_secret", cfg.DesktopClientSecret.Trim());
            form.AddField("redirect_uri", redirectUri);
            form.AddField("grant_type", "authorization_code");
            form.AddField("code_verifier", verifier);

            using (var req = UnityWebRequest.Post("https://oauth2.googleapis.com/token", form))
            {
                req.timeout = 20;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    if (ct.IsCancellationRequested)
                    {
                        req.Abort();
                        return GoogleTokenResult.Cancel();
                    }
                    await Task.Delay(25);
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[LudoVibe.Auth] Google token exchange failed: {req.error}");
                    return GoogleTokenResult.Fail("Could not connect to Google. Please check your internet and try again.");
                }

                string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                if (!GoogleOAuthCryptoHelper.TryParseTokenResponse(body, out string idToken, out string parseErr))
                    return GoogleTokenResult.Fail(parseErr);

                GoogleOAuthCryptoHelper.TryExtractProfileFromIdToken(idToken, out string name, out string email);
                return GoogleTokenResult.Success(idToken, name, email);
            }
        }

        private static void WriteBrowserCompletionHtml(HttpListenerResponse response, bool succeeded)
        {
            try
            {
                string title = succeeded ? "You're signed in!" : "Sign-in cancelled";
                string body = succeeded
                    ? "Return to <strong>Ludo Vibe</strong> — you can close this browser tab now."
                    : "Return to <strong>Ludo Vibe</strong> to try again or continue as Guest.";
                string html =
                    $"<!doctype html><html><head><meta charset='utf-8'><title>{title} - Ludo Vibe</title>" +
                    "<style>body{font-family:system-ui,sans-serif;background:#091d4a;color:#fff;display:flex;align-items:center;justify-content:center;height:100vh;margin:0}" +
                    ".card{background:#122e6e;border:2px solid #ffe047;border-radius:18px;padding:32px 40px;text-align:center;max-width:420px;box-shadow:0 16px 40px rgba(0,0,0,.4)}" +
                    "h1{color:#ffe047;margin:0 0 12px;font-size:26px}p{color:#d8e9ff;font-size:16px;line-height:1.5;margin:0}</style></head>" +
                    $"<body><div class='card'><h1>{title}</h1><p>{body}</p></div></body></html>";
                byte[] buf = Encoding.UTF8.GetBytes(html);
                response.StatusCode = 200;
                response.ContentType = "text/html; charset=utf-8";
                response.ContentLength64 = buf.Length;
                response.OutputStream.Write(buf, 0, buf.Length);
                response.OutputStream.Close();
            }
            catch { /* Best effort response close */ }
        }

        private static int GetAvailableLoopbackPort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }

    /// <summary>
    /// Native Android Google Sign-In / Credential Manager bridge.
    /// Invokes com.ludovibe.auth.GoogleSignInBridge when bundled in the Android build with WebClientId configured,
    /// and fails gracefully without crashing if the native Android plugin is not yet added.
    /// </summary>
    public sealed class AndroidGoogleSignInProvider : IGoogleTokenProvider
    {
        private readonly Func<GoogleAuthConfigData> _configLoader;

        public AndroidGoogleSignInProvider(Func<GoogleAuthConfigData> configLoader = null)
        {
            _configLoader = configLoader ?? GoogleAuthConfigData.LoadFromResources;
        }

        public bool IsConfigured => (_configLoader()?.HasAndroidWebClientId ?? false);

        public async Task<GoogleTokenResult> AcquireIdTokenAsync(CancellationToken ct = default)
        {
            var cfg = _configLoader();
            if (cfg == null || !cfg.HasAndroidWebClientId)
                return GoogleTokenResult.Fail("Google sign-in is not set up for this Android build yet. You can play as Guest right now.");

#if UNITY_ANDROID && !UNITY_EDITOR
            var receiver = GoogleSignInAndroidReceiver.Ensure();
            var tcs = receiver.BeginRequest();
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass("com.ludovibe.auth.GoogleSignInBridge"))
                {
                    bridge.CallStatic("signIn", activity, cfg.WebClientId.Trim(), receiver.gameObject.name);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[LudoVibe.Auth] Android Google Sign-In bridge unavailable: {ex.Message}");
                receiver.FailPending("Google sign-in is not bundled in this build yet. You can play as Guest right now.");
            }

            using (ct.Register(() => receiver.CancelPending()))
            {
                return await tcs.Task;
            }
#else
            await Task.CompletedTask;
            return GoogleTokenResult.Fail("Android native Google Sign-In runs only on Android devices.");
#endif
        }
    }

    /// <summary>
    /// Persistent UnitySendMessage target for Android native Google Sign-In callbacks.
    /// </summary>
    public sealed class GoogleSignInAndroidReceiver : MonoBehaviour
    {
        private static GoogleSignInAndroidReceiver _instance;
        private TaskCompletionSource<GoogleTokenResult> _pending;

        public static GoogleSignInAndroidReceiver Ensure()
        {
            if (_instance != null) return _instance;
            var go = new GameObject("LudoVibeGoogleSignInReceiver");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GoogleSignInAndroidReceiver>();
            return _instance;
        }

        public TaskCompletionSource<GoogleTokenResult> BeginRequest()
        {
            _pending?.TrySetResult(GoogleTokenResult.Cancel());
            _pending = new TaskCompletionSource<GoogleTokenResult>();
            return _pending;
        }

        public void CancelPending() => _pending?.TrySetResult(GoogleTokenResult.Cancel());
        public void FailPending(string message) => _pending?.TrySetResult(GoogleTokenResult.Fail(message));

        // Called via UnityPlayer.UnitySendMessage("LudoVibeGoogleSignInReceiver", "OnGoogleSignInSuccess", idToken)
        public void OnGoogleSignInSuccess(string idToken)
        {
            if (string.IsNullOrWhiteSpace(idToken))
            {
                FailPending("Google sign-in did not return an account token.");
                return;
            }
            GoogleOAuthCryptoHelper.TryExtractProfileFromIdToken(idToken, out string name, out string email);
            _pending?.TrySetResult(GoogleTokenResult.Success(idToken, name, email));
        }

        // Called via UnityPlayer.UnitySendMessage("LudoVibeGoogleSignInReceiver", "OnGoogleSignInCancelled", reason)
        public void OnGoogleSignInCancelled(string reason)
            => _pending?.TrySetResult(GoogleTokenResult.Cancel(string.IsNullOrEmpty(reason) ? "Google sign-in was cancelled." : reason));

        // Called via UnityPlayer.UnitySendMessage("LudoVibeGoogleSignInReceiver", "OnGoogleSignInError", message)
        public void OnGoogleSignInError(string message)
            => _pending?.TrySetResult(GoogleTokenResult.Fail(string.IsNullOrEmpty(message) ? "Google sign-in could not be completed." : message));
    }

    public static class GoogleTokenProviderFactory
    {
        public static IGoogleTokenProvider CreateDefault()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidGoogleSignInProvider();
#else
            return new DesktopGoogleOAuthProvider();
#endif
        }
    }
}
