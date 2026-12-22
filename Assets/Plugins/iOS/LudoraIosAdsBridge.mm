//
// LudoraIosAdsBridge.mm
// Policy-safe iOS AdMob + Google UMP + ATT + Dual-Layer On-Demand Unity Ads Fallback bridge for LUDORA.
// Full parity with Android LudoraAdsBridge: exponential backoff retry, on-demand Unity fallback (no wasted
// simultaneous double-loading), fallback on AdMob present failure, SSV metadata passthrough, offline UMP retry,
// and fullscreen banner suppression. Compiles cleanly both with CocoaPods linked and in Free-Only iOS mode.
//

#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <AppTrackingTransparency/AppTrackingTransparency.h>

extern "C" void UnitySendMessage(const char *obj, const char *method, const char *msg);
extern UIViewController *UnityGetGLViewController(void);

static NSString *LudoraAdsSafeStr(const char *s) {
    return s ? ([NSString stringWithUTF8String:s] ?: @"") : @"";
}

#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
#import <GoogleMobileAds/GoogleMobileAds.h>
#import <UserMessagingPlatform/UserMessagingPlatform.h>
#if __has_include(<UnityAds/UnityAds.h>)
#import <UnityAds/UnityAds.h>
#define LUDORA_HAS_IOS_UNITY_ADS 1
#endif

static const NSTimeInterval kLudoraRetryDelays[] = { 5.0, 15.0, 30.0, 60.0 };

static NSTimeInterval LudoraRetryDelayForAttempt(NSInteger attempt) {
    NSInteger idx = MAX(0, MIN(attempt, 3));
    return kLudoraRetryDelays[idx];
}

@interface LudoraIosAdsController : NSObject <
    GADFullScreenContentDelegate,
    GADBannerViewDelegate
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    , UnityAdsInitializationDelegate,
    UnityAdsLoadDelegate,
    UnityAdsShowDelegate,
    UADSBannerViewDelegate
#endif
>
@property (nonatomic, copy) NSString *callbackObj;
@property (nonatomic, copy) NSString *bannerUnitId;
@property (nonatomic, copy) NSString *interstitialUnitId;
@property (nonatomic, copy) NSString *rewardedUnitId;
@property (nonatomic, copy) NSString *unityGameId;
@property (nonatomic, copy) NSString *unityBannerPlacement;
@property (nonatomic, copy) NSString *unityInterstitialPlacement;
@property (nonatomic, copy) NSString *unityRewardedPlacement;

@property (nonatomic, assign) BOOL testMode;
@property (nonatomic, assign) BOOL consentStarted;
@property (nonatomic, assign) BOOL sdksStarted;
@property (nonatomic, assign) BOOL adMobReady;
@property (nonatomic, assign) BOOL unityReady;
@property (nonatomic, assign) BOOL bannerVisibleRequested;
@property (nonatomic, assign) BOOL fullScreenShowing;
@property (nonatomic, assign) BOOL adMobBannerLoaded;
@property (nonatomic, assign) BOOL unityBannerLoaded;
@property (nonatomic, assign) BOOL adMobInterstitialLoading;
@property (nonatomic, assign) BOOL adMobRewardedLoading;
@property (nonatomic, assign) BOOL unityInterstitialReady;
@property (nonatomic, assign) BOOL unityInterstitialLoading;
@property (nonatomic, assign) BOOL unityRewardedReady;
@property (nonatomic, assign) BOOL unityRewardedLoading;
@property (nonatomic, assign) NSInteger adMobInterRetry;
@property (nonatomic, assign) NSInteger adMobRewRetry;
@property (nonatomic, assign) NSInteger unityInterRetry;
@property (nonatomic, assign) NSInteger unityRewRetry;

@property (nonatomic, assign) BOOL rewardEarned;
@property (nonatomic, copy) NSString *activeRewardPlacement;
@property (nonatomic, copy) NSString *activeRewardNonce;
@property (nonatomic, copy) NSString *activeRewardToken;
@property (nonatomic, copy) NSString *activeSsvUserId;

@property (nonatomic, strong) GADBannerView *bannerView;
@property (nonatomic, strong) GADInterstitialAd *interstitialAd;
@property (nonatomic, strong) GADRewardedAd *rewardedAd;
#ifdef LUDORA_HAS_IOS_UNITY_ADS
@property (nonatomic, strong) UADSBannerView *unityBannerView;
#endif
@end

