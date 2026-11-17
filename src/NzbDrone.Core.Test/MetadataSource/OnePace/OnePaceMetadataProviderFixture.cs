using System;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource.OnePace;
using NzbDrone.Core.Test.Framework;
using NzbDrone.Core.Tv;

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

        [Test]
        public void SeriesRuntime_IsSet_SoSizeValidationCanPass()
        {
            SetupSingleEpisodeTable(24);

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            // AcceptableSizeSpecification rejects when every episode runtime - and the
            // series fallback - is 0, so the provider must supply a series runtime.
            result.Item1.Runtime.Should().BeGreaterThan(0);
        }

        [Test]
        public void EpisodeRuntime_UsesTableDuration_WhenPresent()
        {
            SetupSingleEpisodeTable(37);

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            result.Item2.Should().ContainSingle().Which.Runtime.Should().Be(37);
        }

        [Test]
        public void EpisodeRuntime_Null_WhenTableDurationMissing()
        {
            SetupSingleEpisodeTable(0);

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            // Episode.Runtime is an int; leaving it at 0 is the "null" sentinel that makes
            // AcceptableSizeSpecification fall back to the series runtime.
            result.Item2.Should().ContainSingle().Which.Runtime.Should().Be(0);
        }

        [Test]
        public void Series_HasNonNullSortTitle()
        {
            SetupSingleEpisodeTable(24);

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            // Same helper stock Sonarr uses (SkyHookProxy/AddSeriesService); it lower-cases
            // and strips punctuation, so "One Pace" normalizes to "one pace". The web UI's
            // A-Z index calls .charAt on this value and crashes when it is null.
            result.Item1.SortTitle.Should().Be("one pace");
        }

        [Test]
        public void Series_HasNonNullTitleSlug()
        {
            SetupSingleEpisodeTable(24);

            var result = Subject.GetSeriesInfo(9000000, Language.English, "standard");

            result.Item1.TitleSlug.Should().NotBeNullOrEmpty();
        }

        [Test]
        public void Series_Ratings_IsZeroObject_NotNull()
        {
            SetupSingleEpisodeTable(24);

            var series = Subject.GetSeriesInfo(9000000, Language.English, "standard").Item1;

            // RefreshSeriesService copies Ratings onto the stored series on every refresh, and
            // the web UI (SeriesIndexRow / SeriesIndexPosterInfo) plus Discord notifications read
            // ratings.value with no null guard. Stock Sonarr produces { Votes: 0, Value: 0 } for
            // unrated series, so mirror that shape instead of leaving the field null.
            series.Ratings.Should().NotBeNull();
            series.Ratings.Votes.Should().Be(0);
            series.Ratings.Value.Should().Be(0m);
        }

        [Test]
        public void SearchForNewSeries_EverySeries_Ratings_SurviveJsonRoundTrip()
        {
            SetupSingleEpisodeTable(24);

            var seriesList = Subject.SearchForNewSeries("one pace", Language.English);

            seriesList.Should().NotBeEmpty();

            // The API serializes series through System.Text.Json (camelCase, newline-delimited
            // resource output); a null Ratings serializes as "ratings": null and crashes the UI.
            var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
            foreach (var series in seriesList)
            {
                var json = JsonSerializer.Serialize(series, options);
                using var doc = JsonDocument.Parse(json);
                var ratings = doc.RootElement.GetProperty("ratings");

                ratings.ValueKind.Should().Be(JsonValueKind.Object);
                ratings.GetProperty("votes").GetInt32().Should().Be(0);
                ratings.GetProperty("value").GetDecimal().Should().Be(0m);
            }
        }

        [Test]
        public void Series_RefreshCopiedFields_AreAllNonNull()
        {
            // RefreshSeriesService.RefreshSeriesInfo copies these fields from the provider
            // result onto the stored series on every refresh, so a null here overwrites what
            // AddSeriesService computed and the crash returns after any refresh. This table
            // covers the string/collection fields that flow to the web UI or folder naming.
            // Nullable dates, numeric ids, Ratings, and the unpopulated external-id strings
            // are intentionally excluded: null is legitimate for those (no fabricated data).
            SetupSingleEpisodeTable(24);

            var series = Subject.GetSeriesInfo(9000000, Language.English, "standard").Item1;

            var fields = new (string Name, Func<Series, object> Getter)[]
            {
                ("Title", s => s.Title),
                ("TitleSlug", s => s.TitleSlug),
                ("CleanTitle", s => s.CleanTitle),
                ("SortTitle", s => s.SortTitle),
                ("Overview", s => s.Overview),
                ("OriginalLanguage", s => s.OriginalLanguage),
                ("Network", s => s.Network),
                ("AirTime", s => s.AirTime),
                ("Images", s => s.Images),
                ("Genres", s => s.Genres),
                ("Actors", s => s.Actors),
                ("SeasonTypes", s => s.SeasonTypes),
                ("MalIds", s => s.MalIds),
                ("AniListIds", s => s.AniListIds)
            };

            foreach (var (name, getter) in fields)
            {
                getter(series).Should().NotBeNull(
                    $"RefreshSeriesService copies {name} onto the stored series on every refresh");
            }
        }

        private void SetupSingleEpisodeTable(int duration)
        {
            var durationJson = duration > 0 ? $@", ""duration"": {duration}" : string.Empty;
            var json = $@"{{
  ""seriesTitle"": ""One Pace"",
  ""arcs"": [
    {{
      ""librarySeason"": 29,
      ""title"": ""Fishman Island"",
      ""episodes"": [
        {{ ""arcEpisode"": 1, ""sourceTitle"": ""Fishman Island 01""{durationJson} }}
      ]
    }}
  ]
}}";

            Mocker.GetMock<IHttpClient>()
                .Setup(s => s.Get(It.IsAny<HttpRequest>()))
                .Returns<HttpRequest>(r => new HttpResponse(r, new HttpHeader(), json, HttpStatusCode.OK));
        }
    }
}
