using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class ForceUpdateServiceTests
    {
        private string _cachedJson;

        private ForceUpdateService CreateService(
            long currentCode = 2,
            string currentName = "1.0.1",
            string packageName = "com.emperorsmartsolutions.ludora")
        {
            _cachedJson = string.Empty;
            return new ForceUpdateService(
                packageNameProvider: () => packageName,
                versionCodeProvider: () => currentCode,
                versionNameProvider: () => currentName,
                cacheReader: () => _cachedJson,
                cacheWriter: json => _cachedJson = json ?? string.Empty,
                cacheClearer: () => _cachedJson = string.Empty);
        }

        [Test]
        public void VersionCodeBelowMinimum_RequiresUpdate_AndCachesFloor()
        {
            var svc = CreateService(currentCode: 2, currentName: "1.0.1");
            var eval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionCode = 3,
                LatestVersionName = "1.0.2",
                UpdateMessage = "Please update Ludora."
            }, fromRemote: true);

            Assert.IsTrue(eval.IsUpdateRequired);
            Assert.IsFalse(eval.FromCache);
            Assert.AreEqual("1.0.2", eval.LatestVersionName);
            Assert.AreEqual("Please update Ludora.", eval.Message);
            Assert.AreEqual("market://details?id=com.emperorsmartsolutions.ludora", eval.PlayStoreMarketUrl);
            Assert.AreEqual("https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora", eval.PlayStoreHttpsUrl);
            Assert.IsNotEmpty(_cachedJson, "Active mandatory floor must be persisted to block offline bypass.");
        }

        [Test]
        public void VersionCodeEqualOrAboveMinimum_AllowsApp_AndClearsCache()
        {
            var svc = CreateService(currentCode: 3, currentName: "1.0.2");
            _cachedJson = "{\"Enabled\":true,\"MinSupportedVersionCode\":3}";

            var eval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionCode = 3
            }, fromRemote: true);

            Assert.IsFalse(eval.IsUpdateRequired);
            Assert.IsEmpty(_cachedJson);
        }

        [Test]
        public void DisabledPolicy_AllowsOldVersion_AndRemoteRollbackClearsCache()
        {
            var svc = CreateService(currentCode: 1, currentName: "1.0.0");
            _cachedJson = "{\"Enabled\":true,\"MinSupportedVersionCode\":5}";

            var eval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = false,
                MinSupportedVersionCode = 5
            }, fromRemote: true);

            Assert.IsFalse(eval.IsUpdateRequired);
            Assert.AreEqual("disabled", eval.Reason);
            Assert.IsEmpty(_cachedJson);
        }

        [Test]
        public void SemVerFloor_ComparesNumericVersionsProperly()
        {
            var svc = CreateService(currentCode: 0, currentName: "1.0.9");
            var eval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionName = "1.0.10"
            }, fromRemote: true);
            Assert.IsTrue(eval.IsUpdateRequired);

            var okSvc = CreateService(currentCode: 0, currentName: "1.1.0");
            var okEval = okSvc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionName = "1.0.10"
            }, fromRemote: true);
            Assert.IsFalse(okEval.IsUpdateRequired);
        }

        [Test]
        public void OfflineWithNoCache_FailsOpen_SoOutageNeverLocksPlayers()
        {
            var svc = CreateService(currentCode: 2, currentName: "1.0.1");
            var eval = svc.EvaluateRemotePolicy(null, fromRemote: false);
            Assert.IsFalse(eval.IsUpdateRequired);
        }

        [Test]
        public void OfflineWithCachedFloor_KeepsOldBuildLocked_AntiBypass()
        {
            var svc = CreateService(currentCode: 2, currentName: "1.0.1");
            svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionCode = 3,
                LatestVersionName = "1.0.2"
            }, fromRemote: true);
            Assert.IsNotEmpty(_cachedJson);

            // Simulate user turning off internet and relaunching old version
            var offlineEval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = false,
                MinSupportedVersionCode = 0
            }, fromRemote: false);

            Assert.IsTrue(offlineEval.IsUpdateRequired);
            Assert.IsTrue(offlineEval.FromCache);
            Assert.IsNotEmpty(_cachedJson);
        }

        [Test]
        public void AfterUserUpdates_OfflineLaunchClearsCachedFloor_AndOpensNormally()
        {
            string sharedCache = string.Empty;
            var oldSvc = new ForceUpdateService(
                () => "com.emperorsmartsolutions.ludora",
                () => 2,
                () => "1.0.1",
                () => sharedCache,
                j => sharedCache = j,
                () => sharedCache = string.Empty);

            oldSvc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionCode = 3
            }, fromRemote: true);
            Assert.IsNotEmpty(sharedCache);

            var updatedSvc = new ForceUpdateService(
                () => "com.emperorsmartsolutions.ludora",
                () => 3,
                () => "1.0.2",
                () => sharedCache,
                j => sharedCache = j,
                () => sharedCache = string.Empty);

            var eval = updatedSvc.EvaluateCachedOnly();
            Assert.IsFalse(eval.IsUpdateRequired);
            Assert.IsEmpty(sharedCache);
        }

        [Test]
        public void PlayStoreUrlAllowlist_RejectsPhishingAndUnsafeSchemes()
        {
            ForceUpdateService.ResolvePlayStoreUrls(
                "com.emperorsmartsolutions.ludora",
                "https://evil-site.example/store/apps/details?id=com.emperorsmartsolutions.ludora",
                out string m1, out string h1);
            Assert.AreEqual("https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora", h1);
            Assert.AreEqual("market://details?id=com.emperorsmartsolutions.ludora", m1);

            ForceUpdateService.ResolvePlayStoreUrls(
                "com.emperorsmartsolutions.ludora",
                "javascript:alert(1)",
                out string m2, out string h2);
            Assert.AreEqual("https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora", h2);
            Assert.AreEqual("market://details?id=com.emperorsmartsolutions.ludora", m2);

            ForceUpdateService.ResolvePlayStoreUrls(
                "com.emperorsmartsolutions.ludora",
                "http://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora",
                out string m3, out string h3);
            Assert.AreEqual("https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora", h3);

            ForceUpdateService.ResolvePlayStoreUrls(
                "com.emperorsmartsolutions.ludora",
                "https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora&hl=en_IN",
                out string m4, out string h4);
            Assert.AreEqual("https://play.google.com/store/apps/details?id=com.emperorsmartsolutions.ludora&hl=en_IN", h4);
        }

        [Test]
        public void TryParseVersion_HandlesEdgeCasesSafely()
        {
            Assert.IsTrue(ForceUpdateService.TryParseVersion("v1.2.3-beta", out var p1));
            Assert.AreEqual(0, ForceUpdateService.CompareVersionParts(p1, new[] { 1, 2, 3 }));
            Assert.IsTrue(ForceUpdateService.TryParseVersion("1.2", out var p2));
            Assert.AreEqual(0, ForceUpdateService.CompareVersionParts(p2, new[] { 1, 2, 0 }));
            Assert.IsFalse(ForceUpdateService.TryParseVersion("not-a-version", out _));
            Assert.IsFalse(ForceUpdateService.TryParseVersion("", out _));
        }

        [Test]
        public void EditorZeroVersionCode_DoesNotFalselyLockOnCodeOnlyRule()
        {
            var svc = CreateService(currentCode: 0, currentName: "1.0.1");
            var eval = svc.EvaluateRemotePolicy(new ForceUpdatePolicy
            {
                Enabled = true,
                MinSupportedVersionCode = 99
            }, fromRemote: true);
            Assert.IsFalse(eval.IsUpdateRequired);
        }
    }
}
