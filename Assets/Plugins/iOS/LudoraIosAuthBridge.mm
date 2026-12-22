//
// LudoraIosAuthBridge.mm
// Native iOS Sign in with Apple (ASAuthorizationAppleIDProvider — Apple Guideline 4.8 compliant)
// and Native Share Sheet (UIActivityViewController) for LUDORA (com.emperorsmartsolutions.ludora).
//

#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <AuthenticationServices/AuthenticationServices.h>

extern "C" void UnitySendMessage(const char *obj, const char *method, const char *msg);
extern UIViewController *UnityGetGLViewController(void);

static UIWindow *LudoraKeyWindow(void) {
    for (UIScene *scene in UIApplication.sharedApplication.connectedScenes) {
        if ([scene isKindOfClass:[UIWindowScene class]]) {
            UIWindowScene *ws = (UIWindowScene *)scene;
            for (UIWindow *w in ws.windows) {
                if (w.isKeyWindow) return w;
            }
        }
    }
    for (UIScene *scene in UIApplication.sharedApplication.connectedScenes) {
        if ([scene isKindOfClass:[UIWindowScene class]]) {
            UIWindowScene *ws = (UIWindowScene *)scene;
            if (ws.windows.firstObject) return ws.windows.firstObject;
        }
    }
    return nil;
}

static UIViewController *LudoraTopViewController(void) {
    UIViewController *root = UnityGetGLViewController() ?: LudoraKeyWindow().rootViewController;
    while (root.presentedViewController && !root.presentedViewController.isBeingDismissed) {
        root = root.presentedViewController;
    }
    if (root.presentedViewController && root.presentedViewController.isBeingDismissed) {
        return nil;
    }
    return root;
}

static NSString *LudoraSafeString(const char *cstr) {
    if (!cstr) return @"";
    return [NSString stringWithUTF8String:cstr] ?: @"";
}

@interface LudoraIosAuthController : NSObject <
    ASAuthorizationControllerDelegate,
    ASAuthorizationControllerPresentationContextProviding>
@property (nonatomic, copy) NSString *unityObjectName;
@property (nonatomic, strong) ASAuthorizationController *authController;
@end

@implementation LudoraIosAuthController

+ (instancetype)shared {
    static LudoraIosAuthController *instance = nil;
    static dispatch_once_t onceToken;
    dispatch_once(&onceToken, ^{
        instance = [[LudoraIosAuthController alloc] init];
    });
    return instance;
}

- (void)sendUnityMethod:(NSString *)method message:(NSString *)message {
    NSString *objCopy = [self.unityObjectName copy];
    if (objCopy.length == 0) return;
    NSString *methodCopy = [method copy];
    NSString *msgCopy = [(message ?: @"") copy];
    dispatch_async(dispatch_get_main_queue(), ^{
        UnitySendMessage([objCopy UTF8String], [methodCopy UTF8String], [msgCopy UTF8String]);
    });
}

- (ASPresentationAnchor)presentationAnchorForAuthorizationController:(ASAuthorizationController *)controller {
    UIViewController *vc = LudoraTopViewController();
    return vc.view.window ?: LudoraKeyWindow();
}

- (void)startSignInWithApple:(NSString *)unityObj {
    dispatch_async(dispatch_get_main_queue(), ^{
        if (self.authController != nil) {
            return;
        }
        self.unityObjectName = unityObj;
        ASAuthorizationAppleIDProvider *provider = [[ASAuthorizationAppleIDProvider alloc] init];
        ASAuthorizationAppleIDRequest *request = [provider createRequest];
        request.requestedScopes = @[ASAuthorizationScopeFullName, ASAuthorizationScopeEmail];

        ASAuthorizationController *controller = [[ASAuthorizationController alloc] initWithAuthorizationRequests:@[request]];
        controller.delegate = self;
        controller.presentationContextProvider = self;
        self.authController = controller;
        [controller performRequests];
    });
}

- (void)authorizationController:(ASAuthorizationController *)controller
   didCompleteWithAuthorization:(ASAuthorization *)authorization {
    self.authController = nil;
    if ([authorization.credential isKindOfClass:[ASAuthorizationAppleIDCredential class]]) {
        ASAuthorizationAppleIDCredential *cred = (ASAuthorizationAppleIDCredential *)authorization.credential;
        NSString *idToken = cred.identityToken
            ? [[NSString alloc] initWithData:cred.identityToken encoding:NSUTF8StringEncoding]
            : @"";
        if (idToken.length > 10) {
            [self sendUnityMethod:@"OnAppleSignInSuccess" message:idToken];
            return;
        }
    }
    [self sendUnityMethod:@"OnAppleSignInError" message:@"MISSING_APPLE_ID_TOKEN"];
}

- (void)authorizationController:(ASAuthorizationController *)controller
           didCompleteWithError:(NSError *)error {
    self.authController = nil;
    if (error && error.code == ASAuthorizationErrorCanceled) {
        [self sendUnityMethod:@"OnAppleSignInCancelled" message:@"CANCELLED"];
        return;
    }
    NSString *msg = error.localizedDescription ?: @"APPLE_SIGN_IN_FAILED";
    [self sendUnityMethod:@"OnAppleSignInError" message:msg];
}

- (void)presentShareText:(NSString *)text {
    dispatch_async(dispatch_get_main_queue(), ^{
        UIViewController *vc = LudoraTopViewController();
        if (!vc || text.length == 0) return;
        UIActivityViewController *activity = [[UIActivityViewController alloc] initWithActivityItems:@[text] applicationActivities:nil];
        if (activity.popoverPresentationController) {
            activity.popoverPresentationController.sourceView = vc.view;
            activity.popoverPresentationController.sourceRect = CGRectMake(CGRectGetMidX(vc.view.bounds), CGRectGetMidY(vc.view.bounds), 1, 1);
        }
        [vc presentViewController:activity animated:YES completion:nil];
    });
}

@end

extern "C" {

void LudoraIos_StartSignInWithApple(const char *unityObj) {
    [[LudoraIosAuthController shared] startSignInWithApple:LudoraSafeString(unityObj)];
}

void LudoraIos_ShareText(const char *shareText) {
    [[LudoraIosAuthController shared] presentShareText:LudoraSafeString(shareText)];
}

}