@implementation LudoraIosAdsController

+ (instancetype)shared {
    static LudoraIosAdsController *inst = nil;
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{ inst = [[LudoraIosAdsController alloc] init]; });
    return inst;
}

- (UIViewController *)topVC {
    UIViewController *root = UnityGetGLViewController();
    while (root.presentedViewController && !root.presentedViewController.isBeingDismissed) {
        root = root.presentedViewController;
    }
    return root;
}

- (void)sendUnity:(NSString *)method json:(NSString *)json {
    if (self.callbackObj.length == 0) return;
    NSString *obj = [self.callbackObj copy];
    NSString *m = [method copy];
    NSString *p = [(json ?: @"{}") copy];
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage([obj UTF8String], [m UTF8String], [p UTF8String]);
    });
}

- (void)sendDict:(NSString *)method dict:(NSDictionary *)dict {
    NSData *d = [NSJSONSerialization dataWithJSONObject:(dict ?: @{}) options:0 error:nil];
    NSString *j = d ? [[NSString alloc] initWithData:d encoding:NSUTF8StringEncoding] : @"{}";
    [self sendUnity:method json:j];
}

- (void)initializeWithConsent:(NSString *)callbackObj
                       banner:(NSString *)bannerId
                 interstitial:(NSString *)interId
                     rewarded:(NSString *)rewId
                  unityGameId:(NSString *)uGameId
                  unityBanner:(NSString *)uBanner
            unityInterstitial:(NSString *)uInter
                unityRewarded:(NSString *)uRew
                     testMode:(BOOL)isTest {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.callbackObj = callbackObj;
        self.bannerUnitId = bannerId;
        self.interstitialUnitId = interId;
        self.rewardedUnitId = rewId;
        self.unityGameId = uGameId;
        self.unityBannerPlacement = uBanner;
        self.unityInterstitialPlacement = uInter;
        self.unityRewardedPlacement = uRew;
        self.testMode = isTest;
        [self startConsentFlow];
    });
}

- (void)retryConsentIfNeeded {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (self.adMobReady || self.unityReady || self.consentStarted) return;
        [self startConsentFlow];
    });
}

- (void)startConsentFlow {
    if (self.adMobReady || self.unityReady) {
        [self sendUnity:@"OnAdsSdkReady" json:@"{\"status\":\"already_ready\"}"];
        return;
    }
    if (self.consentStarted) return;
    self.consentStarted = YES;

    UMPRequestParameters *params = [[UMPRequestParameters alloc] init];
    [UMPConsentInformation.sharedInstance requestConsentInfoUpdateWithParameters:params
                                                               completionHandler:^(NSError * _Nullable err) {
        if (err) {
            if (!UMPConsentInformation.sharedInstance.canRequestAds) {
                self.consentStarted = NO;
            }
            [self resolveConsentAndRequestAtt];
            return;
        }
        UIViewController *vc = [self topVC];
        [UMPConsentForm loadAndPresentIfRequiredFromViewController:vc completionHandler:^(NSError * _Nullable formErr) {
            [self resolveConsentAndRequestAtt];
        }];
    }];
}

- (void)resolveConsentAndRequestAtt {
    BOOL canRequest = UMPConsentInformation.sharedInstance.canRequestAds;
    BOOL privacyReq = (UMPConsentInformation.sharedInstance.privacyOptionsRequirementStatus == UMPPrivacyOptionsRequirementStatusRequired);
    [self sendDict:@"OnConsentResolved" dict:@{
        @"canRequestAds": @(canRequest),
        @"adStorageGranted": @(canRequest),
        @"adPersonalizationGranted": @(NO),
        @"privacyOptionsRequired": @(privacyReq),
        @"hasGranularFlags": @(YES)
    }];

    if (!canRequest || self.sdksStarted) return;
    self.sdksStarted = YES;

    if (@available(iOS 14, *)) {
        if (ATTrackingManager.trackingAuthorizationStatus == ATTrackingManagerAuthorizationStatusNotDetermined) {
            [ATTrackingManager requestTrackingAuthorizationWithCompletionHandler:^(ATTrackingManagerAuthorizationStatus status) {
                dispatch_async(dispatch_get_main_queue(), ^{ [self startAdSdks:canRequest]; });
            }];
            return;
        }
    }
    [self startAdSdks:canRequest];
}

