using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.MediaFiles;
using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Parser
{
    public static class OnePaceReleaseParser
    {
        private static readonly object _lock = new object();
        private static OnePaceTable _table;
        private static bool _loadSucceeded;
        private static DateTime _nextRetryUtc = DateTime.MinValue;
        private static readonly TimeSpan LoadRetryDelay = TimeSpan.FromMinutes(5);

        private static readonly Regex MarkerRegex = new Regex(@"\[One Pace\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ChapterRangeRegex = new Regex(@"\[(?<chapters>[^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex CrcRegex = new Regex(@"\[(?<crc>[0-9A-Fa-f]{8})\]", RegexOptions.Compiled);
        private static readonly Regex ResolutionRegex = new Regex(@"\[(?<res>(?:480|720|1080|2160)p)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ExplicitSeasonEpisodeRegex = new Regex(@"(?<![A-Za-z0-9])[Ss](?<season>\d{1,3})[Ee](?<episode>\d{1,4})(?![A-Za-z0-9])", RegexOptions.Compiled);
        // Chapter metadata is a numeric list/range: digits separated by commas, spaces and
        // dashes, optionally open-ended (e.g. "603-604", "159, 161-162", "1058-").
        private static readonly Regex ChapterBracketContentRegex = new Regex(@"^[0-9,\s\-–—]*[0-9][0-9,\s\-–—]*$", RegexOptions.Compiled);

        public static bool IsOnePaceTitle(string title)
        {
            return !string.IsNullOrWhiteSpace(title) && MarkerRegex.IsMatch(title);
        }

        public static ParsedEpisodeInfo TryParse(string title)
        {
            if (!IsOnePaceTitle(title))
            {
                return null;
            }

            var normalizedTitle = NormalizeTitle(title);
            var releaseTitle = FileExtensions.RemoveFileExtension(normalizedTitle).Trim();

            var crc = ExtractCrc(releaseTitle);

            // Library files frequently carry an explicit SxxExx together with a single
            // "[One Pace]" bracket and no [chapters] block (e.g. "[One Pace] S16E20 -
            // Skypiea 20 - EP.189.v1.1080p.mp4"). Prefer that explicit number pair - it is
            // authoritative and does not need arc/chapter resolution against the table.
            // It is only authoritative in the leading identity segment; subtitle text after
            // the " - " separator must never contribute a season/episode.
            var explicitNumbers = ExtractExplicitSeasonEpisode(ExtractIdentitySegment(releaseTitle));
            if (explicitNumbers.HasValue)
            {
                return BuildResult(title, normalizedTitle, crc, explicitNumbers.Value.Season, explicitNumbers.Value.Episode);
            }

            var chapterRange = ExtractChapterRange(releaseTitle);
            var arcEpisode = ExtractArcEpisode(releaseTitle);
            var arcName = ExtractArcName(releaseTitle);

            if (string.IsNullOrWhiteSpace(arcName) || arcEpisode == null)
            {
                return null;
            }

            var table = GetTable();
            var resolved = Resolve(table, arcName, chapterRange, crc, arcEpisode.Value);
            if (resolved == null)
            {
                return null;
            }

            return BuildResult(title, normalizedTitle, crc, resolved.Value.LibrarySeason, resolved.Value.ArcEpisode);
        }

        private static ParsedEpisodeInfo BuildResult(string title, string normalizedTitle, string crc, int season, int episode)
        {
            return new ParsedEpisodeInfo
            {
                ReleaseTitle = FileExtensions.RemoveFileExtension(title),
                SeriesTitle = "One Pace",
                SeriesTitleInfo = new SeriesTitleInfo
                {
                    Title = "One Pace",
                    TitleWithoutYear = "One Pace",
                    Year = 0
                },
                SeasonNumbers = new List<int> { season },
                EpisodeNumbers = new[] { episode },
                AbsoluteEpisodeNumbers = Array.Empty<int>(),
                SpecialAbsoluteEpisodeNumbers = Array.Empty<decimal>(),
                Languages = LanguageParser.ParseLanguages(normalizedTitle),
                Quality = QualityParser.ParseQuality(title),
                ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(FileExtensions.RemoveFileExtension(title)),
                ReleaseHash = crc
            };
        }

        private static (int Season, int Episode)? ExtractExplicitSeasonEpisode(string title)
        {
            var match = ExplicitSeasonEpisodeRegex.Match(title);
            if (!match.Success)
            {
                return null;
            }

            if (!int.TryParse(match.Groups["season"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var season) ||
                !int.TryParse(match.Groups["episode"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var episode))
            {
                return null;
            }

            return (season, episode);
        }

        // The leading identity segment is the text before the first " - " separator,
        // after stripping the "[One Pace]" marker and any leading "[chapters]" bracket.
        // This keeps an SxxExx in the subtitle from overriding the arc identity.
        private static string ExtractIdentitySegment(string title)
        {
            var t = Regex.Replace(title ?? string.Empty, @"^\s*\[One Pace\]\s*", string.Empty, RegexOptions.IgnoreCase);

            // Only strip the next bracket when it is chapter metadata. When the bracket is
            // the identifier itself (e.g. "[One Pace][S16E20].mp4") it must be kept so the
            // explicit SxxExx matcher can see it. Any non-chapter content is kept too.
            var chapter = Regex.Match(t, @"^\s*\[(?<content>[^\]]+)\]\s*");
            if (chapter.Success && ChapterBracketContentRegex.IsMatch(chapter.Groups["content"].Value.Trim()))
            {
                t = t.Substring(chapter.Length);
            }

            return Regex.Split(t, @"\s[-–—]\s", RegexOptions.CultureInvariant)[0].Trim();
        }

        private static string NormalizeTitle(string title)
        {
            var t = title ?? string.Empty;
            t = t.Replace('–', '-').Replace('—', '-');
            t = Regex.Replace(t, @"\[(?<crc>[0-9A-Fa-f]{8})\]", m => "[" + m.Groups["crc"].Value.ToUpperInvariant() + "]");
            return t;
        }

        private static string ExtractCrc(string title)
        {
            var m = CrcRegex.Matches(title);
            if (m.Count == 0)
            {
                return null;
            }

            return m[m.Count - 1].Groups["crc"].Value.ToUpperInvariant();
        }

        private static string ExtractChapterRange(string title)
        {
            // In the full form the second bracket after [One Pace] holds the chapters,
            // e.g. "[One Pace][603-604] ...". Titles with only the [One Pace] bracket
            // have no chapter range; returning null is fine because the range is optional
            // (SxxExx or arc+number still resolve the episode).
            var matches = ChapterRangeRegex.Matches(title);
            if (matches.Count < 2)
            {
                return null;
            }

            var candidate = matches[1].Groups["chapters"].Value.Trim();
            // normalize en-dash already done; basic cleanup
            candidate = candidate.Replace(" ", string.Empty);
            if (Regex.IsMatch(candidate, @"^[0-9,\-]+$"))
            {
                return candidate;
            }

            // fallback: find first bracket that looks like chapter range
            foreach (Match m in matches)
            {
                var v = m.Groups["chapters"].Value.Trim().Replace(" ", string.Empty);
                if (Regex.IsMatch(v, @"^[0-9]+([,\-][0-9]+)*-?$") || Regex.IsMatch(v, @"^[0-9]+(-[0-9]+)?$"))
                {
                    // skip known non-chapter tags
                    if (Regex.IsMatch(v, @"^(480|720|1080|2160)$", RegexOptions.IgnoreCase)) continue;
                    return v;
                }
            }

            return candidate;
        }

        private static int? ExtractArcEpisode(string title)
        {
            // middle segment: after chapter bracket(s) up to quality/crc/lang brackets
            var t = title;
            t = Regex.Replace(t, @"^\s*\[One Pace\]\s*", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^\s*\[[^\]]+\]\s*", string.Empty); // chapters
            t = Regex.Replace(t, @"\[(?:480|720|1080|2160)p\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\[[0-9A-Fa-f]{8}\].*$", string.Empty);
            t = Regex.Replace(t, @"\[(?:En Sub|En Dub|Dual Audio|Multi Audio)\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = t.Trim();

            // episode number comes from arc-and-episode segment BEFORE subtitle separator
            var arcEpisodeSegment = Regex.Split(t, @"\s[-–—]\s", RegexOptions.CultureInvariant)[0].Trim();
            var m = Regex.Matches(arcEpisodeSegment, @"(?<![A-Za-z0-9])(?<ep>\d{1,4})(?![A-Za-z0-9])");
            if (m.Count == 0)
            {
                return null;
            }

            if (int.TryParse(m[m.Count - 1].Groups["ep"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ep))
            {
                return ep;
            }

            return null;
        }

        private static string ExtractArcName(string title)
        {
            var t = title;
            t = Regex.Replace(t, @"^\s*\[One Pace\]\s*", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^\s*\[[^\]]+\]\s*", string.Empty); // chapters
            t = Regex.Replace(t, @"\[(?:480|720|1080|2160)p\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\[[0-9A-Fa-f]{8}\].*$", string.Empty);
            t = Regex.Replace(t, @"\[(?:En Sub|En Dub|Dual Audio|Multi Audio)\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = t.Trim();

            // remove trailing arc episode number
            t = Regex.Replace(t, @"\s*[-–—]?\s*\d{1,4}(?:\s*[-–—].*)?$", string.Empty).Trim();
            // if still ends with number, strip it
            t = Regex.Replace(t, @"\s+\d{1,4}\s*$", string.Empty).Trim();
            // remove trailing separators
            t = Regex.Replace(t, @"[\s\-_\.]+$", string.Empty).Trim();

            return string.IsNullOrWhiteSpace(t) ? null : t;
        }

        private static ResolvedEpisode? Resolve(OnePaceTable table, string arcName, string chapterRange, string crc, int arcEpisode)
        {
            if (table == null || table.Arcs == null)
            {
                return null;
            }

            var normName = NormalizeName(arcName);
            var candidates = table.Arcs.Where(a => ArcNameMatches(a, normName)).ToList();
            var searchSet = candidates.Count > 0 ? candidates : table.Arcs;

            OnePaceArc match = null;
            var crcMatched = false;

            // CRC must win over chapters: search all candidates for exact CRC match first
            if (!string.IsNullOrWhiteSpace(crc))
            {
                match = searchSet.FirstOrDefault(a => ArcHasCrc(a, crc, arcEpisode))
                        ?? searchSet.FirstOrDefault(a => ArcHasCrc(a, crc, null));

                if (match == null)
                {
                    match = table.Arcs.FirstOrDefault(a => ArcHasCrc(a, crc, arcEpisode) && ArcNameSimilar(a, normName))
                            ?? table.Arcs.FirstOrDefault(a => ArcHasCrc(a, crc, null) && ArcNameSimilar(a, normName));
                }

                crcMatched = match != null;
            }

            // fall back to chapters only with no CRC match
            if (!crcMatched)
            {
                if (candidates.Count == 1)
                {
                    match = candidates[0];
                }
                else if (candidates.Count > 1)
                {
                    match = candidates.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, arcEpisode));
                }

                if (match == null)
                {
                    match = table.Arcs.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, arcEpisode) && ArcNameSimilar(a, normName))
                            ?? table.Arcs.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, arcEpisode));
                }
            }

            if (match == null)
            {
                return null;
            }

            return new ResolvedEpisode { LibrarySeason = match.LibrarySeason, ArcEpisode = arcEpisode };
        }

        private static bool ArcNameMatches(OnePaceArc arc, string normName)
        {
            if (NormalizeName(arc.Title) == normName)
            {
                return true;
            }

            if (arc.Aliases != null)
            {
                foreach (var a in arc.Aliases)
                {
                    if (NormalizeName(a) == normName)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool ArcNameSimilar(OnePaceArc arc, string normName)
        {
            // weak similarity as secondary signal, not sole resolver
            var n = NormalizeName(arc.Title);
            return n.Contains(normName) || normName.Contains(n);
        }

        private static bool ArcHasCrc(OnePaceArc arc, string crc, int? arcEpisode)
        {
            if (arc.Episodes == null || string.IsNullOrWhiteSpace(crc))
            {
                return false;
            }

            return arc.Episodes.Any(ep =>
                string.Equals(ep.StandardCrc32, crc, StringComparison.OrdinalIgnoreCase) &&
                (arcEpisode == null || ep.ArcEpisode == arcEpisode.Value));
        }

        private static bool ArcChapterMatches(OnePaceArc arc, string chapterRange, int arcEpisode)
        {
            if (arc.Episodes == null || string.IsNullOrWhiteSpace(chapterRange))
            {
                return false;
            }

            if (arc.Episodes.Any(ep => ep.ArcEpisode == arcEpisode && ChapterOverlapOrEqual(ep.MangaChapters, chapterRange)))
            {
                return true;
            }

            // if release chapter range overlaps any episode in arc, accept as chapter signal
            return arc.Episodes.Any(e => ChapterOverlapOrEqual(e.MangaChapters, chapterRange));
        }

        private static bool ChapterOverlapOrEqual(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            a = NormalizeChapters(a);
            b = NormalizeChapters(b);
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;

            var sa = ParseChapterSpans(a);
            var sb = ParseChapterSpans(b);
            if (sa.Count == 0 || sb.Count == 0) return false;

            foreach (var ra in sa)
            {
                foreach (var rb in sb)
                {
                    if (!(ra.end < rb.start || rb.end < ra.start))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static List<(int start, int end)> ParseChapterSpans(string s)
        {
            var spans = new List<(int start, int end)>();
            if (string.IsNullOrWhiteSpace(s)) return spans;
            s = NormalizeChapters(s);

            foreach (var part in s.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var nums = new List<int>();
                var valid = true;

                foreach (Match m in Regex.Matches(part, @"\d+"))
                {
                    if (!int.TryParse(m.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                    {
                        valid = false;
                        break;
                    }

                    nums.Add(n);
                }

                if (!valid || nums.Count == 0) continue;

                if (nums.Count == 1)
                {
                    // open-ended like 1058-
                    if (part.EndsWith("-"))
                    {
                        spans.Add((nums[0], int.MaxValue / 2));
                    }
                    else
                    {
                        spans.Add((nums[0], nums[0]));
                    }

                    continue;
                }

                spans.Add((nums[0], nums[1]));
            }

            return spans;
        }

        private static string NormalizeChapters(string s)
        {
            if (s == null) return null;
            return s.Replace('–', '-').Replace('—', '-').Replace(" ", string.Empty).Trim();
        }

        private static string NormalizeName(string s)
        {
            if (s == null) return string.Empty;
            s = s.Replace('–', '-').Replace('—', '-');
            s = Regex.Replace(s, @"[^A-Za-z0-9]+", " ").Trim().ToLowerInvariant();
            return s;
        }

        private static OnePaceTable GetTable()
        {
            if (_loadSucceeded && _table != null) return _table;

            lock (_lock)
            {
                if (_loadSucceeded && _table != null) return _table;

                if (!_loadSucceeded && DateTime.UtcNow < _nextRetryUtc)
                {
                    return _table;
                }

                try
                {
                    // 1) explicit path
                    var path = Environment.GetEnvironmentVariable("ONEPACE_METADATA_TABLE_PATH");
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        _table = ParseTable(File.ReadAllText(path));
                        _loadSucceeded = _table != null;
                        if (_loadSucceeded)
                        {
                            _nextRetryUtc = DateTime.MaxValue;
                            return _table;
                        }
                    }

                    // 2) local dev/common paths
                    var candidates = new[]
                    {
                        "/home/missioncontrol/Nextcloud/vibe-codez/one-paced/metadata/onepace-arcs.v1.json",
                        Path.Combine(AppContext.BaseDirectory ?? string.Empty, "onepace-arcs.v1.json"),
                    };
                    foreach (var c in candidates)
                    {
                        try
                        {
                            if (File.Exists(c))
                            {
                                _table = ParseTable(File.ReadAllText(c));
                                _loadSucceeded = _table != null;
                                if (_loadSucceeded)
                                {
                                    _nextRetryUtc = DateTime.MaxValue;
                                    return _table;
                                }
                            }
                        }
                        catch { }
                    }

                    // 3) default URL fetch (cached)
                    var url = Environment.GetEnvironmentVariable("ONEPACE_METADATA_URL");
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        url = "https://piracyhub.win/onepace/onepace-arcs.v1.json";
                    }

                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                    var json = http.GetStringAsync(url).GetAwaiter().GetResult();
                    _table = ParseTable(json);
                    _loadSucceeded = _table != null;
                    _nextRetryUtc = _loadSucceeded ? DateTime.MaxValue : DateTime.UtcNow.Add(LoadRetryDelay);
                }
                catch
                {
                    _table = null;
                    _loadSucceeded = false;
                    _nextRetryUtc = DateTime.UtcNow.Add(LoadRetryDelay);
                }

                return _table;
            }
        }

        private static OnePaceTable ParseTable(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var table = new OnePaceTable { Arcs = new List<OnePaceArc>() };
            if (root.TryGetProperty("arcs", out var arcs) && arcs.ValueKind == JsonValueKind.Array)
            {
                foreach (var arcEl in arcs.EnumerateArray())
                {
                    var arc = new OnePaceArc
                    {
                        LibrarySeason = GetInt(arcEl, "librarySeason"),
                        Title = GetString(arcEl, "title"),
                        Aliases = new List<string>(),
                        Episodes = new List<OnePaceEpisode>()
                    };
                    if (arcEl.TryGetProperty("aliases", out var als) && als.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var a in als.EnumerateArray())
                        {
                            if (a.ValueKind == JsonValueKind.String) arc.Aliases.Add(a.GetString());
                        }
                    }
                    if (arcEl.TryGetProperty("episodes", out var eps) && eps.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var epEl in eps.EnumerateArray())
                        {
                            arc.Episodes.Add(new OnePaceEpisode
                            {
                                ArcEpisode = GetInt(epEl, "arcEpisode"),
                                MangaChapters = GetString(epEl, "mangaChapters"),
                                StandardCrc32 = GetString(epEl, "standardCrc32")
                            });
                        }
                    }
                    table.Arcs.Add(arc);
                }
            }
            return table;
        }

        private static int GetInt(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var p))
            {
                if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v)) return v;
                if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out v)) return v;
            }
            return 0;
        }

        private static string GetString(JsonElement el, string name)
        {
            if (el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String) return p.GetString();
            return null;
        }

        private struct ResolvedEpisode
        {
            public int LibrarySeason;
            public int ArcEpisode;
        }

        private class OnePaceTable
        {
            public List<OnePaceArc> Arcs;
        }

        private class OnePaceArc
        {
            public int LibrarySeason;
            public string Title;
            public List<string> Aliases;
            public List<OnePaceEpisode> Episodes;
        }

        private class OnePaceEpisode
        {
            public int ArcEpisode;
            public string MangaChapters;
            public string StandardCrc32;
        }
    }
}
