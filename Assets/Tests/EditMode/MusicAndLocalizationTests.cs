using System.Collections.Generic;
using NUnit.Framework;

namespace LudoVibe.Tests
{
    public sealed class MusicAndLocalizationTests
    {
        [TearDown]
        public void ResetLocalization()
        {
            LocalizationManager.SetLanguage(LocalizationManager.DefaultLanguageCode, persistPrefs: false, notify: false);
        }

        [Test]
        public void CountryCatalog_HasUniqueCodesValidRegionsAndProceduralFlags()
        {
            Assert.GreaterOrEqual(LocalizationManager.Countries.Length, 25, "Expected broad global country-wise language coverage");
            var seenCodes = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

            foreach (var c in LocalizationManager.Countries)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.Code));
                Assert.IsTrue(seenCodes.Add(c.Code), $"Duplicate language code: {c.Code}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.CountryIso));
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.CountryName));
                Assert.IsFalse(string.IsNullOrWhiteSpace(c.NativeName));

                var flag = LudoArtFactory.GetCountryFlagSprite(c.CountryIso);
                Assert.IsNotNull(flag, $"Missing procedural flag sprite for ISO {c.CountryIso}");
                Assert.Greater(flag.texture.width, 0);
                Assert.Greater(flag.texture.height, 0);
            }

            Assert.Greater(LocalizationManager.GetByRegion(LanguageRegion.India).Count, 5);
            Assert.Greater(LocalizationManager.GetByRegion(LanguageRegion.Asia).Count, 5);
            Assert.Greater(LocalizationManager.GetByRegion(LanguageRegion.Europe).Count, 4);
            Assert.Greater(LocalizationManager.GetByRegion(LanguageRegion.Americas).Count, 2);
            Assert.Greater(LocalizationManager.GetByRegion(LanguageRegion.MiddleEast).Count, 3);
            Assert.AreEqual(LocalizationManager.Countries.Length, LocalizationManager.GetByRegion(LanguageRegion.All).Count);
        }

        [Test]
        public void EnglishDefault_PreservesExactUiCopy()
        {
            LocalizationManager.SetLanguage("en", persistPrefs: false, notify: false);
            Assert.AreEqual("SETTINGS", LocalizationManager.T("settings.title", "SETTINGS"));
            Assert.AreEqual("REWARDS", LocalizationManager.T("nav.rewards", "REWARDS"));
            Assert.AreEqual("EVENTS", LocalizationManager.T("nav.events", "EVENTS"));
            Assert.AreEqual("START MATCH", LocalizationManager.T("setup.start_match", "START MATCH"));
            Assert.AreEqual("Watch (2/5)", LocalizationManager.TF("shop.watch_fmt", "Watch ({0}/{1})", 2, 5));
        }

        [Test]
        public void EveryCountryLanguage_TranslatesCoreKeysWithoutEmptyStrings()
        {
            string[] coreKeys = { "settings.title", "nav.home", "nav.shop", "lobby.mode_ai", "setup.start_match", "lang.select_title" };
            foreach (var c in LocalizationManager.Countries)
            {
                LocalizationManager.SetLanguage(c.Code, persistPrefs: false, notify: false);
                foreach (var k in coreKeys)
                {
                    string val = LocalizationManager.T(k, "FALLBACK");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(val), $"Empty translation for {c.Code}/{k}");
                    Assert.AreNotEqual("FALLBACK", val, $"Missing key fallback for {c.Code}/{k}");
                }
            }
        }

        [Test]
        public void ArabicShaper_ConnectsGlyphsAndPreservesEmbeddedDigits()
        {
            string shaped = LocalizationManager.ShapeArabicRtl("العربية 500");
            Assert.IsFalse(string.IsNullOrEmpty(shaped));
            Assert.IsTrue(shaped.Contains("500"), "Embedded ASCII digits must remain LTR inside shaped Arabic strings");
            Assert.AreNotEqual("العربية 500", shaped, "Arabic text must be shaped into presentation forms & visual RTL order");
        }

        [Test]
        public void IndicMatraReorderer_MovesPreBaseMatrasBeforeConsonant()
        {
            // Hindi 'हि' = ह (\u0939) + ि (\u093F) -> visual order ि + ह
            string reorderedHi = LocalizationManager.ReorderIndicPreBaseMatras("\u0939\u093F");
            Assert.AreEqual("\u093F\u0939", reorderedHi);

            // Gujarati 'સિ' = સ (\u0AB8) + િ (\u0ABF) -> visual order િ + સ
            string reorderedGu = LocalizationManager.ReorderIndicPreBaseMatras("\u0AB8\u0ABF");
            Assert.AreEqual("\u0ABF\u0AB8", reorderedGu);
        }

        [Test]
        public void SaveMerge_PreservesNewerLanguageCodeAndClampsMusicStyle()
        {
            var local = new PlayerSaveData
            {
                SaveRevision = 1,
                LanguageCode = "en",
                MusicStyleIndex = 0
            };
            var cloud = new PlayerSaveData
            {
                SaveRevision = 3,
                LanguageCode = "gu",
                MusicStyleIndex = 2
            };

            var merged = GameStateManager.MergeSaveData(local, cloud);
            Assert.AreEqual("gu", merged.LanguageCode);
            Assert.AreEqual(2, merged.MusicStyleIndex);

            cloud.MusicStyleIndex = 99;
            var clamped = GameStateManager.MergeSaveData(local, cloud);
            Assert.AreEqual(2, clamped.MusicStyleIndex, "Out-of-range MusicStyleIndex must clamp safely");
        }
    }
}