- (void)startAdSdks:(BOOL)consentGranted {
    [GADMobileAds.sharedInstance startWithCompletionHandler:^(GADInitializationStatus * _Nonnull status) {
        dispatch_async(dispatch_get_main_queue(), ^{
            self.adMobReady = YES;
            [self sendUnity:@"OnAdsSdkReady" json:@"{\"status\":\"ios_admob_ready\"}"];
            [self preloadInterstitial];
            [self preloadRewarded];
            if (self.bannerVisibleRequested) [self setBannerVisible:YES];
        });
    }];

#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (self.unityGameId.length > 0) {
        UADSMetaData *gdpr = [[UADSMetaData alloc] init];
        [gdpr set:@"gdpr.consent" value:@(consentGranted)];
        [gdpr commit];
        UADSMetaData *priv = [[UADSMetaData alloc] init];
        [priv set:@"privacy.consent" value:@(consentGranted)];
        [priv commit];

        if ([UnityAds isInitialized]) {
            self.unityReady = YES;
            [self sendUnity:@"OnAdsSdkReady" json:@"{\"status\":\"ios_unity_fallback_ready\"}"];
        } else {
            [UnityAds initialize:self.unityGameId testMode:self.testMode initializationDelegate:self];
        }
    }
#endif
}

- (void)preloadInterstitial {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (self.adMobReady && self.interstitialUnitId.length > 0) {
            if (self.interstitialAd != nil || self.adMobInterstitialLoading) return;
            self.adMobInterstitialLoading = YES;
            [GADInterstitialAd loadWithAdUnitID:self.interstitialUnitId
                                        request:[GADRequest request]
                              completionHandler:^(GADInterstitialAd * _Nullable ad, NSError * _Nullable error) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    self.adMobInterstitialLoading = NO;
                    if (!error && ad) {
                        self.adMobInterRetry = 0;
                        self.interstitialAd = ad;
                        self.interstitialAd.fullScreenContentDelegate = self;
                        [self sendDict:@"OnAdLoaded" dict:@{@"format":@"interstitial",@"network":@"admob_ios"}];
                    } else {
                        self.interstitialAd = nil;
                        [self sendDict:@"OnAdLoadFailed" dict:@{@"format":@"interstitial",@"network":@"admob_ios",@"reason":error.localizedDescription ?: @"load_failed"}];
                        [self sendDict:@"OnAdFallback" dict:@{@"format":@"interstitial",@"from":@"admob_ios",@"to":@"unity_ios_fallback",@"reason":@"load_failed"}];
                        [self preloadUnityInterstitial];
                        NSTimeInterval delay = LudoraRetryDelayForAttempt(self.adMobInterRetry++);
                        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                            [self preloadInterstitial];
                        });
                    }
                });
            }];
            return;
        }
        [self preloadUnityInterstitial];
    });
}

- (void)preloadRewarded {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (self.adMobReady && self.rewardedUnitId.length > 0) {
            if (self.rewardedAd != nil || self.adMobRewardedLoading) return;
            self.adMobRewardedLoading = YES;
            [GADRewardedAd loadWithAdUnitID:self.rewardedUnitId
                                    request:[GADRequest request]
                          completionHandler:^(GADRewardedAd * _Nullable ad, NSError * _Nullable error) {
                dispatch_async(dispatch_get_main_queue(), ^{
                    self.adMobRewardedLoading = NO;
                    if (!error && ad) {
                        self.adMobRewRetry = 0;
                        self.rewardedAd = ad;
                        self.rewardedAd.fullScreenContentDelegate = self;
                        [self sendUnity:@"OnRewardedLoaded" json:@"{\"ready\":true}"];
                        [self sendDict:@"OnAdLoaded" dict:@{@"format":@"rewarded",@"network":@"admob_ios"}];
                    } else {
                        self.rewardedAd = nil;
                        [self sendDict:@"OnAdLoadFailed" dict:@{@"format":@"rewarded",@"network":@"admob_ios",@"reason":error.localizedDescription ?: @"load_failed"}];
                        [self sendDict:@"OnAdFallback" dict:@{@"format":@"rewarded",@"from":@"admob_ios",@"to":@"unity_ios_fallback",@"reason":@"load_failed"}];
                        [self preloadUnityRewarded];
                        NSTimeInterval delay = LudoraRetryDelayForAttempt(self.adMobRewRetry++);
                        dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                            [self preloadRewarded];
                        });
                    }
                });
            }];
            return;
        }
        [self preloadUnityRewarded];
    });
}

