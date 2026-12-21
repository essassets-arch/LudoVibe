using NUnit.Framework;
using UnityEngine;

namespace LudoVibe.Tests
{
    [TestFixture]
    public sealed class SafeAreaAndDiagnosticsTests
    {
        [Test]
        public void SafeAreaMath_Desktop16x9_KeepsExactIdentityLayout()
        {
            var layout = SafeAreaViewportMath.ComputeLayout(1920, 1080, new Rect(0, 0, 1920, 1080));
            Assert.AreEqual(0f, layout.AnchoredPosition.x, 0.01f);
            Assert.AreEqual(0f, layout.AnchoredPosition.y, 0.01f);
            Assert.AreEqual(1f, layout.UniformScale, 0.001f);
            Assert.IsFalse(layout.IsFullScreenPortrait);
            Assert.AreEqual(1080f, layout.SizeDelta.x, 0.01f);
            Assert.AreEqual(1920f, layout.SizeDelta.y, 0.01f);
        }

        [Test]
        public void SafeAreaMath_Classic9x16NoNotch_KeepsExactIdentityLayout()
        {
            var layout = SafeAreaViewportMath.ComputeLayout(1080, 1920, new Rect(0, 0, 1080, 1920));
            Assert.AreEqual(0f, layout.AnchoredPosition.x, 0.01f);
            Assert.AreEqual(0f, layout.AnchoredPosition.y, 0.01f);
            Assert.AreEqual(1f, layout.UniformScale, 0.001f);
            Assert.IsTrue(layout.IsFullScreenPortrait);
            Assert.AreEqual(0f, layout.TopInset, 0.01f);
            Assert.AreEqual(0f, layout.BottomInset, 0.01f);
        }

        [Test]
        public void SafeAreaMath_PhoneWithTopNotchAndBottomGestureBar_FitsInsideSafeArea()
        {
            // 1080x1920 screen with 96px top notch & 64px bottom gesture pill -> safe height = 1760
            var safe = new Rect(0, 64, 1080, 1760);
            var layout = SafeAreaViewportMath.ComputeLayout(1080, 1920, safe);

            // Uniform scale fits 1760 / 1920 = 0.91666...
            Assert.AreEqual(1760f / 1920f, layout.UniformScale, 0.001f);
            // Center shifted down by (64 - 96) / 2 = -16px so top clears notch & bottom clears gesture bar
            Assert.AreEqual(0f, layout.AnchoredPosition.x, 0.01f);
            Assert.AreEqual(-16f, layout.AnchoredPosition.y, 0.01f);

            // Resulting top/bottom edges must remain strictly inside safe bounds [-896..+864]
            float halfScaledH = 960f * layout.UniformScale;
            Assert.LessOrEqual(layout.AnchoredPosition.y + halfScaledH, 864.01f);
            Assert.GreaterOrEqual(layout.AnchoredPosition.y - halfScaledH, -896.01f);
        }

        [Test]
        public void SafeAreaMath_Tall20x9PunchHoleAbovePortraitBox_ExpandsEdgeToEdgeFullScreenWithSafeInsets()
        {
            // 1080x2400 modern Android phone with 96px top punch-hole & 68px bottom gesture bar:
            // Must fill 100% edge-to-edge (1080x2400, zero black bars!) while returning exact HUD insets.
            var safe = new Rect(0, 68, 1080, 2400 - 96 - 68);
            var layout = SafeAreaViewportMath.ComputeLayout(1080, 2400, safe);

            Assert.IsTrue(layout.IsFullScreenPortrait, "Tall 20:9 phone must run full-screen edge-to-edge");
            Assert.AreEqual(1f, layout.UniformScale, 0.001f);
            Assert.AreEqual(0f, layout.AnchoredPosition.y, 0.01f);
            Assert.AreEqual(1080f, layout.SizeDelta.x, 0.01f);
            Assert.AreEqual(2400f, layout.SizeDelta.y, 0.01f);
            Assert.AreEqual(96f, layout.TopInset, 0.01f);
            Assert.AreEqual(68f, layout.BottomInset, 0.01f);
        }

        [Test]
        public void CrashDiagnostics_SanitizeValue_StripsNewlinesAndClampsLength()
        {
            Assert.AreEqual("none", CrashDiagnosticsService.SanitizeValue(null));
            Assert.AreEqual("Lobby Screen", CrashDiagnosticsService.SanitizeValue("  Lobby\r\nScreen  "));
            string longVal = new string('A', 120);
            Assert.AreEqual(64, CrashDiagnosticsService.SanitizeValue(longVal).Length);
        }
    }
}
