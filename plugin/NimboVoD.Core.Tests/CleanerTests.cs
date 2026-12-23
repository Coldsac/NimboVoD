using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace NimboVoD.Cleaner.Tests
{
    public class CleanerTests
    {
        [Fact]
        public void TitlesAndEpisodesMatchTheDesktopCleaner()
        {
            Assert.Equal(Tuple.Create("matrix", (int?)1999), Cleaner.NormalizeTitle("The Matrix (1999) 1080p"));
            Assert.Equal(Tuple.Create("1917", (int?)1917), Cleaner.NormalizeTitle("1917"));
            Assert.Equal("The Matrix", Cleaner.StripQuality("The.Matrix.YTS.1080p", "YTS, RARBG"));
            Assert.Equal("Movie", Cleaner.StripQuality("Movie [WEB] [x265] [x264] [TS] Megusta [ ]"));
            Assert.Equal("Movie", Cleaner.StripQuality("Movie [1080p]"));
            Assert.Equal("Movie", Cleaner.StripQuality("Movie [10BIT]"));
            Assert.Equal("Movie Name", Cleaner.StripQuality("Movie.Name-LAMA"));
            Assert.Equal("Show Name S01E01", Cleaner.StripQuality("Show Name S01E01-WORLD"));
            Assert.Equal("Show Name S01E01", Cleaner.StripQuality("Show.Name.S01E01.1080p-LAMA"));
            Assert.Equal("The World S01E01", Cleaner.StripQuality("The World S01E01 - WORLD"));
            Assert.Equal("Heart Of The Beast (2026)", Cleaner.StripQuality("Heart Of The Beast (2026) 1080p WEBRip 5 1-LAMA"));
            Assert.Equal("Movie Name 2024", Cleaner.StripQuality("Movie.Name.2024.DDP5.1-LAMA"));
            Assert.Equal("Movie", Cleaner.StripQuality("Movie 7 1"));
            Assert.Equal("2 0 (2018)", Cleaner.StripQuality("2.0 (2018)"));
            Assert.Equal("movie", Cleaner.NormalizeTitle("Movie Megusta").Item1);
        }

        [Fact]
        public void MoviesAlreadyInTheLibraryAreLeftOut()
        {
            var entries = Cleaner.ParseM3u(
                "#EXTM3U\n#EXTINF:-1 group-title=\"Movies\",Dune (1984)\nhttps://example.com/dune\n"
                + "#EXTINF:-1 group-title=\"Movies\",The Matrix (1999)\nhttps://example.com/matrix\n");
            var planned = Cleaner.Plan(entries, new[]
            {
                Item("The Matrix", "Movie", 1999),
                Item("Dune", "Movie", 2021),
            }, Options("group"));
            Assert.Equal("keep", ByTitle(planned, "Dune (1984)").Disposition);
            Assert.Equal("drop", ByTitle(planned, "The Matrix (1999)").Disposition);

            var tagged = Cleaner.ParseM3u(
                "#EXTM3U\n#EXTINF:-1 group-title=\"Movies\",The Matrix YTS 1080p\nhttps://example.com/yts\n");
            var taggedPlan = Cleaner.Plan(tagged, new[] { Item("The Matrix", "Movie", 1999) }, new PlanOptions
            {
                Layout = "flat",
                StripQuality = true,
                UseYears = true,
                MatchFilenames = false,
                ExtraTags = "YTS",
            });
            Assert.Equal("The Matrix.strm", taggedPlan[0].Path);
            Assert.Equal("drop", taggedPlan[0].Disposition);
        }

        [Fact]
        public void ARealSeasonIsLeftOutAndAStrmCopyIsNotTheLibrary()
        {
            var shows = Cleaner.ParseM3u(
                "#EXTM3U\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office S01E01\nhttps://example.com/e1\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office S01E03\nhttps://example.com/e3\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office S02E01\nhttps://example.com/e4\n"
                + "#EXTINF:-1 group-title=\"The Agency: Central Intelligence\",The Agency: Central Intelligence S01E05\nhttps://example.com/a1\n"
                + "#EXTINF:-1 group-title=\"The Agency: Central Intelligence\",The Agency: Central Intelligence S02E01\nhttps://example.com/a2\n"
                + "#EXTINF:-1 group-title=\"The Agency: Unfiltered\",The Agency: Unfiltered S02E01\nhttps://example.com/u2\n"
                + "#EXTINF:-1 group-title=\"TV VOD\",Brand New Show S01E01\nhttps://example.com/new\n");
            var planned = Cleaner.Plan(shows, new[]
            {
                Item("The Office", "Series", 2005),
                Episode("Pilot", "The Office", 1, 1, "Z:/TV/The Office/Season 1/Pilot.mkv", 2005),
                Item("The Agency (2024)", "Series", 2024),
                Episode("The Bends", "The Agency (2024)", 1, 1, "Z:/TV/The Agency (2024)/Season 1/The Bends.mkv", 2024),
                Episode("Kick the Wasp's Nest", "The Agency (2024)", 2, 1, "D:/NimiboVoD/The Agency Central Intelligence/Season 02/S02E01.strm", 2025),
                Item("The Agency: Unfiltered", "Series", null),
            }, Options("library"));
            Assert.Equal("drop", ByTitle(planned, "The Office S01E01").Disposition);
            Assert.Equal("drop", ByTitle(planned, "The Office S01E03").Disposition);
            Assert.Contains("Season 1", ByTitle(planned, "The Office S01E03").Reason);
            Assert.Equal("keep", ByTitle(planned, "The Office S02E01").Disposition);
            Assert.Equal("drop", ByTitle(planned, "The Agency: Central Intelligence S01E05").Disposition);
            Assert.Equal("keep", ByTitle(planned, "The Agency: Central Intelligence S02E01").Disposition);
            Assert.Equal("keep", ByTitle(planned, "The Agency: Unfiltered S02E01").Disposition);
            Assert.Equal("keep", ByTitle(planned, "Brand New Show S01E01").Disposition);
        }

        [Fact]
        public void AudioChannelTagsDoNotHideAMovie()
        {
            var beast = Cleaner.ParseM3u(
                "#EXTM3U\n#EXTINF:-1 group-title=\"Movie VOD\",Heart Of The Beast (2026) 1080p WEBRip 5 1-LAMA\nhttps://example.com/beast\n");
            var planned = Cleaner.Plan(beast, new[]
            {
                new LibraryItem
                {
                    Name = "Heart of the Beast",
                    Type = "Movie",
                    Year = 2026,
                    Path = "Z:/Movies/Heart Of The Beast (2026)/movie.mkv",
                },
            }, Options("library"));
            Assert.Equal("drop", planned[0].Disposition);
            Assert.Equal("Movies/Heart Of The Beast (2026)/Heart Of The Beast (2026).strm", planned[0].Path);
        }

        [Fact]
        public void LibraryLayoutPutsShowsAndMoviesInTheirFolders()
        {
            var entries = Cleaner.ParseM3u(
                "#EXTM3U\n"
                + "#EXTINF:-1 group-title=\"Movies\",The Office Season 1 Episode 1 - Pilot\nhttps://example.com/office\n"
                + "#EXTINF:-1 group-title=\"TV\",Show Name [S01E01]\nhttps://example.com/brackets\n"
                + "#EXTINF:-1 group-title=\"TV\",Other Show 1x1\nhttps://example.com/cross\n"
                + "#EXTINF:-1 group-title=\"TV\",Third Show S01E01E02\nhttps://example.com/double\n"
                + "#EXTINF:-1 group-title=\"Movies\",The 10x10 (2018)\nhttps://example.com/ten\n"
                + "#EXTINF:-1 group-title=\"Series\",The 10x10 (2018)\nhttps://example.com/ten-series\n"
                + "#EXTINF:-1 group-title=\"Movies\",The 8x10 Photo\nhttps://example.com/photo\n"
                + "#EXTINF:-1 group-title=\"TV\",Breaking Bad Season 1\nhttps://example.com/pack\n"
                + "#EXTINF:-1 group-title=\"TV Shows\",The Boys (2019)\nhttps://example.com/boys\n"
                + "#EXTINF:-1 group-title=\"Movies\",The Boys (2019)\nhttps://example.com/boys-movie\n"
                + "#EXTINF:-1 group-title=\"Live TV\",City News\nhttps://example.com/news\n"
                + "#EXTINF:-1 group-title=\"The Office\",S01E01 Pilot\nhttps://example.com/leading\n"
                + "#EXTINF:-1 group-title=\"Movies\",Alpha Show 1x01\nhttps://example.com/alpha\n"
                + "#EXTINF:-1 group-title=\"TV Shows\",Beta Show 1x01\nhttps://example.com/beta\n"
                + "#EXTINF:-1 group-title=\"Movies\",Film 4x3\nhttps://example.com/aspect\n"
                + "#EXTINF:-1 group-title=\"Movies\",Star Wars Episode IV\nhttps://example.com/wars\n");
            var planned = Cleaner.Plan(entries, new[]
            {
                Item("The 10x10", "Movie", 2018),
            }, Options("library"));
            Assert.Equal("TV/The Office/Season 01/The Office - S01E01 - Pilot.strm", ByTitle(planned, "The Office Season 1 Episode 1 - Pilot").Path);
            Assert.Equal("TV/Show Name/Season 01/Show Name - S01E01.strm", ByTitle(planned, "Show Name [S01E01]").Path);
            Assert.Equal("TV/Other Show/Season 01/Other Show - S01E01.strm", ByTitle(planned, "Other Show 1x1").Path);
            Assert.Equal("TV/Third Show/Season 01/Third Show - S01E01.strm", ByTitle(planned, "Third Show S01E01E02").Path);
            Assert.Equal("Movies/The 10x10 (2018)/The 10x10 (2018).strm", ByTitleGroup(planned, "The 10x10 (2018)", "Movies").Path);
            Assert.Equal("drop", ByTitleGroup(planned, "The 10x10 (2018)", "Movies").Disposition);
            Assert.Equal("TV/The 10x10 (2018)/The 10x10 (2018).strm", ByTitleGroup(planned, "The 10x10 (2018)", "Series").Path);
            Assert.Equal("Movies/The 8x10 Photo/The 8x10 Photo.strm", ByTitle(planned, "The 8x10 Photo").Path);
            Assert.Equal("TV/Breaking Bad/Season 01/Breaking Bad - S01.strm", ByTitle(planned, "Breaking Bad Season 1").Path);
            Assert.Equal("TV/The Boys (2019)/The Boys (2019).strm", ByTitleGroup(planned, "The Boys (2019)", "TV Shows").Path);
            Assert.Equal("Movies/The Boys (2019)/The Boys (2019).strm", ByTitleGroup(planned, "The Boys (2019)", "Movies").Path);
            Assert.Equal("Movies/City News/City News.strm", ByTitle(planned, "City News").Path);
            Assert.Equal("TV/The Office/Season 01/The Office - S01E01 - Pilot.strm", ByTitle(planned, "S01E01 Pilot").Path);
            Assert.Equal("Movies/Alpha Show 1x01/Alpha Show 1x01.strm", ByTitle(planned, "Alpha Show 1x01").Path);
            Assert.Equal("TV/Beta Show/Season 01/Beta Show - S01E01.strm", ByTitle(planned, "Beta Show 1x01").Path);
            Assert.Equal("Movies/Film 4x3/Film 4x3.strm", ByTitle(planned, "Film 4x3").Path);
            Assert.Equal("Movies/Star Wars Episode IV/Star Wars Episode IV.strm", ByTitle(planned, "Star Wars Episode IV").Path);
        }

        [Fact]
        public void ATvOnlyPlaylistDoesNotAlsoLandInMovies()
        {
            var tvOnly = Cleaner.ParseM3u(
                "#EXTM3U\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office (2005)\nhttps://example.com/office-show\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office S01E01\nhttps://cdn.example/series/user/pass/e1.mkv\n"
                + "#EXTINF:-1 tvg-type=\"series\" group-title=\"Netflix\",Stranger Things\nhttps://cdn.example/vod/stranger.mkv\n"
                + "#EXTINF:-1 group-title=\"Netflix\",Stranger Things S01E01\nhttps://cdn.example/vod/st-e1.mkv\n"
                + "#EXTINF:-1 group-title=\"Solo Show\",Solo Show\nhttps://cdn.example/series/user/pass/solo.mkv\n"
                + "#EXTINF:-1 group-title=\"Brand New\",Brand New\nhttps://example.com/brand-new\n");
            var tvPlan = Cleaner.Plan(tvOnly, null, Options("library"));
            Assert.StartsWith("TV/", ByTitle(tvPlan, "The Office (2005)").Path);
            Assert.StartsWith("TV/", ByTitle(tvPlan, "The Office S01E01").Path);
            Assert.StartsWith("TV/", ByTitle(tvPlan, "Stranger Things").Path);
            Assert.StartsWith("TV/", ByTitle(tvPlan, "Stranger Things S01E01").Path);
            Assert.StartsWith("TV/", ByTitle(tvPlan, "Solo Show").Path);
            Assert.StartsWith("TV/", ByTitle(tvPlan, "Brand New").Path);
            Assert.DoesNotContain(tvPlan, row => row.Path.StartsWith("Movies/", StringComparison.Ordinal));

            var mixed = Cleaner.ParseM3u(
                "#EXTM3U\n"
                + "#EXTINF:-1 group-title=\"Movies\",Dune (2021)\nhttps://cdn.example/movie/user/pass/dune.mkv\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office (2005)\nhttps://cdn.example/series/user/pass/office.mkv\n"
                + "#EXTINF:-1 group-title=\"The Office\",The Office S01E01\nhttps://cdn.example/series/user/pass/e1.mkv\n");
            var mixedPlan = Cleaner.Plan(mixed, null, Options("library"));
            Assert.StartsWith("Movies/", ByTitle(mixedPlan, "Dune (2021)").Path);
            Assert.StartsWith("TV/", ByTitle(mixedPlan, "The Office (2005)").Path);
            Assert.StartsWith("TV/", ByTitle(mixedPlan, "The Office S01E01").Path);
        }

        [Fact]
        public void DuplicateStreamsAndNumberedFilesFollowTheDesktopRules()
        {
            var copies = Cleaner.ParseM3u(
                "#EXTM3U\n"
                + "#EXTINF:-1 group-title=\"Movies\",Movie [WEB] Megusta\nhttps://example.com/one\n"
                + "#EXTINF:-1 group-title=\"Movies\",Movie [x265]\nhttps://example.com/two\n");
            var dropped = Cleaner.Plan(copies, null, new PlanOptions
            {
                Layout = "flat",
                StripQuality = true,
                DropDuplicateStrm = true,
            });
            Assert.Equal("Movie.strm", dropped[0].Path);
            Assert.Equal("keep", dropped[0].Disposition);
            Assert.Equal("drop", dropped[1].Disposition);
            Assert.Equal("Duplicate .strm file", dropped[1].Reason);

            var kept = Cleaner.Plan(copies, null, new PlanOptions
            {
                Layout = "flat",
                StripQuality = true,
                DropDuplicateStrm = false,
            });
            Assert.Equal("Movie (2).strm", kept[1].Path);
            Assert.Equal("keep", kept[1].Disposition);

            var directory = Path.Combine(Path.GetTempPath(), "nimbovod-dup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, "Movie (2).strm"), "old\n");
                var withDisk = Cleaner.Plan(new[] { copies[0] }, null, new PlanOptions
                {
                    Layout = "flat",
                    StripQuality = true,
                    DropDuplicateStrm = true,
                    OutputFolder = directory,
                });
                Assert.Contains(withDisk, row => row.Path == "Movie (2).strm" && row.Disposition == "drop");
                Assert.True(Cleaner.DirectoryReachable(directory));
                Assert.False(Cleaner.DirectoryReachable(Path.Combine(directory, "missing")));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void WritePlanChangesOnlyThePlannedFiles()
        {
            var directory = Path.Combine(Path.GetTempPath(), "nimbovod-write-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var matching = "https://example.com/a\r\n";
                File.WriteAllBytes(Path.Combine(directory, "A.strm"), System.Text.Encoding.UTF8.GetBytes(matching));
                File.WriteAllText(Path.Combine(directory, "B.strm"), "https://example.com/b-old\n");
                File.WriteAllText(Path.Combine(directory, "C.strm"), "https://example.com/c\n");
                File.WriteAllText(Path.Combine(directory, "Other.strm"), "leave me\n");
                var rows = new List<PlanRow>
                {
                    Row("A.strm", "https://example.com/a", "keep"),
                    Row("B.strm", "https://example.com/b-new", "keep"),
                    Row("New.strm", "https://example.com/new", "keep"),
                    Row("Shows/Pilot.strm", "https://example.com/pilot", "keep"),
                    Row("C.strm", "https://example.com/c", "drop", "Already in Emby"),
                    Row("A.strm", "https://example.com/a-old", "drop", "Duplicate .strm file"),
                };
                var seen = new List<Tuple<int, int>>();
                var preview = Cleaner.WritePlan(directory, rows, false, (done, total) => seen.Add(Tuple.Create(done, total)));
                Assert.Equal(2, preview.Added);
                Assert.Equal(1, preview.Updated);
                Assert.Equal(1, preview.Unchanged);
                Assert.Equal(1, preview.Removed);
                Assert.Equal(Tuple.Create(rows.Count, rows.Count), seen[seen.Count - 1]);
                Assert.False(Directory.Exists(Path.Combine(directory, "Shows")));
                Assert.Equal(matching, File.ReadAllText(Path.Combine(directory, "A.strm")));

                var applied = Cleaner.WritePlan(directory, rows, true, null);
                Assert.Equal(2, applied.Added);
                Assert.Equal(1, applied.Updated);
                Assert.Equal(1, applied.Unchanged);
                Assert.Equal(1, applied.Removed);
                Assert.Equal(matching, File.ReadAllText(Path.Combine(directory, "A.strm")));
                Assert.Equal("https://example.com/b-new", File.ReadAllText(Path.Combine(directory, "B.strm")).Trim());
                Assert.Equal("https://example.com/new", File.ReadAllText(Path.Combine(directory, "New.strm")).Trim());
                Assert.Equal("https://example.com/pilot", File.ReadAllText(Path.Combine(directory, "Shows", "Pilot.strm")).Trim());
                Assert.False(File.Exists(Path.Combine(directory, "C.strm")));
                Assert.Equal("leave me\n", File.ReadAllText(Path.Combine(directory, "Other.strm")));

                var again = Cleaner.WritePlan(directory, rows, true, null);
                Assert.Equal(0, again.Added);
                Assert.Equal(0, again.Updated);
                Assert.Equal(4, again.Unchanged);
                Assert.Equal(0, again.Removed);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void DeletingAStreamRemovesItsEmptyFoldersAndCleanupMovesTheRest()
        {
            var directory = Path.Combine(Path.GetTempPath(), "nimbovod-clean-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var movie = Path.Combine(directory, "Movies", "Dune (1984)");
                Directory.CreateDirectory(movie);
                File.WriteAllText(Path.Combine(movie, "Dune (1984).strm"), "https://example.com/dune\n");
                var season = Path.Combine(directory, "TV", "The Office", "Season 01");
                Directory.CreateDirectory(season);
                File.WriteAllText(Path.Combine(season, "The Office - S01E01.strm"), "https://example.com/office\n");
                var stay = Path.Combine(directory, "Movies", "Blade Runner 2049");
                Directory.CreateDirectory(stay);
                File.WriteAllText(Path.Combine(stay, "Blade Runner 2049.strm"), "https://example.com/blade\n");
                File.WriteAllText(Path.Combine(directory, "note.txt"), "keep");
                var removed = Cleaner.WritePlan(directory, new[]
                {
                    Row("Movies/Dune (1984)/Dune (1984).strm", "https://example.com/dune", "drop", "Already in Emby"),
                    Row("TV/The Office/Season 01/The Office - S01E01.strm", "https://example.com/office", "drop", "Already in Emby"),
                    Row("Movies/Blade Runner 2049/Blade Runner 2049.strm", "https://example.com/blade", "keep"),
                }, true, null);
                Assert.Equal(2, removed.Removed);
                Assert.False(Directory.Exists(movie));
                Assert.False(Directory.Exists(Path.Combine(directory, "TV")));
                Assert.True(File.Exists(Path.Combine(stay, "Blade Runner 2049.strm")));
                Assert.True(Directory.Exists(Path.Combine(directory, "Movies")));
                Assert.Equal("keep", File.ReadAllText(Path.Combine(directory, "note.txt")));

                var old = Path.Combine(directory, "Movies", "Arrival (2016).strm");
                File.WriteAllText(old, "https://example.com/arrival\n");
                var gone = Path.Combine(directory, "Movies", "Heat (1995)");
                Directory.CreateDirectory(gone);
                File.WriteAllText(Path.Combine(gone, "Heat (1995).strm"), "https://example.com/heat\n");
                File.WriteAllText(Path.Combine(directory, "poster.jpg"), "picture");
                var plan = new[]
                {
                    Row("Movies/Arrival (2016)/Arrival (2016).strm", "https://example.com/arrival", "keep"),
                    Row("Movies/Blade Runner 2049/Blade Runner 2049.strm", "https://example.com/blade", "keep"),
                };
                var preview = Cleaner.CleanupFolder(directory, plan, false);
                Assert.Equal(1, preview.Moved);
                Assert.Equal(1, preview.Removed);
                Assert.Equal(0, preview.Folders);
                Assert.True(File.Exists(old));
                var cleaned = Cleaner.CleanupFolder(directory, plan, true);
                Assert.Equal(1, cleaned.Moved);
                Assert.Equal(1, cleaned.Removed);
                Assert.Equal(1, cleaned.Folders);
                var moved = Path.Combine(directory, "Movies", "Arrival (2016)", "Arrival (2016).strm");
                Assert.Equal("https://example.com/arrival", File.ReadAllText(moved).Trim());
                Assert.False(File.Exists(old));
                Assert.False(Directory.Exists(gone));
                Assert.Equal("picture", File.ReadAllText(Path.Combine(directory, "poster.jpg")));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void EmbyMatchesDeleteLeftoverStrmFilesAndLibraryUpdatesDoToo()
        {
            var directory = Path.Combine(Path.GetTempPath(), "nimbovod-match-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var matrixPlan = Path.Combine(directory, "Movies", "The Matrix (1999)");
                Directory.CreateDirectory(matrixPlan);
                File.WriteAllText(Path.Combine(matrixPlan, "The Matrix (1999).strm"), "https://example.com/matrix\n");
                File.WriteAllText(Path.Combine(directory, "Movies", "The Matrix (1999).strm"), "https://example.com/matrix\n");
                var bladePlan = Path.Combine(directory, "Movies", "Blade Runner 2049");
                Directory.CreateDirectory(bladePlan);
                File.WriteAllText(Path.Combine(bladePlan, "Blade Runner 2049.strm"), "https://example.com/blade\n");
                File.WriteAllText(Path.Combine(directory, "Movies", "Blade Runner 2049.strm"), "https://example.com/blade\n");
                var dunePlan = Path.Combine(directory, "Movies", "Dune (1984)");
                Directory.CreateDirectory(dunePlan);
                File.WriteAllText(Path.Combine(dunePlan, "Dune (1984).strm"), "https://example.com/dune\n");
                File.WriteAllText(Path.Combine(directory, "Movies", "Dune (1984).strm"), "https://example.com/dune\n");
                File.WriteAllText(Path.Combine(directory, "Other.strm"), "https://example.com/other\n");
                var entries = Cleaner.ParseM3u(
                    "#EXTM3U\n"
                    + "#EXTINF:-1 group-title=\"Movies\",The Matrix (1999)\nhttps://example.com/matrix\n"
                    + "#EXTINF:-1 group-title=\"Movies\",Blade Runner 2049\nhttps://example.com/blade\n"
                    + "#EXTINF:-1 group-title=\"Movies\",Dune (1984)\nhttps://example.com/dune\n");
                var options = Options("library");
                options.OutputFolder = directory;
                var existing = Cleaner.Plan(entries, new[]
                {
                    new LibraryItem
                    {
                        Name = "The Matrix",
                        Type = "Movie",
                        Year = 1999,
                        Path = "Z:/Movies/The Matrix (1999)/movie.mkv",
                    },
                }, options);
                var preview = Cleaner.WritePlan(directory, existing, false, null);
                Assert.Equal(2, preview.Removed);
                Assert.True(File.Exists(Path.Combine(directory, "Movies", "The Matrix (1999).strm")));
                var applied = Cleaner.WritePlan(directory, existing, true, null);
                Assert.Equal(2, applied.Removed);
                Assert.False(File.Exists(Path.Combine(matrixPlan, "The Matrix (1999).strm")));
                Assert.False(File.Exists(Path.Combine(directory, "Movies", "The Matrix (1999).strm")));
                Assert.True(File.Exists(Path.Combine(bladePlan, "Blade Runner 2049.strm")));
                Assert.True(File.Exists(Path.Combine(directory, "Movies", "Blade Runner 2049.strm")));
                Assert.True(File.Exists(Path.Combine(dunePlan, "Dune (1984).strm")));
                Assert.True(File.Exists(Path.Combine(directory, "Movies", "Dune (1984).strm")));
                Assert.Equal("https://example.com/other\n", File.ReadAllText(Path.Combine(directory, "Other.strm")));

                var updated = Cleaner.Plan(entries, new[]
                {
                    new LibraryItem
                    {
                        Name = "The Matrix",
                        Type = "Movie",
                        Year = 1999,
                        Path = "Z:/Movies/The Matrix (1999)/movie.mkv",
                    },
                    new LibraryItem
                    {
                        Name = "Dune",
                        Type = "Movie",
                        Year = 1984,
                        Path = "Z:/Movies/Dune (1984)/movie.mkv",
                    },
                }, options);
                var later = Cleaner.WritePlan(directory, updated, true, null);
                Assert.Equal(2, later.Removed);
                Assert.False(File.Exists(Path.Combine(dunePlan, "Dune (1984).strm")));
                Assert.False(File.Exists(Path.Combine(directory, "Movies", "Dune (1984).strm")));
                Assert.True(File.Exists(Path.Combine(bladePlan, "Blade Runner 2049.strm")));
                Assert.True(File.Exists(Path.Combine(directory, "Movies", "Blade Runner 2049.strm")));
                Assert.Equal("https://example.com/other\n", File.ReadAllText(Path.Combine(directory, "Other.strm")));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static PlanOptions Options(string layout)
        {
            return new PlanOptions
            {
                Layout = layout,
                StripQuality = true,
                UseYears = true,
                MatchFilenames = true,
            };
        }

        private static LibraryItem Item(string name, string type, int? year)
        {
            return new LibraryItem { Name = name, Type = type, Year = year };
        }

        private static LibraryItem Episode(string name, string series, int season, int episode, string path, int? year)
        {
            return new LibraryItem
            {
                Name = name,
                Type = "Episode",
                SeriesName = series,
                Season = season,
                Episode = episode,
                Path = path,
                Year = year,
            };
        }

        private static PlanRow ByTitle(List<PlanRow> rows, string title)
        {
            return rows.First(row => row.Title == title);
        }

        private static PlanRow ByTitleGroup(List<PlanRow> rows, string title, string group)
        {
            return rows.First(row => row.Title == title && row.Group == group);
        }

        private static PlanRow Row(string path, string url, string disposition, string reason = "")
        {
            return new PlanRow { Path = path, Url = url, Disposition = disposition, Reason = reason, Title = path };
        }
    }
}
