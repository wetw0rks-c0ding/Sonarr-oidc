using System.Linq;
using System.Net;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource.OnePace;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.MetadataSource.OnePace
{
    [TestFixture]
    public class OnePaceMetadataProviderFixture : CoreTest<OnePaceMetadataProvider>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IConfigService>()
                .SetupGet(s => s.OnePaceMetadataUrl)
                .Returns("https://piracyhub.win/onepace/onepace-arcs.v1.json");
        }

        [Test]
        public void GetSeriesInfo_ShouldMapLibrarySeason_RegisterEpisodeSeasonOverride_AndSetAirDateUtc()
        {
            var s36 = new StringBuilder();
            for (var i = 1; i <= 47; i++)
            {
                if (i > 1) s36.Append(',');
                s36.Append($@"{{ ""arcEpisode"": {i}, ""librarySeason"": 36, ""part"": null, ""sourceTitle"": ""[One Pace][x] Onigashima {i:00} [1080p][AAA].mkv"" }}");
            }

            var s37 = new StringBuilder();
            for (var i = 1; i <= 14; i++)
            {
                if (i > 1) s37.Append(',');
                s37.Append($@"{{ ""arcEpisode"": {i}, ""librarySeason"": 37, ""part"": 36, ""sourceTitle"": ""[One Pace][x] Egghead {i:00} [1080p][BBB].mkv"" }}");
            }

            // episode-level librarySeason override that must be registered
            s37.Append(@", { ""arcEpisode"": 15, ""librarySeason"": 38, ""part"": 36, ""sourceTitle"": ""[One Pace][x] Egghead 15 [1080p][BBB].mkv"" }");

            var json = $@"{{
  ""reservedSeriesId"": ""9000000"",
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {{
      ""part"": null,
      ""librarySeason"": 36,
      ""title"": ""Onigashima"",
      ""aliases"": [""Onigashima"", ""Onigashima Paced""],
      ""synthetic"": true,
      ""episodes"": [{s36}]
    }},
    {{
      ""part"": 36,
      ""librarySeason"": 37,
      ""title"": ""Egghead"",
      ""aliases"": [""Egghead""],
      ""synthetic"": false,
      ""episodes"": [{s37}]
    }}
  ]
}}";

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), json, HttpStatusCode.OK));

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            result.Item1.TvdbId.Should().Be(9000000);
            result.Item1.Title.Should().Be("One Pace");
            result.Item1.Seasons.Select(s => s.SeasonNumber).Should().Contain(new[] { 36, 37, 38 });
            result.Item2.Count(e => e.SeasonNumber == 36).Should().Be(47);
            result.Item2.Count(e => e.SeasonNumber == 37).Should().Be(14);
            result.Item2.Count(e => e.SeasonNumber == 38).Should().Be(1);
            result.Item2.Single(e => e.SeasonNumber == 38).EpisodeNumber.Should().Be(15);
            result.Item2.Should().OnlyContain(e => e.AirDateUtc.HasValue);
            result.Item2.Select(e => e.AirDateUtc.Value.Kind).Should().OnlyContain(k => k == System.DateTimeKind.Utc);
        }
    }
}
