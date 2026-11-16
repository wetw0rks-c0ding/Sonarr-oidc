using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.ParserTests
{
    [TestFixture]
    public class OnePaceReleaseParserFixture : CoreTest
    {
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
    }
}