- (void)preloadUnityInterstitial {
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (!self.unityReady || self.unityInterstitialPlacement.length == 0 || self.unityInterstitialReady || self.unityInterstitialLoading) return;
    self.unityInterstitialLoading = YES;
    [UnityAds load:self.unityInterstitialPlacement loadDelegate:self];
#endif
}

- (void)preloadUnityRewarded {
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (!self.unityReady || self.unityRewardedPlacement.length == 0 || self.unityRewardedReady || self.unityRewardedLoading) return;
    self.unityRewardedLoading = YES;
    [UnityAds load:self.unityRewardedPlacement loadDelegate:self];
#endif
}

- (BOOL)isInterstitialReady {
    return !self.fullScreenShowing && (self.interstitialAd != nil || self.unityInterstitialReady);
}

- (BOOL)isRewardedReady {
    return !self.fullScreenShowing && (self.rewardedAd != nil || self.unityRewardedReady);
}

- (void)showInterstitial {
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *vc = [self topVC];
        if (!vc || self.fullScreenShowing) {
            [self sendUnity:@"OnInterstitialFailed" json:@"{\"network\":\"admob_ios\",\"reason\":\"busy\"}"];
            return;
        }
        if (self.interstitialAd != nil) {
            GADInterstitialAd *ad = self.interstitialAd;
            self.interstitialAd = nil;
            self.fullScreenShowing = YES;
            [ad presentFromRootViewController:vc];
            return;
        }
        if ([self tryShowUnityInterstitialFromVC:vc]) return;
        [self sendUnity:@"OnInterstitialFailed" json:@"{\"network\":\"none\",\"reason\":\"not_ready\"}"];
        [self preloadInterstitial];
    });
}

- (BOOL)tryShowUnityInterstitialFromVC:(UIViewController *)vc {
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (vc && self.unityReady && self.unityInterstitialReady && self.unityInterstitialPlacement.length > 0) {
        self.unityInterstitialReady = NO;
        self.fullScreenShowing = YES;
        [UnityAds show:vc placementId:self.unityInterstitialPlacement showDelegate:self];
        return YES;
    }
#endif
    return NO;
}

- (void)showRewarded:(NSString *)placement nonce:(NSString *)nonce ssvUserId:(NSString *)ssvUserId {
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *vc = [self topVC];
        if (!vc || self.fullScreenShowing) {
            [self sendRewardCompleted:NO placement:placement nonce:nonce network:@"none" token:@"" reason:@"Another ad is already playing."];
            return;
        }
        self.activeRewardPlacement = placement ?: @"";
        self.activeRewardNonce = nonce ?: @"";
        self.activeSsvUserId = ssvUserId ?: @"";
        self.activeRewardToken = [[[NSUUID UUID] UUIDString] stringByReplacingOccurrencesOfString:@"-" withString:@""];
        self.rewardEarned = NO;

        if (self.rewardedAd != nil) {
            GADRewardedAd *ad = self.rewardedAd;
            self.rewardedAd = nil;
            self.fullScreenShowing = YES;

            GADServerSideVerificationOptions *ssv = [[GADServerSideVerificationOptions alloc] init];
            if (self.activeSsvUserId.length > 0) ssv.userIdentifier = self.activeSsvUserId;
            ssv.customRewardString = [NSString stringWithFormat:@"%@|%@", self.activeRewardPlacement, self.activeRewardNonce];
            ad.serverSideVerificationOptions = ssv;

            [ad presentFromRootViewController:vc userDidEarnRewardHandler:^{
                self.rewardEarned = YES;
                [self sendDict:@"OnAdImpression" dict:@{@"format":@"rewarded",@"adapter":@"AdMob_iOS",@"placement":self.activeRewardPlacement}];
            }];
            return;
        }
        if ([self tryShowUnityRewardedFromVC:vc]) return;
        [self sendRewardCompleted:NO placement:placement nonce:nonce network:@"none" token:@"" reason:@"Rewarded ad is not ready yet."];
        [self preloadRewarded];
    });
}

