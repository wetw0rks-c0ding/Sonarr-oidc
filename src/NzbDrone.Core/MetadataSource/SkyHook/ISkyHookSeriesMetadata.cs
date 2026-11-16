using System;
using System.Collections.Generic;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Tv;

namespace NzbDrone.Core.MetadataSource.SkyHook
{
    public interface ISkyHookSeriesMetadata
    {
        Tuple<Series, List<Episode>> GetSeriesInfo(int tvdbSeriesId, Language language, string seasonType);
        List<Series> SearchForNewSeries(string title, Language language);
        List<Series> SearchForNewSeriesByImdbId(string imdbId, Language language);
        List<Series> SearchForNewSeriesByAniListId(int aniListId, Language language);
        List<Series> SearchForNewSeriesByTmdbId(int tmdbId, Language language);
        List<Series> SearchForNewSeriesByMyAnimeListId(int malId, Language language);
    }
}
