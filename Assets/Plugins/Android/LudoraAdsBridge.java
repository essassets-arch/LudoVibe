package com.ludovibe.ads;

import android.app.Activity;
import android.util.DisplayMetrics;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.FrameLayout;

import androidx.annotation.NonNull;

import com.google.android.gms.ads.AdError;
import com.google.android.gms.ads.AdListener;
import com.google.android.gms.ads.AdRequest;
import com.google.android.gms.ads.AdSize;
import com.google.android.gms.ads.AdView;
import com.google.android.gms.ads.FullScreenContentCallback;
import com.google.android.gms.ads.LoadAdError;
import com.google.android.gms.ads.MobileAds;
import com.google.android.gms.ads.RequestConfiguration;
import com.google.android.gms.ads.initialization.AdapterStatus;
import com.google.android.gms.ads.interstitial.InterstitialAd;
import com.google.android.gms.ads.interstitial.InterstitialAdLoadCallback;
import com.google.android.gms.ads.rewarded.RewardedAd;
import com.google.android.gms.ads.rewarded.RewardedAdLoadCallback;
import com.google.android.ump.ConsentInformation;
import com.google.android.ump.ConsentRequestParameters;
import com.google.android.ump.UserMessagingPlatform;
import com.unity3d.player.UnityPlayer;

import org.json.JSONObject;

import java.util.Map;
import java.util.UUID;

/**
 * Production Android AdMob + Google UMP 4.0 + Unity Ads Mediation 4.22 bridge for LUDORA.
 * - Always resolves Google UMP consent BEFORE initializing MobileAds or requesting ads.
 * - Uses MobileAds v25+ AdSize.getLargeAnchoredAdaptiveBannerAdSize().
 * - Keeps banners strictly hidden during active gameplay (controlled by C# screen state).
 * - Reports all callbacks safely back to Unity via UnitySendMessage on the UI thread.
 */
public final class LudoraAdsBridge {
    private static final String TAG = "LudoraAds";

    private static String sCallbackObject = "";
    private static String sBannerUnitId = "";
    private static String sInterstitialUnitId = "";
    private static String sRewardedUnitId = "";

    private static boolean sInitialized = false;
    private static boolean sInitializing = false;
    private static boolean sBannerVisibleRequested = false;

    private static ConsentInformation sConsentInfo;
    private static AdView sBannerView;
    private static InterstitialAd sInterstitialAd;
    private static RewardedAd sRewardedAd;
    private static boolean sRewardEarnedForCurrentShow = false;
    private static String sActiveRewardPlacement = "";
    private static String sActiveRewardToken = "";

    private LudoraAdsBridge() {}

    public static void initializeWithConsent(
            final Activity activity,
            final String callbackGameObject,
            final String bannerUnitId,
            final String interstitialUnitId,
            final String rewardedUnitId,
            final boolean isDebugBuild) {
        if (activity == null) return;
        sCallbackObject = callbackGameObject != null ? callbackGameObject : "";
        sBannerUnitId = bannerUnitId != null ? bannerUnitId.trim() : "";
        sInterstitialUnitId = interstitialUnitId != null ? interstitialUnitId.trim() : "";
        sRewardedUnitId = rewardedUnitId != null ? rewardedUnitId.trim() : "";

        activity.runOnUiThread(() -> {
            if (sInitializing || sInitialized) {
                if (sInitialized) sendUnityEvent("OnAdsSdkReady", "{\"status\":\"already_ready\"}");
                return;
            }
            sInitializing = true;

            try {
                ConsentRequestParameters params = new ConsentRequestParameters.Builder().build();
                sConsentInfo = UserMessagingPlatform.getConsentInformation(activity);

                sConsentInfo.requestConsentInfoUpdate(
                        activity,
                        params,
                        () -> UserMessagingPlatform.loadAndShowConsentFormIfRequired(
                                activity,
                                formError -> {
                                    if (formError != null) {
                                        Log.w(TAG, "UMP form error: " + formError.getMessage());
                                    }
                                    onConsentResolved(activity, isDebugBuild);
                                }),
                        requestError -> {
                            Log.w(TAG, "UMP update error: " + requestError.getMessage());
                            onConsentResolved(activity, isDebugBuild);
                        });

                if (sConsentInfo.canRequestAds()) {
                    onConsentResolved(activity, isDebugBuild);
                }
            } catch (Throwable t) {
                sInitializing = false;
                Log.w(TAG, "UMP initialize failed: " + t.getMessage());
                sendUnityEvent("OnConsentResolved", "{\"canRequestAds\":false,\"privacyOptionsRequired\":false}");
            }
        });
    }