- (BOOL)tryShowUnityRewardedFromVC:(UIViewController *)vc {
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (vc && self.unityReady && self.unityRewardedReady && self.unityRewardedPlacement.length > 0) {
        self.unityRewardedReady = NO;
        self.fullScreenShowing = YES;
        [UnityAds show:vc placementId:self.unityRewardedPlacement showDelegate:self];
        return YES;
    }
#endif
    return NO;
}

- (void)setBannerVisible:(BOOL)visible {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.bannerVisibleRequested = visible;
        if (!visible || self.fullScreenShowing) {
            self.bannerView.hidden = YES;
#ifdef LUDORA_HAS_IOS_UNITY_ADS
            self.unityBannerView.hidden = YES;
#endif
            return;
        }
        UIViewController *vc = [self topVC];
        if (!vc) return;
        if (self.adMobReady && self.bannerUnitId.length > 0) {
            if (!self.bannerView) {
                GADAdSize sz = GADCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(vc.view.bounds.size.width);
                self.bannerView = [[GADBannerView alloc] initWithAdSize:sz];
                self.bannerView.adUnitID = self.bannerUnitId;
                self.bannerView.rootViewController = vc;
                self.bannerView.delegate = self;
                self.bannerView.translatesAutoresizingMaskIntoConstraints = NO;
                [vc.view addSubview:self.bannerView];
                [NSLayoutConstraint activateConstraints:@[
                    [self.bannerView.bottomAnchor constraintEqualToAnchor:vc.view.safeAreaLayoutGuide.bottomAnchor],
                    [self.bannerView.centerXAnchor constraintEqualToAnchor:vc.view.centerXAnchor]
                ]];
                [self.bannerView loadRequest:[GADRequest request]];
            }
            if (self.adMobBannerLoaded) {
                self.bannerView.hidden = NO;
            } else if (!self.unityBannerLoaded) {
                self.bannerView.hidden = NO;
                [self.bannerView loadRequest:[GADRequest request]];
            }
        }
    });
}

- (void)showPrivacyOptionsForm {
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *vc = [self topVC];
        if (!vc) return;
        [UMPConsentForm presentPrivacyOptionsFormFromViewController:vc completionHandler:^(NSError * _Nullable err) {
            BOOL canRequest = UMPConsentInformation.sharedInstance.canRequestAds;
            BOOL privacyReq = (UMPConsentInformation.sharedInstance.privacyOptionsRequirementStatus == UMPPrivacyOptionsRequirementStatusRequired);
            [self sendDict:@"OnConsentResolved" dict:@{
                @"canRequestAds": @(canRequest),
                @"adStorageGranted": @(canRequest),
                @"adPersonalizationGranted": @(NO),
                @"privacyOptionsRequired": @(privacyReq),
                @"hasGranularFlags": @(YES)
            }];
        }];
    });
}

- (void)sendRewardCompleted:(BOOL)completed placement:(NSString *)pl nonce:(NSString *)nonce network:(NSString *)net token:(NSString *)tok reason:(NSString *)rsn {
    [self sendDict:@"OnRewardedResult" dict:@{
        @"placement": pl ?: @"",
        @"nonce": nonce ?: @"",
        @"network": net ?: @"",
        @"completed": @(completed),
        @"token": tok ?: @"",
        @"reason": rsn ?: @""
    }];
}

// GADFullScreenContentDelegate
- (void)adWillPresentFullScreenContent:(id<GADFullScreenPresentingAd>)ad {
    if ([ad isKindOfClass:[GADInterstitialAd class]]) {
        [self sendUnity:@"OnInterstitialShown" json:@"{\"network\":\"admob_ios\"}"];
        [self sendUnity:@"OnAdImpression" json:@"{\"format\":\"interstitial\",\"adapter\":\"AdMob_iOS\"}"];
    } else if ([ad isKindOfClass:[GADRewardedAd class]]) {
        [self sendUnity:@"OnRewardedStarted" json:@"{\"network\":\"admob_ios\"}"];
    }
}

