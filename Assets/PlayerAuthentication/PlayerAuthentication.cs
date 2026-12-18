using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;

// Signs returning players in silently at startup, and leaves brand-new players
// ready for the Google / Play as Guest welcome screen without creating a throwaway session.
public static class PlayerAuthentication
{
    public const string AuthChoicePrefsKey = "ludo_vibe_auth_choice_v1";

    static TaskCompletionSource<bool> servicesReady = new TaskCompletionSource<bool>();
    static TaskCompletionSource<bool> signedIn = new TaskCompletionSource<bool>();

    public static Task<bool> ServicesReady => servicesReady.Task;

    // True once the player is signed in, false when sign-in failed. Await it
    // before calling another Unity Gaming Service.
    public static Task<bool> SignedIn => signedIn.Task;

    public static bool HasSavedAuthChoice =>
        !string.IsNullOrEmpty(PlayerPrefs.GetString(AuthChoicePrefsKey, string.Empty));

    public static void SetSavedAuthChoice(string choice)
    {
        if (string.IsNullOrEmpty(choice))
            PlayerPrefs.DeleteKey(AuthChoicePrefsKey);
        else
            PlayerPrefs.SetString(AuthChoicePrefsKey, choice);
        PlayerPrefs.Save();
    }

    public static void NotifySignedIn()
    {
        if (signedIn.Task.IsCompleted && !signedIn.Task.Result)
            signedIn = new TaskCompletionSource<bool>();
        signedIn.TrySetResult(true);
    }

    public static void ResetSignedIn()
    {
        signedIn = new TaskCompletionSource<bool>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetForPlaySession()
    {
        servicesReady = new TaskCompletionSource<bool>();
        signedIn = new TaskCompletionSource<bool>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static async void InitializeAtStartup()
    {
        var readyTcs = servicesReady;
        var signTcs = signedIn;
        try
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }
            readyTcs.TrySetResult(true);

            // Auto-restore returning players who already have a cached session token or saved choice.
            // Brand-new players stay signed out until they pick "Continue with Google" or "Play as Guest".
            bool returningPlayer = AuthenticationService.Instance.SessionTokenExists || HasSavedAuthChoice;
            if (!returningPlayer)
                return;

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            if (AuthenticationService.Instance.IsSignedIn)
            {
                Debug.Log($"Signed in returning player {AuthenticationService.Instance.PlayerId}");
                signTcs.TrySetResult(true);
            }
            else
            {
                signTcs.TrySetResult(false);
            }
        }
        catch (Exception e)
        {
            readyTcs.TrySetResult(false);
            Debug.LogWarning($"Startup authentication skipped (offline/unavailable): {e.Message}");
            signTcs.TrySetResult(false);
        }
    }
}
