package com.ludovibe.update;

import android.app.Activity;
import android.content.Context;
import android.util.Log;

import com.google.android.play.core.appupdate.AppUpdateInfo;
import com.google.android.play.core.appupdate.AppUpdateManager;
import com.google.android.play.core.appupdate.AppUpdateManagerFactory;
import com.google.android.play.core.install.model.UpdateAvailability;
import com.unity3d.player.UnityPlayer;

import org.json.JSONObject;

/**
 * Queries the Google Play Store directly via Play In-App Updates API (app-update 2.1.0)
 * to detect whenever a newer version of LUDORA is live on Google Play.
 * Reports structured JSON back to Unity's ForceUpdateService so LUDORA can present its
 * non-dismissible mandatory update popup with "UPDATE NOW" and "CANCEL / EXIT".
 */
public final class LudoraPlayUpdateBridge {
    private static final String TAG = "LudoraPlayUpdate";

    private LudoraPlayUpdateBridge() {}

    public static void checkForUpdate(final Activity activity, final String callbackObjectName) {
        if (activity == null || callbackObjectName == null || callbackObjectName.trim().isEmpty()) {
            return;
        }

        activity.runOnUiThread(() -> {
            try {
                Context appCtx = activity.getApplicationContext();
                AppUpdateManager manager = AppUpdateManagerFactory.create(appCtx);
                manager.getAppUpdateInfo()
                        .addOnSuccessListener(info -> handleSuccess(callbackObjectName, info))
                        .addOnFailureListener(err -> sendResult(
                                callbackObjectName,
                                false,
                                false,
                                0,
                                err != null ? err.getMessage() : "play_store_check_failed"));
            } catch (Throwable t) {
                Log.w(TAG, "checkForUpdate threw: " + t.getMessage());
                sendResult(callbackObjectName, false, false, 0, t.getMessage());
            }
        });
    }

    private static void handleSuccess(String callbackObjectName, AppUpdateInfo info) {
        if (info == null) {
            sendResult(callbackObjectName, false, false, 0, "null_app_update_info");
            return;
        }

        int availability = info.updateAvailability();
        if (availability == UpdateAvailability.UPDATE_AVAILABLE ||
                availability == UpdateAvailability.DEVELOPER_TRIGGERED_UPDATE_IN_PROGRESS) {
            int availableCode = Math.max(0, info.availableVersionCode());
            Log.i(TAG, "Play Store update detected: availability=" + availability
                    + ", availableVersionCode=" + availableCode);
            sendResult(callbackObjectName, true, true, availableCode, "");
        } else if (availability == UpdateAvailability.UPDATE_NOT_AVAILABLE) {
            sendResult(callbackObjectName, true, false, 0, "");
        } else {
            // UpdateAvailability.UNKNOWN -> treat as inconclusive so cached floors stay intact.
            sendResult(callbackObjectName, false, false, 0, "availability_unknown");
        }
    }

    private static void sendResult(
            String callbackObjectName,
            boolean checked,
            boolean updateAvailable,
            int availableVersionCode,
            String error) {
        try {
            JSONObject payload = new JSONObject();
            payload.put("checkedAuthoritative", checked);
            payload.put("updateAvailable", updateAvailable);
            payload.put("availableVersionCode", Math.max(0, availableVersionCode));
            payload.put("error", error != null ? error : "");
            UnityPlayer.UnitySendMessage(callbackObjectName, "OnPlayStoreUpdateInfo", payload.toString());
        } catch (Throwable t) {
            Log.w(TAG, "Failed dispatching Play Store update result to Unity: " + t.getMessage());
        }
    }
}