    private static void onConsentResolved(final Activity activity, final boolean isDebugBuild) {
        boolean canRequestAds = sConsentInfo != null && sConsentInfo.canRequestAds();
        boolean privacyOptionsRequired = sConsentInfo != null &&
                sConsentInfo.getPrivacyOptionsRequirementStatus() ==
                        ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;

        try {
            JSONObject obj = new JSONObject();
            obj.put("canRequestAds", canRequestAds);
            obj.put("privacyOptionsRequired", privacyOptionsRequired);
            sendUnityEvent("OnConsentResolved", obj.toString());
        } catch (Throwable ignored) {}

        if (!canRequestAds || sInitialized) {
            sInitializing = false;
            return;
        }

        sInitialized = true;
        sInitializing = false;

        try {
            if (isDebugBuild) {
                RequestConfiguration cfg = new RequestConfiguration.Builder().build();
                MobileAds.setRequestConfiguration(cfg);
            }

            MobileAds.initialize(activity.getApplicationContext(), initStatus -> {
                StringBuilder adaptersSummary = new StringBuilder();
                Map<String, AdapterStatus> statusMap = initStatus.getAdapterStatusMap();
                for (Map.Entry<String, AdapterStatus> entry : statusMap.entrySet()) {
                    AdapterStatus st = entry.getValue();
                    Log.i(TAG, "Mediation adapter " + entry.getKey() + " -> " + st.getInitializationState()
                            + " (" + st.getDescription() + ")");
                    if (adaptersSummary.length() > 0) adaptersSummary.append(",");
                    adaptersSummary.append(entry.getKey()).append(":").append(st.getInitializationState());
                }
                try {
                    JSONObject obj = new JSONObject();
                    obj.put("status", "ready");
                    obj.put("adapters", adaptersSummary.toString());
                    sendUnityEvent("OnAdsSdkReady", obj.toString());
                } catch (Throwable ignored) {}

                preloadInterstitial(activity);
                preloadRewarded(activity);
                if (sBannerVisibleRequested) {
                    setBannerVisible(activity, true);
                }
            });
        } catch (Throwable t) {
            sInitialized = false;
            Log.w(TAG, "MobileAds.initialize failed: " + t.getMessage());
        }
    }

