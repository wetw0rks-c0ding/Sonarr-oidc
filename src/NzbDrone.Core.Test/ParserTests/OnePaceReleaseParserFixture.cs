using System;
using System.IO;
using System.Reflection;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class OnePaceReleaseParserFixture : CoreTest
    {
        [OneTimeSetUp]
        public void SetupFixtureMetadata()
        {
            var metadataPath = Path.Combine(TestContext.CurrentContext.TestDirectory, "Files", "OnePace", "onepace-arcs.fixture.json");
            Environment.SetEnvironmentVariable("ONEPACE_METADATA_TABLE_PATH", metadataPath);
            ResetParserCache();
        }

        [OneTimeTearDown]
        public void CleanupFixtureMetadata()
        {
            Environment.SetEnvironmentVariable("ONEPACE_METADATA_TABLE_PATH", null);
            ResetParserCache();
        }

        [Test]
        public void Parse_OwnedBeforeCandidateMatching_BaselineInputs()
        {
            // Baseline (stock parse would yield season=0, episodeNumbers=[], seriesTitle="[607")
            var first = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][607-608] Fishman Island 03 [1080p][C3961CBC].mkv");
            first.Should().NotBeNull();
            first.SeriesTitle.Should().Be("One Pace");
            first.SeasonNumbers.Should().ContainSingle().Which.Should().Be(29);
            first.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(3);

            var second = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][953-954] Wano 29 [1080p][5C7E0604].mkv");
            second.Should().NotBeNull();
            second.SeriesTitle.Should().Be("One Pace");
            second.SeasonNumbers.Should().ContainSingle().Which.Should().Be(35);
            second.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(29);

            var wano03 = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][911-912] Wano 03 [1080p][A0000DAF].mkv");
            wano03.Should().NotBeNull();
            wano03.SeriesTitle.Should().Be("One Pace");
            wano03.SeasonNumbers.Should().ContainSingle().Which.Should().Be(35);
            wano03.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(3);

            var onigashima = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][1000] Onigashima 20 - Straw Hat Luffy.mp4");
            onigashima.Should().NotBeNull();
            onigashima.SeriesTitle.Should().Be("One Pace");
            onigashima.SeasonNumbers.Should().ContainSingle().Which.Should().Be(36);
            onigashima.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(20);
        }

        [Test]
        public void Parse_ShouldReadEpisodeNumberBeforeSubtitleSeparator()
        {
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][1000] Onigashima 20 - The 2 Emperors.mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(36);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(20);
        }

        [Test]
        public void Parse_ShouldNotThrow_OnOutOfRangeChapterNumbers()
        {
            Action act = () => NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][999999999999999999999] UnknownArc 01 [1080p][12345678].mkv");

            act.Should().NotThrow();
        }

        [Test]
        public void Parses_OnePace_SxxExx_WithoutChapterBracket()
        {
            var skypiea = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace] S16E20 - Skypiea 20 - EP.189.v1.1080p.mp4");
            skypiea.Should().NotBeNull();
            skypiea.SeriesTitle.Should().Be("One Pace");
            skypiea.SeasonNumbers.Should().ContainSingle().Which.Should().Be(16);
            skypiea.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(20);

            var romanceDawn = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace] S01E01 - Romance Dawn 01 [1080p][FB72C13F].mp4");
            romanceDawn.Should().NotBeNull();
            romanceDawn.SeriesTitle.Should().Be("One Pace");
            romanceDawn.SeasonNumbers.Should().ContainSingle().Which.Should().Be(1);
            romanceDawn.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(1);
        }

        [Test]
        public void Parses_OnePace_FullForm_WithChapterBracket()
        {
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][603-604] Fishman Island 01 [720p][En Sub][7E4F8209].mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(29);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(1);
        }

        [Test]
        public void BracketedSxxExx_IsPreservedInIdentitySegment()
        {
            // The second bracket is the identifier itself, not chapter metadata. The
            // explicit matcher must see it instead of it being stripped as a chapter block.
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][S16E20].mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(16);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(20);
        }

        [Test]
        public void ChapterBracket_StillStripped()
        {
            // Regression: a real numeric chapter range must still be removed so the
            // arc/chapter path (not the explicit matcher) resolves the episode.
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][603-604] Fishman Island 01 [720p][En Sub][7E4F8209].mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(29);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(1);
        }

        [Test]
        public void CommaChapterList_StillStripped()
        {
            // Chapter bracket with a comma-separated list and a range. The "is chapters"
            // check must accept commas, spaces and ranges (including open-ended ones).
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][159, 161-162] Arabasta 03 [1080p][73003149].mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(14);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(3);
        }

        [Test]
        public void ChapterRange_IsNotUsedAsEpisodeNumber()
        {
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][1044-1045] Wano 46 [1080p][FEEDFACE].mp4");

            parsed.Should().NotBeNull();
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(35);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(46);
        }

        [Test]
        public void SubtitleSxxExx_DoesNotOverrideArcIdentity()
        {
            // An explicit SxxExx in the subtitle (after " - ") must never win over the
            // arc identity in the leading segment. The arc path resolves this to S36E20.
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][1000] Onigashima 20 - Watching S01E01 [1080p].mp4");

            parsed.Should().NotBeNull();
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(36);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(20);
        }

        [TestCase("[One Pace] S16E20 - Skypiea 20 - EP.189.v1.1080p.mp4", 16, 20)]
        [TestCase("[One Pace] S16E27 - Skypiea 27 - EP.207[CUT].mp4", 16, 27)]
        [TestCase("[One Pace] S16E28 - Skypiea 28 - EP.225[CUT].mp4", 16, 28)]
        public void SkypieaFiles_WithEpReference_AndCutSuffix_Resolve(string title, int season, int episode)
        {
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle(title);

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(season);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(episode);
        }

        [Test]
        public void SingleBracket_ChapterOnly_NoCrc_StillResolves()
        {
            var parsed = NzbDrone.Core.Parser.Parser.ParseTitle("[One Pace][999] Onigashima 19 - The Sake I Brewed to Drink With You.mp4");

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.Should().Be("One Pace");
            parsed.SeasonNumbers.Should().ContainSingle().Which.Should().Be(36);
            parsed.EpisodeNumbers.Should().ContainSingle().Which.Should().Be(19);
        }

        private static void ResetParserCache()
        {
            var type = typeof(NzbDrone.Core.Parser.OnePaceReleaseParser);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;

            type.GetField("_table", flags)?.SetValue(null, null);
            type.GetField("_loadSucceeded", flags)?.SetValue(null, false);
            type.GetField("_nextRetryUtc", flags)?.SetValue(null, DateTime.MinValue);
        }
    }
}
