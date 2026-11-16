using System;
using System.Collections.Generic;
using NzbDrone.Core.Languages;
using NzbDrone.Core.MetadataSource.OnePace;
using NzbDrone.Core.MetadataSource.SkyHook;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource
{
    public class SeriesMetadataProxy : IProvideSeriesInfo, ISearchForNewSeries
    {
        private const int ReservedOnePaceId = 9000000;

        private readonly ISkyHookSeriesMetadata _skyHook;
        private readonly IOnePaceMetadataProvider _onePace;

        public SeriesMetadataProxy(ISkyHookSeriesMetadata skyHook, IOnePaceMetadataProvider onePace)
        {
            _skyHook = skyHook;
            _onePace = onePace;
        }

        public Tuple<Series, List<Episode>> GetSeriesInfo(int tvdbSeriesId, Language language, string seasonType)
        {
            if (tvdbSeriesId == ReservedOnePaceId)
            {
                return _onePace.GetSeriesInfo(tvdbSeriesId, language, seasonType);
            }

            return _skyHook.GetSeriesInfo(tvdbSeriesId, language, seasonType);
        }

        public List<Series> SearchForNewSeries(string title, Language language)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return _skyHook.SearchForNewSeries(title, language);
            }

            var normalized = title.Trim().ToLowerInvariant();

            if (normalized == "tvdb:9000000" || normalized == "tvdbid:9000000" || normalized == "9000000" || normalized.Contains("one pace"))
            {
                return _onePace?.SearchForNewSeries(title, language) ?? new List<Series>();
            }

            return _skyHook.SearchForNewSeries(title, language);
        }

        public List<Series> SearchForNewSeriesByImdbId(string imdbId, Language language)
        {
            return _skyHook.SearchForNewSeriesByImdbId(imdbId, language);
        }

        public List<Series> SearchForNewSeriesByAniListId(int aniListId, Language language)
        {
            return _skyHook.SearchForNewSeriesByAniListId(aniListId, language);
        }

        public List<Series> SearchForNewSeriesByTmdbId(int tmdbId, Language language)
        {
            return _skyHook.SearchForNewSeriesByTmdbId(tmdbId, language);
        }

        public List<Series> SearchForNewSeriesByMyAnimeListId(int malId, Language language)
        {
            return _skyHook.SearchForNewSeriesByMyAnimeListId(malId, language);
        }
    }
}
