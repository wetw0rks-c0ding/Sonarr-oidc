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
        private static bool _loadAttempted;

        private static readonly Regex MarkerRegex = new Regex(@"\[One Pace\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ChapterRangeRegex = new Regex(@"\[(?<chapters>[^\]]+)\]", RegexOptions.Compiled);
        private static readonly Regex CrcRegex = new Regex(@"\[(?<crc>[0-9A-Fa-f]{8})\]", RegexOptions.Compiled);
        private static readonly Regex ResolutionRegex = new Regex(@"\[(?<res>(?:480|720|1080|2160)p)\]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

            var result = new ParsedEpisodeInfo
            {
                ReleaseTitle = FileExtensions.RemoveFileExtension(title),
                SeriesTitle = "One Pace",
                SeriesTitleInfo = new SeriesTitleInfo
                {
                    Title = "One Pace",
                    TitleWithoutYear = "One Pace",
                    Year = 0
                },
                SeasonNumbers = new List<int> { resolved.Value.LibrarySeason },
                EpisodeNumbers = new[] { resolved.Value.ArcEpisode },
                AbsoluteEpisodeNumbers = Array.Empty<int>(),
                SpecialAbsoluteEpisodeNumbers = Array.Empty<decimal>(),
                Languages = LanguageParser.ParseLanguages(normalizedTitle),
                Quality = QualityParser.ParseQuality(title),
                ReleaseGroup = ReleaseGroupParser.ParseReleaseGroup(FileExtensions.RemoveFileExtension(title)),
                ReleaseHash = crc
            };

            return result;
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
            // second bracket is expected to be chapters after [One Pace]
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
            // middle segment: after chapter bracket(s) up to quality/crc brackets
            // remove leading [One Pace] and [chapters]
            var t = title;
            t = Regex.Replace(t, @"^\s*\[One Pace\]\s*", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^\s*\[[^\]]+\]\s*", string.Empty); // chapters
            // cut at first quality/res/crc/lang bracket groups from the end area
            t = Regex.Replace(t, @"\[(?:480|720|1080|2160)p\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"\[[0-9A-Fa-f]{8}\].*$", string.Empty);
            t = Regex.Replace(t, @"\[(?:En Sub|En Dub|Dual Audio|Multi Audio)\].*$", string.Empty, RegexOptions.IgnoreCase);
            t = t.Trim();

            // arc episode is final integer token
            var m = Regex.Matches(t, @"(?<![A-Za-z0-9])(?<ep>\d{1,4})(?![A-Za-z0-9])");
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

            // disambiguate with chapter range and/or CRC (never name-only if ambiguous)
            OnePaceArc match = null;

            if (candidates.Count == 1)
            {
                match = candidates[0];
            }
            else if (candidates.Count > 1)
            {
                match = candidates.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, crc, arcEpisode))
                        ?? candidates.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, null, arcEpisode));
            }

            if (match == null)
            {
                // fallback: try chapter range/CRC across all arcs (arc name may vary) but still not name-only: require chapter or crc match
                match = table.Arcs.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, crc, arcEpisode) && ArcNameSimilar(a, normName))
                        ?? table.Arcs.FirstOrDefault(a => ArcChapterMatches(a, chapterRange, crc, arcEpisode));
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

        private static bool ArcChapterMatches(OnePaceArc arc, string chapterRange, string crc, int arcEpisode)
        {
            if (arc.Episodes != null)
            {
                foreach (var ep in arc.Episodes)
                {
                    if (crc != null && string.Equals(ep.StandardCrc32, crc, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    if (!string.IsNullOrWhiteSpace(chapterRange) && ChapterOverlapOrEqual(ep.MangaChapters, chapterRange))
                    {
                        if (ep.ArcEpisode == arcEpisode) return true;
                        // some datasets have coarse ranges; still a chapter signal
                        return true;
                    }

                    if (ep.ArcEpisode == arcEpisode && !string.IsNullOrWhiteSpace(chapterRange) && ChapterOverlapOrEqual(ep.MangaChapters, chapterRange))
                    {
                        return true;
                    }
                }
            }

            // fallback: check arc-level ranges in folder pattern if present? or synthetic mapping by season+episode identity
            if (!string.IsNullOrWhiteSpace(chapterRange) && arc.Episodes != null && arc.Episodes.Any())
            {
                // if release chapter range overlaps any episode in arc, accept
                if (arc.Episodes.Any(e => ChapterOverlapOrEqual(e.MangaChapters, chapterRange)))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ChapterOverlapOrEqual(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            a = NormalizeChapters(a);
            b = NormalizeChapters(b);
            if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return true;

            var ra = ParseChapterRange(a);
            var rb = ParseChapterRange(b);
            if (ra == null || rb == null) return false;
            return !(ra.Value.end < rb.Value.start || rb.Value.end < ra.Value.start);
        }

        private static (int start, int end)? ParseChapterRange(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = NormalizeChapters(s);
            // take first numeric span
            var nums = Regex.Matches(s, @"\d+").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            if (nums.Count == 0) return null;
            if (nums.Count == 1)
            {
                // open-ended like 1058-
                if (s.EndsWith("-")) return (nums[0], int.MaxValue / 2);
                return (nums[0], nums[0]);
            }

            return (nums[0], nums[1]);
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
            if (_table != null) return _table;
            lock (_lock)
            {
                if (_table != null) return _table;
                if (_loadAttempted) return _table;
                _loadAttempted = true;

                try
                {
                    // 1) explicit path
                    var path = Environment.GetEnvironmentVariable("ONEPACE_METADATA_TABLE_PATH");
                    if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    {
                        _table = ParseTable(File.ReadAllText(path));
                        return _table;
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
                                return _table;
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
                }
                catch
                {
                    _table = null;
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