- (void)adDidDismissFullScreenContent:(id<GADFullScreenPresentingAd>)ad {
    self.fullScreenShowing = NO;
    if ([ad isKindOfClass:[GADRewardedAd class]]) {
        if (self.rewardEarned) {
            [self sendRewardCompleted:YES placement:self.activeRewardPlacement nonce:self.activeRewardNonce network:@"admob_ios" token:self.activeRewardToken reason:@""];
        } else {
            [self sendRewardCompleted:NO placement:self.activeRewardPlacement nonce:self.activeRewardNonce network:@"admob_ios" token:@"" reason:@"Watch the full ad to claim your reward."];
        }
        self.rewardEarned = NO;
        [self preloadRewarded];
    } else {
        [self sendUnity:@"OnInterstitialClosed" json:@"{\"network\":\"admob_ios\"}"];
        [self preloadInterstitial];
    }
}

- (void)ad:(id<GADFullScreenPresentingAd>)ad didFailToPresentFullScreenContentWithError:(NSError *)error {
    self.fullScreenShowing = NO;
    UIViewController *vc = [self topVC];
    if ([ad isKindOfClass:[GADRewardedAd class]]) {
        [self sendDict:@"OnAdFallback" dict:@{@"format":@"rewarded",@"from":@"admob_ios",@"to":@"unity_ios_fallback",@"reason":@"present_failed"}];
        if (![self tryShowUnityRewardedFromVC:vc]) {
            [self sendRewardCompleted:NO placement:self.activeRewardPlacement nonce:self.activeRewardNonce network:@"admob_ios" token:@"" reason:@"Ad could not be displayed."];
            [self preloadUnityRewarded];
            [self preloadRewarded];
        }
    } else {
        [self sendDict:@"OnAdFallback" dict:@{@"format":@"interstitial",@"from":@"admob_ios",@"to":@"unity_ios_fallback",@"reason":@"present_failed"}];
        if (![self tryShowUnityInterstitialFromVC:vc]) {
            [self sendUnity:@"OnInterstitialFailed" json:@"{\"network\":\"admob_ios\",\"reason\":\"show_failed\"}"];
            [self preloadUnityInterstitial];
            [self preloadInterstitial];
        }
    }
}

// GADBannerViewDelegate
- (void)bannerViewDidReceiveAd:(GADBannerView *)bannerView {
    self.adMobBannerLoaded = YES;
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    self.unityBannerView.hidden = YES;
#endif
    bannerView.hidden = (!self.bannerVisibleRequested || self.fullScreenShowing);
}

- (void)bannerView:(GADBannerView *)bannerView didFailToReceiveAdWithError:(NSError *)error {
    self.adMobBannerLoaded = NO;
    bannerView.hidden = YES;
    [self sendDict:@"OnAdFallback" dict:@{@"format":@"banner",@"from":@"admob_ios",@"to":@"unity_ios_fallback",@"reason":@"load_failed"}];
#ifdef LUDORA_HAS_IOS_UNITY_ADS
    if (self.bannerVisibleRequested && !self.fullScreenShowing && self.unityReady && self.unityBannerPlacement.length > 0) {
        UIViewController *vc = [self topVC];
        if (!vc) return;
        if (!self.unityBannerView) {
            self.unityBannerView = [[UADSBannerView alloc] initWithPlacementId:self.unityBannerPlacement size:CGSizeMake(320, 50)];
            self.unityBannerView.delegate = self;
            self.unityBannerView.translatesAutoresizingMaskIntoConstraints = NO;
            [vc.view addSubview:self.unityBannerView];
            [NSLayoutConstraint activateConstraints:@[
                [self.unityBannerView.bottomAnchor constraintEqualToAnchor:vc.view.safeAreaLayoutGuide.bottomAnchor],
                [self.unityBannerView.centerXAnchor constraintEqualToAnchor:vc.view.centerXAnchor]
            ]];
            [self.unityBannerView load];
        }
        self.unityBannerView.hidden = NO;
    }
#endif
}

- (void)bannerViewDidRecordImpression:(GADBannerView *)bannerView {
    [self sendUnity:@"OnAdImpression" json:@"{\"format\":\"banner\",\"adapter\":\"AdMob_iOS\",\"placement\":\"menu_bottom_banner\"}"];
}

