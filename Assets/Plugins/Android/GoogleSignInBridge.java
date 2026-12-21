package com.ludovibe.auth;

import android.app.Activity;
import android.os.CancellationSignal;
import android.util.Log;

import androidx.annotation.NonNull;
import androidx.credentials.Credential;
import androidx.credentials.CredentialManager;
import androidx.credentials.CredentialManagerCallback;
import androidx.credentials.CustomCredential;
import androidx.credentials.GetCredentialRequest;
import androidx.credentials.GetCredentialResponse;
import androidx.credentials.exceptions.GetCredentialCancellationException;
import androidx.credentials.exceptions.GetCredentialException;
import androidx.credentials.exceptions.NoCredentialException;

import com.google.android.libraries.identity.googleid.GetSignInWithGoogleOption;
import com.google.android.libraries.identity.googleid.GoogleIdTokenCredential;
import com.unity3d.player.UnityPlayer;

import java.util.concurrent.Executor;

/**
 * Native Android Credential Manager bridge for Ludo Vibe Google Sign-In.
 * Invoked from AndroidGoogleSignInProvider in C# and returns results via UnityPlayer.UnitySendMessage.
 * Uses GetSignInWithGoogleOption (explicit user-initiated Sign in with Google flow) with the project's
 * Web OAuth Client ID as serverClientId so Unity Authentication can verify the resulting Google ID token.
 */
public final class GoogleSignInBridge {
    private static final String TAG = "LudoVibe.GoogleAuth";

    private GoogleSignInBridge() {
    }

    public static void signIn(final Activity activity, final String webClientId, final String receiverObjectName) {
        final String targetObj = (receiverObjectName != null && !receiverObjectName.isEmpty())
                ? receiverObjectName
                : "LudoVibeGoogleSignInReceiver";

        if (activity == null) {
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                    "Google sign-in could not start right now. Please try again.");
            return;
        }

        if (webClientId == null || webClientId.trim().isEmpty()) {
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                    "Google sign-in is not set up for this build yet. You can play as Guest right now.");
            return;
        }

        final String trimmedClientId = webClientId.trim();

        activity.runOnUiThread(new Runnable() {
            @Override
            public void run() {
                try {
                    GetSignInWithGoogleOption googleOption =
                            new GetSignInWithGoogleOption.Builder(trimmedClientId).build();

                    GetCredentialRequest request = new GetCredentialRequest.Builder()
                            .addCredentialOption(googleOption)
                            .build();

                    CredentialManager credentialManager = CredentialManager.create(activity);
                    CancellationSignal cancellationSignal = new CancellationSignal();
                    Executor uiExecutor = new Executor() {
                        @Override
                        public void execute(@NonNull Runnable command) {
                            activity.runOnUiThread(command);
                        }
                    };

                    credentialManager.getCredentialAsync(
                            activity,
                            request,
                            cancellationSignal,
                            uiExecutor,
                            new CredentialManagerCallback<GetCredentialResponse, GetCredentialException>() {
                                @Override
                                public void onResult(GetCredentialResponse result) {
                                    handleCredentialResponse(result, targetObj);
                                }

                                @Override
                                public void onError(@NonNull GetCredentialException e) {
                                    handleCredentialError(e, targetObj);
                                }
                            });
                } catch (Throwable t) {
                    Log.e(TAG, "Failed to launch Android Credential Manager", t);
                    UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                            "Could not open Google sign-in on this device. Please try again.");
                }
            }
        });
    }

    private static void handleCredentialResponse(GetCredentialResponse result, String targetObj) {
        if (result == null) {
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                    "Google sign-in did not return an account response.");
            return;
        }

        Credential credential = result.getCredential();
        if (credential instanceof CustomCredential
                && GoogleIdTokenCredential.TYPE_GOOGLE_ID_TOKEN_CREDENTIAL.equals(credential.getType())) {
            try {
                GoogleIdTokenCredential googleCredential =
                        GoogleIdTokenCredential.createFrom(credential.getData());
                String idToken = googleCredential.getIdToken();
                if (idToken == null || idToken.trim().isEmpty()) {
                    UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                            "Google sign-in did not return a valid account token.");
                    return;
                }
                UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInSuccess", idToken);
            } catch (Exception ex) {
                Log.e(TAG, "Failed to parse GoogleIdTokenCredential", ex);
                UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                        "Could not read the Google sign-in response. Please try again.");
            }
        } else {
            Log.w(TAG, "Unexpected credential type returned from CredentialManager");
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                    "Unexpected account type returned. Please choose a Google account.");
        }
    }

    private static void handleCredentialError(GetCredentialException e, String targetObj) {
        if (e instanceof GetCredentialCancellationException) {
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInCancelled",
                    "Google sign-in was cancelled.");
            return;
        }

        if (e instanceof NoCredentialException) {
            Log.w(TAG, "No Google credential available on device: " + e.getMessage());
            UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                    "No Google account is available on this device. Add a Google account in device settings or play as Guest.");
            return;
        }

        Log.w(TAG, "Google CredentialManager sign-in failed (" + e.getClass().getSimpleName() + "): " + e.getMessage());
        UnityPlayer.UnitySendMessage(targetObj, "OnGoogleSignInError",
                "Google sign-in could not be completed. Check your connection and Google Play Services, then try again.");
    }
}
