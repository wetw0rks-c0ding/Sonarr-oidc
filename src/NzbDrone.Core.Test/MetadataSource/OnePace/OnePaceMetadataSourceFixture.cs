using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource;
using NzbDrone.Core.MetadataSource.OnePace;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.MetadataSource.OnePace
{
    [TestFixture]
    public class OnePaceMetadataSourceFixture : CoreTest<SeriesMetadataProxy>
    {
        private const int ReservedId = 9000000;

        [SetUp]
        public void Setup()
        {
            Mocker.SetConstant<ISkyHookSeriesMetadata>(Mocker.GetMock<ISkyHookSeriesMetadata>().Object);
            Mocker.SetConstant<IOnePaceMetadataProvider>(Mocker.GetMock<IOnePaceMetadataProvider>().Object);
        }

        [Test]
        public void ReservedId_9000000_DoesNotCallSkyHook()
        {
            var onePaceSeries = new Series
            {
                TvdbId = ReservedId,
                Title = "One Pace"
            };
            var episodes = new List<Episode>();

            Mocker.GetMock<IOnePaceMetadataProvider>()
                .Setup(v => v.GetSeriesInfo(ReservedId, Language.English, It.IsAny<string>()))
                .Returns(Tuple.Create(onePaceSeries, episodes));

            var result = Subject.GetSeriesInfo(ReservedId, Language.English, "standard");

            result.Item1.TvdbId.Should().Be(ReservedId);
            Mocker.GetMock<ISkyHookSeriesMetadata>()
                .Verify(v => v.GetSeriesInfo(It.IsAny<int>(), It.IsAny<Language>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void NonReservedId_StillUsesSkyHook()
        {
            const int tvdbId = 12345;
            var skySeries = new Series { TvdbId = tvdbId };
            var episodes = new List<Episode>();

            Mocker.GetMock<ISkyHookSeriesMetadata>()
                .Setup(v => v.GetSeriesInfo(tvdbId, Language.English, It.IsAny<string>()))
                .Returns(Tuple.Create(skySeries, episodes));

            var result = Subject.GetSeriesInfo(tvdbId, Language.English, "standard");

            result.Item1.TvdbId.Should().Be(tvdbId);
            Mocker.GetMock<IOnePaceMetadataProvider>()
                .Verify(v => v.GetSeriesInfo(It.IsAny<int>(), It.IsAny<Language>(), It.IsAny<string>()), Times.Never());
        }

        [Test]
        public void Seasons_ShouldUseLibrarySeason_S36SyntheticOnigashima47_S37LibrarySeason37()
        {
            var onePaceSeries = new Series
            {
                TvdbId = ReservedId,
                Title = "One Pace",
                Seasons = new List<Season>
                {
                    new Season { SeasonNumber = 36 },
                    new Season { SeasonNumber = 37 }
                }
            };

            var episodes = Enumerable.Range(1, 47).Select(i => new Episode { SeasonNumber = 36, EpisodeNumber = i }).ToList();
            episodes.AddRange(Enumerable.Range(1, 14).Select(i => new Episode { SeasonNumber = 37, EpisodeNumber = i }));

            Mocker.GetMock<IOnePaceMetadataProvider>()
                .Setup(v => v.GetSeriesInfo(ReservedId, Language.English, It.IsAny<string>()))
                .Returns(Tuple.Create(onePaceSeries, episodes));

            var result = Subject.GetSeriesInfo(ReservedId, Language.English, "standard");

            result.Item1.Seasons.Select(s => s.SeasonNumber).Should().Contain(new[] { 36, 37 });
            result.Item2.Count(e => e.SeasonNumber == 36).Should().Be(47);
            result.Item2.Count(e => e.SeasonNumber == 37).Should().Be(14);
        }
    }
}