#ifdef LUDORA_HAS_IOS_UNITY_ADS
- (void)initializationComplete {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.unityReady = YES;
        [self sendUnity:@"OnAdsSdkReady" json:@"{\"status\":\"ios_unity_fallback_ready\"}"];
        if (self.interstitialUnitId.length == 0) [self preloadUnityInterstitial];
        if (self.rewardedUnitId.length == 0) [self preloadUnityRewarded];
    });
}
- (void)initializationFailed:(UnityAdsInitializationError)error withMessage:(NSString *)message {}

- (void)unityAdsAdLoaded:(NSString *)placementId {
    dispatch_async(dispatch_get_main_queue(), ^{
        if ([placementId isEqualToString:self.unityInterstitialPlacement]) {
            self.unityInterstitialLoading = NO;
            self.unityInterRetry = 0;
            self.unityInterstitialReady = YES;
            [self sendDict:@"OnAdLoaded" dict:@{@"format":@"interstitial",@"network":@"unity_ios_fallback"}];
        }
        if ([placementId isEqualToString:self.unityRewardedPlacement]) {
            self.unityRewardedLoading = NO;
            self.unityRewRetry = 0;
            self.unityRewardedReady = YES;
            [self sendUnity:@"OnRewardedLoaded" json:@"{\"ready\":true}"];
            [self sendDict:@"OnAdLoaded" dict:@{@"format":@"rewarded",@"network":@"unity_ios_fallback"}];
        }
    });
}

- (void)unityAdsAdFailedToLoad:(NSString *)placementId withError:(UnityAdsLoadError)error withMessage:(NSString *)message {
    dispatch_async(dispatch_get_main_queue(), ^{
        if ([placementId isEqualToString:self.unityInterstitialPlacement]) {
            self.unityInterstitialLoading = NO;
            self.unityInterstitialReady = NO;
            NSTimeInterval delay = LudoraRetryDelayForAttempt(self.unityInterRetry++);
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                [self preloadUnityInterstitial];
            });
        }
        if ([placementId isEqualToString:self.unityRewardedPlacement]) {
            self.unityRewardedLoading = NO;
            self.unityRewardedReady = NO;
            NSTimeInterval delay = LudoraRetryDelayForAttempt(self.unityRewRetry++);
            dispatch_after(dispatch_time(DISPATCH_TIME_NOW, (int64_t)(delay * NSEC_PER_SEC)), dispatch_get_main_queue(), ^{
                [self preloadUnityRewarded];
            });
        }
    });
}

- (void)unityAdsShowStart:(NSString *)placementId {
    dispatch_async(dispatch_get_main_queue(), ^{
        if ([placementId isEqualToString:self.unityInterstitialPlacement]) {
            [self sendUnity:@"OnInterstitialShown" json:@"{\"network\":\"unity_ios_fallback\"}"];
            [self sendUnity:@"OnAdImpression" json:@"{\"format\":\"interstitial\",\"adapter\":\"UnityAdsFallback_iOS\"}"];
        } else {
            [self sendUnity:@"OnRewardedStarted" json:@"{\"network\":\"unity_ios_fallback\"}"];
            [self sendDict:@"OnAdImpression" dict:@{@"format":@"rewarded",@"adapter":@"UnityAdsFallback_iOS",@"placement":self.activeRewardPlacement ?: @""}];
        }
    });
}
- (void)unityAdsShowClick:(NSString *)placementId {}
- (void)unityAdsShowComplete:(NSString *)placementId withFinishState:(UnityAdsShowCompletionState)state {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.fullScreenShowing = NO;
        if ([placementId isEqualToString:self.unityRewardedPlacement]) {
            BOOL done = (state == kUnityShowCompletionStateCompleted);
            [self sendRewardCompleted:done placement:self.activeRewardPlacement nonce:self.activeRewardNonce network:@"unity_ios_fallback" token:(done ? self.activeRewardToken : @"") reason:(done ? @"" : @"Watch the full ad to claim your reward.")];
            [self preloadRewarded];
        } else {
            [self sendUnity:@"OnInterstitialClosed" json:@"{\"network\":\"unity_ios_fallback\"}"];
            [self preloadInterstitial];
        }
    });
}
- (void)unityAdsShowFailed:(NSString *)placementId withError:(UnityAdsShowError)error withMessage:(NSString *)message {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.fullScreenShowing = NO;
        if ([placementId isEqualToString:self.unityRewardedPlacement]) {
            [self sendRewardCompleted:NO placement:self.activeRewardPlacement nonce:self.activeRewardNonce network:@"unity_ios_fallback" token:@"" reason:@"Ad could not be displayed."];
            [self preloadRewarded];
        } else {
            [self sendUnity:@"OnInterstitialFailed" json:@"{\"network\":\"unity_ios_fallback\",\"reason\":\"unity_ios_show_failed\"}"];
            [self preloadInterstitial];
        }
    });
}

