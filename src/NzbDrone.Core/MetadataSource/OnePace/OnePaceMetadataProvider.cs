using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NzbDrone.Common.Extensions;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.OnePace
{
    public class OnePaceMetadataProvider : IOnePaceMetadataProvider
    {
        public const int ReservedSeriesId = 9000000;

        // One Pace episodes are roughly 24 minutes long. AcceptableSizeSpecification rejects
        // a grab when every episode runtime (and the series fallback) is 0, so the metadata
        // provider must supply a value. Do not remove this as "unused".
        public const int DefaultEpisodeRuntime = 24;

        private readonly IHttpClient _httpClient;
        private readonly IConfigService _configService;

        public OnePaceMetadataProvider(IHttpClient httpClient, IConfigService configService)
        {
            _httpClient = httpClient;
            _configService = configService;
        }

        public Tuple<Series, List<Episode>> GetSeriesInfo(int tvdbSeriesId, Language language, string seasonType)
        {
            var table = LoadTable();

            var title = GetString(table, "seriesTitle") ?? "One Pace";

            var series = new Series
            {
                TvdbId = ReservedSeriesId,
                Title = title,
                CleanTitle = Parser.Parser.CleanSeriesTitle(title),
                // RefreshSeriesService copies these onto the stored series on every refresh, so
                // nulls here overwrite what AddSeriesService computed. SortTitle is read with
                // .charAt() by the web UI's A-Z index, which is the live crash. Reuse the same
                // stock helpers SkyHookProxy and AddSeriesService use.
                SortTitle = SeriesTitleNormalizer.Normalize(title, ReservedSeriesId),
                TitleSlug = title.ToUrlSlug(),
                Status = SeriesStatusType.Continuing,
                // Neutral, non-fabricated values for string fields the UI/folder logic reads.
                Overview = string.Empty,
                Network = string.Empty,
                AirTime = string.Empty,
                Monitored = true,
                Seasons = new List<Season>(),
                Images = new List<MediaCover.MediaCover>(),
                Actors = new List<Actor>(),
                Genres = new List<string>(),
                Tags = new HashSet<int>(),
                SeasonFolder = true,
                Runtime = DefaultEpisodeRuntime,
                // Ratings is a reference type (IEmbeddedDocument) copied onto the stored series
                // by RefreshSeriesService on every refresh. The web UI and Discord read
                // ratings.value with no null guard, so a null here is the live crash. Stock
                // Sonarr produces { Votes: 0, Value: 0 } for unrated series: mirror that shape.
                Ratings = new Ratings { Votes = 0, Value = 0m }
            };

            var episodes = new List<Episode>();
            var seasonNumbers = new HashSet<int>();

            if (table.TryGetProperty("arcs", out var arcs) && arcs.ValueKind == JsonValueKind.Array)
            {
                foreach (var arc in arcs.EnumerateArray())
                {
                    if (!arc.TryGetProperty("librarySeason", out var lsProp) || !TryGetInt(lsProp, out var librarySeason))
                    {
                        continue;
                    }

                    if (seasonNumbers.Add(librarySeason))
                    {
                        series.Seasons.Add(new Season
                        {
                            SeasonNumber = librarySeason,
                            Monitored = librarySeason > 0
                        });
                    }

                    if (!arc.TryGetProperty("episodes", out var eps) || eps.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (var ep in eps.EnumerateArray())
                    {
                        var epSeason = librarySeason;
                        if (ep.TryGetProperty("librarySeason", out var epLs) && TryGetInt(epLs, out var epLsValue))
                        {
                            epSeason = epLsValue;
                        }

                        if (seasonNumbers.Add(epSeason))
                        {
                            series.Seasons.Add(new Season
                            {
                                SeasonNumber = epSeason,
                                Monitored = epSeason > 0
                            });
                        }

                        if (!ep.TryGetProperty("arcEpisode", out var arcEpProp) || !TryGetInt(arcEpProp, out var arcEpisode))
                        {
                            continue;
                        }

                        // A positive table duration wins; 0 leaves the series runtime to apply
                        // in AcceptableSizeSpecification (Episode.Runtime is an int, not nullable).
                        var episodeRuntime = 0;
                        if (ep.TryGetProperty("duration", out var durationProp) &&
                            TryGetInt(durationProp, out var duration) &&
                            duration > 0)
                        {
                            episodeRuntime = duration;
                        }

                        var episode = new Episode
                        {
                            TvdbId = 0,
                            SeasonNumber = epSeason,
                            EpisodeNumber = arcEpisode,
                            AbsoluteEpisodeNumber = null,
                            Runtime = episodeRuntime,
                            Title = GetString(ep, "sourceTitle") ?? $"{GetString(arc, "title")} {arcEpisode:00}",
                            Monitored = true
                        };

                        SetEpisodeAirDate(episode, ep, arc);

                        episodes.Add(episode);
                    }
                }
            }

            series.Seasons = series.Seasons.OrderBy(s => s.SeasonNumber).ToList();
            episodes = episodes.OrderBy(e => e.SeasonNumber).ThenBy(e => e.EpisodeNumber).ToList();

            return Tuple.Create(series, episodes);
        }

        public List<Series> SearchForNewSeries(string title, Language language)
        {
            var lower = title?.ToLowerInvariant() ?? string.Empty;

            if (lower.Contains("9000000") || lower.Contains("tvdb:9000000") || lower.Contains("tvdbid:9000000") || lower.Contains("one pace"))
            {
                try
                {
                    var info = GetSeriesInfo(ReservedSeriesId, language, "standard");
                    return new List<Series> { info.Item1 };
                }
                catch
                {
                    return new List<Series>();
                }
            }

            return new List<Series>();
        }

        public List<Series> SearchForNewSeriesByImdbId(string imdbId, Language language)
        {
            return new List<Series>();
        }

        public List<Series> SearchForNewSeriesByAniListId(int aniListId, Language language)
        {
            return new List<Series>();
        }

        public List<Series> SearchForNewSeriesByTmdbId(int tmdbId, Language language)
        {
            return new List<Series>();
        }

        public List<Series> SearchForNewSeriesByMyAnimeListId(int malId, Language language)
        {
            return new List<Series>();
        }

        private JsonElement LoadTable()
        {
            var url = _configService.OnePaceMetadataUrl;
            if (string.IsNullOrWhiteSpace(url))
            {
                url = "https://piracyhub.win/onepace/onepace-arcs.v1.json";
            }

            var request = new HttpRequest(url);
            request.AllowAutoRedirect = true;
            var response = _httpClient.Get(request);
            var doc = JsonDocument.Parse(response.Content);
            return doc.RootElement.Clone();
        }

        private static bool TryGetInt(JsonElement element, out int value)
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value))
            {
                return true;
            }

            if (element.ValueKind == JsonValueKind.String && int.TryParse(element.GetString(), out value))
            {
                return true;
            }

            value = 0;
            return false;
        }

        private static string GetString(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                return prop.GetString();
            }

            return null;
        }

        private static void SetEpisodeAirDate(Episode episode, JsonElement ep, JsonElement arc)
        {
            var date = GetString(ep, "airDateUtc")
                       ?? GetString(ep, "airDate")
                       ?? GetString(ep, "aired")
                       ?? GetString(ep, "firstAired")
                       ?? GetString(arc, "airDateUtc")
                       ?? GetString(arc, "airDate");

            if (DateTime.TryParse(date, out var parsed))
            {
                var utc = parsed.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(parsed, DateTimeKind.Utc)
                    : parsed.ToUniversalTime();

                episode.AirDateUtc = utc;
                episode.AirDate = utc.ToString("yyyy-MM-dd");
                return;
            }

            // fallback that does NOT depend on series Status/FirstAired
            episode.AirDateUtc = DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Utc);
            episode.AirDate = "1970-01-01";
        }
    }
}
