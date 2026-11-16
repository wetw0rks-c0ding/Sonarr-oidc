namespace NzbDrone.Core.Tv
{
    public static class OnePacePath
    {
        public static string NormalizeSeriesPath(string path)
        {
            if (path == null)
            {
                return null;
            }

            // Fallback mode keeps trailing space verbatim; renamed-root mode has no trailing space.
            // Only trim trailing slashes/backslashes, never trailing spaces.
            return path.TrimEnd('/', '\\');
        }

        public static string GetLibrarySeasonFolder(int librarySeason)
        {
            return $"Season {librarySeason}";
        }
    }
}