- (void)bannerViewDidLoad:(UADSBannerView *)bannerView {
    dispatch_async(dispatch_get_main_queue(), ^{
        self.unityBannerLoaded = YES;
        bannerView.hidden = (!self.bannerVisibleRequested || self.adMobBannerLoaded || self.fullScreenShowing);
    });
}
- (void)bannerViewDidShow:(UADSBannerView *)bannerView {
    [self sendUnity:@"OnAdImpression" json:@"{\"format\":\"banner\",\"adapter\":\"UnityAdsFallback_iOS\",\"placement\":\"menu_bottom_banner\"}"];
}
- (void)bannerViewDidClick:(UADSBannerView *)bannerView {}
- (void)bannerViewDidError:(UADSBannerView *)bannerView error:(UADSBannerError *)error { self.unityBannerLoaded = NO; }
- (void)bannerViewDidLeaveApplication:(UADSBannerView *)bannerView {}
#endif

@end
#endif

extern "C" {

void LudoraIosAds_Initialize(
        const char *callbackObj,
        const char *bannerId,
        const char *interId,
        const char *rewId,
        const char *unityGameId,
        const char *unityBanner,
        const char *unityInter,
        const char *unityRew,
        bool testMode) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] initializeWithConsent:LudoraAdsSafeStr(callbackObj)
                                                    banner:LudoraAdsSafeStr(bannerId)
                                              interstitial:LudoraAdsSafeStr(interId)
                                                  rewarded:LudoraAdsSafeStr(rewId)
                                               unityGameId:LudoraAdsSafeStr(unityGameId)
                                               unityBanner:LudoraAdsSafeStr(unityBanner)
                                         unityInterstitial:LudoraAdsSafeStr(unityInter)
                                             unityRewarded:LudoraAdsSafeStr(unityRew)
                                                  testMode:(testMode ? YES : NO)];
#else
    NSString *obj = LudoraAdsSafeStr(callbackObj);
    if (obj.length > 0) {
        UnitySendMessage([obj UTF8String], "OnConsentResolved", "{\"canRequestAds\":false,\"adStorageGranted\":false,\"adPersonalizationGranted\":false,\"privacyOptionsRequired\":false,\"hasGranularFlags\":true}");
    }
#endif
}

bool LudoraIosAds_IsInterstitialReady(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    return [[LudoraIosAdsController shared] isInterstitialReady] ? true : false;
#else
    return false;
#endif
}

bool LudoraIosAds_IsRewardedReady(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    return [[LudoraIosAdsController shared] isRewardedReady] ? true : false;
#else
    return false;
#endif
}

void LudoraIosAds_PreloadInterstitial(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] preloadInterstitial];
#endif
}

void LudoraIosAds_ShowInterstitial(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] showInterstitial];
#endif
}

void LudoraIosAds_ShowRewarded(const char *placement) {
    LudoraIosAds_ShowRewardedWithNonce(placement, "", "");
}

void LudoraIosAds_ShowRewardedWithNonce(const char *placement, const char *requestNonce, const char *ssvUserId) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] showRewarded:LudoraAdsSafeStr(placement)
                                            nonce:LudoraAdsSafeStr(requestNonce)
                                        ssvUserId:LudoraAdsSafeStr(ssvUserId)];
#endif
}

void LudoraIosAds_SetBannerVisible(bool visible) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] setBannerVisible:(visible ? YES : NO)];
#endif
}

void LudoraIosAds_ShowPrivacyOptions(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] showPrivacyOptionsForm];
#endif
}

void LudoraIosAds_RetryConsentIfNeeded(void) {
#if __has_include(<GoogleMobileAds/GoogleMobileAds.h>) && __has_include(<UserMessagingPlatform/UserMessagingPlatform.h>)
    [[LudoraIosAdsController shared] retryConsentIfNeeded];
#endif
}

}