    public static void showPrivacyOptionsForm(final Activity activity) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            try {
                UserMessagingPlatform.showPrivacyOptionsForm(activity, formError -> {
                    boolean canRequestAds = sConsentInfo != null && sConsentInfo.canRequestAds();
                    boolean privacyOptionsRequired = sConsentInfo != null &&
                            sConsentInfo.getPrivacyOptionsRequirementStatus() ==
                                    ConsentInformation.PrivacyOptionsRequirementStatus.REQUIRED;
                    try {
                        JSONObject obj = new JSONObject();
                        obj.put("canRequestAds", canRequestAds);
                        obj.put("privacyOptionsRequired", privacyOptionsRequired);
                        sendUnityEvent("OnConsentResolved", obj.toString());
                    } catch (Throwable ignored) {}
                });
            } catch (Throwable t) {
                Log.w(TAG, "showPrivacyOptionsForm failed: " + t.getMessage());
            }
        });
    }

    public static boolean isRewardedReady() {
        return sRewardedAd != null;
    }

    public static boolean isInterstitialReady() {
        return sInterstitialAd != null;
    }

    public static void preloadRewarded(final Activity activity) {
        if (activity == null || !sInitialized || sRewardedUnitId.isEmpty() || sRewardedAd != null) return;
        activity.runOnUiThread(() -> {
            if (sRewardedAd != null) return;
            try {
                RewardedAd.load(activity, sRewardedUnitId, new AdRequest.Builder().build(),
                        new RewardedAdLoadCallback() {
                            @Override
                            public void onAdLoaded(@NonNull RewardedAd ad) {
                                sRewardedAd = ad;
                                Log.i(TAG, "Rewarded ad loaded (mediation adapter: "
                                        + ad.getResponseInfo().getMediationAdapterClassName() + ")");
                                sendUnityEvent("OnRewardedLoaded", "{\"ready\":true}");
                            }

                            @Override
                            public void onAdFailedToLoad(@NonNull LoadAdError error) {
                                sRewardedAd = null;
                                Log.w(TAG, "Rewarded failed to load: " + error.getMessage());
                                sendUnityEvent("OnRewardedLoaded", "{\"ready\":false}");
                            }
                        });
            } catch (Throwable t) {
                Log.w(TAG, "Rewarded load exception: " + t.getMessage());
            }
        });
    }

    public static void showRewarded(final Activity activity, final String placement) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            RewardedAd ad = sRewardedAd;
            if (ad == null) {
                sendRewardResult(placement, false, "", "Rewarded ad is not ready yet.");
                preloadRewarded(activity);
                return;
            }

            sRewardedAd = null;
            sRewardEarnedForCurrentShow = false;
            sActiveRewardPlacement = placement != null ? placement : "";
            sActiveRewardToken = UUID.randomUUID().toString().replace("-", "");

            ad.setFullScreenContentCallback(new FullScreenContentCallback() {
                @Override
                public void onAdDismissedFullScreenContent() {
                    if (sRewardEarnedForCurrentShow) {
                        sendRewardResult(sActiveRewardPlacement, true, sActiveRewardToken, "");
                    } else {
                        sendRewardResult(sActiveRewardPlacement, false, "", "Watch the full ad to claim your reward.");
                    }
                    sRewardEarnedForCurrentShow = false;
                    preloadRewarded(activity);
                }

                @Override
                public void onAdFailedToShowFullScreenContent(@NonNull AdError adError) {
                    sRewardEarnedForCurrentShow = false;
                    sendRewardResult(sActiveRewardPlacement, false, "", "Ad could not be displayed.");
                    preloadRewarded(activity);
                }
            });

            ad.show(activity, rewardItem -> {
                sRewardEarnedForCurrentShow = true;
                String adapter = "";
                try {
                    adapter = ad.getResponseInfo().getMediationAdapterClassName();
                } catch (Throwable ignored) {}
                sendAdImpression("rewarded", adapter);
            });
        });
    }

    public static void preloadInterstitial(final Activity activity) {
        if (activity == null || !sInitialized || sInterstitialUnitId.isEmpty() || sInterstitialAd != null) return;
        activity.runOnUiThread(() -> {
            if (sInterstitialAd != null) return;
            try {
                InterstitialAd.load(activity, sInterstitialUnitId, new AdRequest.Builder().build(),
                        new InterstitialAdLoadCallback() {
                            @Override
                            public void onAdLoaded(@NonNull InterstitialAd ad) {
                                sInterstitialAd = ad;
                                Log.i(TAG, "Interstitial loaded (mediation adapter: "
                                        + ad.getResponseInfo().getMediationAdapterClassName() + ")");
                            }

                            @Override
                            public void onAdFailedToLoad(@NonNull LoadAdError error) {
                                sInterstitialAd = null;
                                Log.w(TAG, "Interstitial failed to load: " + error.getMessage());
                            }
                        });
            } catch (Throwable t) {
                Log.w(TAG, "Interstitial load exception: " + t.getMessage());
            }
        });
    }

    public static void showInterstitial(final Activity activity) {
        if (activity == null) return;
        activity.runOnUiThread(() -> {
            InterstitialAd ad = sInterstitialAd;
            if (ad == null) {
                preloadInterstitial(activity);
                return;
            }
            sInterstitialAd = null;
            ad.setFullScreenContentCallback(new FullScreenContentCallback() {
                @Override
                public void onAdShowedFullScreenContent() {
                    String adapter = "";
                    try {
                        adapter = ad.getResponseInfo().getMediationAdapterClassName();
                    } catch (Throwable ignored) {}
                    sendAdImpression("interstitial", adapter);
                }

                @Override
                public void onAdDismissedFullScreenContent() {
                    sendUnityEvent("OnInterstitialClosed", "{}");
                    preloadInterstitial(activity);
                }

                @Override
                public void onAdFailedToShowFullScreenContent(@NonNull AdError adError) {
                    sendUnityEvent("OnInterstitialClosed", "{}");
                    preloadInterstitial(activity);
                }
            });
            ad.show(activity);
        });
    }

    public static void setBannerVisible(final Activity activity, final boolean visible) {
        if (activity == null) return;
        sBannerVisibleRequested = visible;
        activity.runOnUiThread(() -> {
            try {
                if (!visible) {
                    if (sBannerView != null) {
                        sBannerView.setVisibility(View.GONE);
                    }
                    return;
                }
                if (!sInitialized || sBannerUnitId.isEmpty()) return;
                if (sBannerView == null) {
                    sBannerView = new AdView(activity);
                    sBannerView.setAdUnitId(sBannerUnitId);

                    DisplayMetrics dm = activity.getResources().getDisplayMetrics();
                    int adWidthDp = Math.max(320, (int) (dm.widthPixels / dm.density));
                    AdSize adSize = AdSize.getLargeAnchoredAdaptiveBannerAdSize(activity, adWidthDp);
                    sBannerView.setAdSize(adSize);
                    sBannerView.setAdListener(new AdListener() {
                        @Override
                        public void onAdImpression() {
                            String adapter = "";
                            try {
                                if (sBannerView != null && sBannerView.getResponseInfo() != null) {
                                    adapter = sBannerView.getResponseInfo().getMediationAdapterClassName();
                                }
                            } catch (Throwable ignored) {}
                            sendAdImpression("banner", adapter);
                        }
                    });

                    FrameLayout.LayoutParams lp = new FrameLayout.LayoutParams(
                            ViewGroup.LayoutParams.WRAP_CONTENT,
                            ViewGroup.LayoutParams.WRAP_CONTENT,
                            Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL);
                    activity.addContentView(sBannerView, lp);
                    sBannerView.loadAd(new AdRequest.Builder().build());
                }
                sBannerView.setVisibility(View.VISIBLE);
            } catch (Throwable t) {
                Log.w(TAG, "setBannerVisible failed: " + t.getMessage());
            }
        });
    }

    private static void sendRewardResult(String placement, boolean completed, String token, String reason) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("placement", placement != null ? placement : "");
            obj.put("completed", completed);
            obj.put("token", token != null ? token : "");
            obj.put("reason", reason != null ? reason : "");
            sendUnityEvent("OnRewardedResult", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void sendAdImpression(String format, String adapter) {
        try {
            JSONObject obj = new JSONObject();
            obj.put("format", format != null ? format : "");
            obj.put("adapter", adapter != null ? adapter : "");
            sendUnityEvent("OnAdImpression", obj.toString());
        } catch (Throwable ignored) {}
    }

    private static void sendUnityEvent(String method, String jsonPayload) {
        if (sCallbackObject == null || sCallbackObject.isEmpty()) return;
        try {
            UnityPlayer.UnitySendMessage(sCallbackObject, method, jsonPayload != null ? jsonPayload : "{}");
        } catch (Throwable t) {
            Log.w(TAG, "UnitySendMessage failed (" + method + "): " + t.getMessage());
        }
    }
}
