using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.Test.OrganizerTests
{
    [TestFixture]
    public class OnePacePathFixture : CoreTest
    {
        [Test]
        public void should_preserve_trailing_space_for_onepace_fallback_root()
        {
            var path = "/media/anime/One Pace ";
            OnePacePath.NormalizeSeriesPath(path).Should().Be("/media/anime/One Pace ");
        }

        [Test]
        public void should_not_add_trailing_space_for_renamed_root()
        {
            var path = "/media/anime/One Pace";
            OnePacePath.NormalizeSeriesPath(path).Should().Be("/media/anime/One Pace");
        }

        [Test]
        public void should_use_library_season_for_divergent_arcs()
        {
            OnePacePath.GetLibrarySeasonFolder(36).Should().Be("Season 36");
            OnePacePath.GetLibrarySeasonFolder(37).Should().Be("Season 37");
        }
    }
}
