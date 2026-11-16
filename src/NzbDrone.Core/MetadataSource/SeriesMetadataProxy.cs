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
            var lowerTitle = title?.ToLowerInvariant();

            if (lowerTitle != null && (lowerTitle.StartsWith("tvdb:9000000") || lowerTitle.StartsWith("tvdbid:9000000") || lowerTitle == "9000000"))
            {
                return _onePace.SearchForNewSeries(title, language);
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
