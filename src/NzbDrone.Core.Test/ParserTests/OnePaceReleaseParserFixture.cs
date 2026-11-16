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
