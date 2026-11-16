using System.Collections.Generic;
using System.IO;
using System.Linq;
using FizzWare.NBuilder;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Organizer;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.OrganizerTests
{
    [TestFixture]
    public class OnePacePathHandlingFixture : CoreTest<FileNameBuilder>
    {
        private NamingConfig _namingConfig;

        [SetUp]
        public void Setup()
        {
            _namingConfig = NamingConfig.Default;
            _namingConfig.RenameEpisodes = true;

            Mocker.GetMock<INamingConfigService>()
                  .Setup(c => c.GetConfig()).Returns(_namingConfig);

            Mocker.GetMock<IQualityDefinitionService>()
                .Setup(v => v.Get(Moq.It.IsAny<Quality>()))
                .Returns<Quality>(v => Quality.DefaultQualityDefinitions.First(c => c.Quality == v));
        }

        [Test]
        public void should_preserve_trailing_space_in_series_path_for_onepace_fallback_mode()
        {
            var series = Builder<Series>.CreateNew()
                .With(s => s.TvdbId = 9000000)
                .With(s => s.Title = "One Pace")
                .With(s => s.Path = "/media/anime/One Pace ")
                .With(s => s.SeasonFolder = true)
                .Build();

            var seasonPath = Subject.BuildSeasonPath(series, 35);

            var expectedPrefix = Path.Combine("/media", "anime", "One Pace ") + Path.DirectorySeparatorChar;
            seasonPath.Should().StartWith(expectedPrefix);
            seasonPath.Should().Contain("Season 35");
        }

        [Test]
        public void should_not_have_trailing_space_in_renamed_root_mode()
        {
            var series = Builder<Series>.CreateNew()
                .With(s => s.TvdbId = 9000000)
                .With(s => s.Title = "One Pace")
                .With(s => s.Path = "/media/anime/One Pace")
                .With(s => s.SeasonFolder = true)
                .Build();

            var seasonPath = Subject.BuildSeasonPath(series, 35);

            var expectedPrefix = Path.Combine("/media", "anime", "One Pace") + Path.DirectorySeparatorChar;
            seasonPath.Should().StartWith(expectedPrefix);
            seasonPath.Should().NotContain("One Pace " + Path.DirectorySeparatorChar);
        }

        [Test]
        public void should_use_library_season_folder_for_divergent_arcs()
        {
            var series = Builder<Series>.CreateNew()
                .With(s => s.TvdbId = 9000000)
                .With(s => s.Title = "One Pace")
                .With(s => s.Path = "/media/anime/One Pace")
                .With(s => s.SeasonFolder = true)
                .Build();

            Subject.BuildSeasonPath(series, 36).Should().EndWith("Season 36");
            Subject.BuildSeasonPath(series, 37).Should().EndWith("Season 37");
        }

        [Test]
        public void build_file_path_should_preserve_trailing_space_fallback_root_and_use_library_season()
        {
            var series = Builder<Series>.CreateNew()
                .With(s => s.TvdbId = 9000000)
                .With(s => s.Title = "One Pace")
                .With(s => s.Path = "/media/anime/One Pace ")
                .With(s => s.SeasonFolder = true)
                .Build();

            var episodes = new List<Episode>
            {
                Builder<Episode>.CreateNew()
                    .With(e => e.SeasonNumber = 36)
                    .With(e => e.EpisodeNumber = 20)
                    .With(e => e.Title = "Onigashima 20")
                    .Build()
            };

            var episodeFile = Builder<EpisodeFile>.CreateNew()
                .With(f => f.Quality = new QualityModel(Quality.WEBDL1080p))
                .With(f => f.ReleaseGroup = "One Pace")
                .Build();

            var path = Subject.BuildFilePath(episodes, series, episodeFile, ".mkv");

            var expectedPrefix = Path.Combine("/media", "anime", "One Pace ") + Path.DirectorySeparatorChar;
            path.Should().StartWith(expectedPrefix);
            path.Should().Contain(Path.Combine("Season 36"));
        }
    }
}
