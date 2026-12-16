using System;
using System.Collections.Generic;
using System.Linq;
using DeezNET.Data;
using Newtonsoft.Json.Linq;
using NzbDrone.Core.Download.Clients.Deezer.Queue;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    public class DownloadItemTests
    {
        [Fact]
        public void NoLyricsHaveNoSyncedLines()
        {
            DownloadItem.HasSyncedLines(null).ShouldBeFalse();
            DownloadItem.HasSyncedLines(new List<SyncLyrics>()).ShouldBeFalse();
        }

        [Fact]
        public void BlankLinesAreNotSyncedLines()
        {
            // Deezer includes entries without text for instrumental breaks; writing only these produced an empty .lrc
            var lyrics = new List<SyncLyrics>
            {
                new() { LrcTimestamp = "[00:10.00]", Line = "" },
                new() { LrcTimestamp = "", Line = "No timestamp" },
                new() { LrcTimestamp = null, Line = null },
            };

            DownloadItem.HasSyncedLines(lyrics).ShouldBeFalse();
        }

        [Fact]
        public void OneTimedLineIsEnough()
        {
            var lyrics = new List<SyncLyrics>
            {
                new() { LrcTimestamp = "[00:10.00]", Line = "" },
                new() { LrcTimestamp = "[00:19.33]", Line = "She is standing in the dark" },
            };

            DownloadItem.HasSyncedLines(lyrics).ShouldBeTrue();
        }

        // shaped like Deezer's deezer.pageAlbum response, which sends disc numbers as strings
        private static JObject AlbumWithDiscs(params string[] discs) => new()
        {
            ["SONGS"] = new JObject { ["data"] = new JArray(discs.Select(d => new JObject { ["DISK_NUMBER"] = d })) },
        };

        private static JObject TrackPage(string disc, string track, string title) => new()
        {
            ["DATA"] = new JObject
            {
                ["SNG_TITLE"] = title,
                ["ALB_TITLE"] = "Album",
                ["ART_NAME"] = "Artist",
                ["ARTISTS"] = new JArray(new JObject { ["ART_NAME"] = "Artist" }),
                ["TRACK_NUMBER"] = track,
                ["DISK_NUMBER"] = disc,
            },
        };

        private static JObject AlbumPage(params string[] discs)
        {
            var album = AlbumWithDiscs(discs);
            album["SONGS"]!["total"] = discs.Length;
            album["DATA"] = new JObject { ["ART_NAME"] = "Artist", ["ARTISTS"] = new JArray(new JObject { ["ART_NAME"] = "Artist" }) };
            return album;
        }

        [Fact]
        public void BuildsNamesFromDeezersPages()
        {
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var album = AlbumPage("1", "1", "2", "2");

            DownloadItem.BuildFileName(TrackPage("1", "1", "Intro"), album, "flac", claimed).ShouldBe("101 - Intro");
            DownloadItem.BuildFileName(TrackPage("1", "2", "Song"), album, "flac", claimed).ShouldBe("102 - Song");
            DownloadItem.BuildFileName(TrackPage("2", "1", "Intro"), album, "flac", claimed).ShouldBe("201 - Intro");
            DownloadItem.BuildFileName(TrackPage("2", "12", "Outro"), album, "flac", claimed).ShouldBe("212 - Outro");
        }

        [Fact]
        public void BuildsSingleDiscNamesWithoutTheDisc()
        {
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            DownloadItem.BuildFileName(TrackPage("1", "1", "Intro"), AlbumPage("1", "1"), "flac", claimed).ShouldBe("01 - Intro");
        }

        [Fact]
        public void SingleDiscTracksKeepTheirNames()
        {
            var album = AlbumWithDiscs("1", "1");

            DownloadItem.AddDiscNumber("01 - Intro", 1, DownloadItem.IsMultiDisc(album, 1)).ShouldBe("01 - Intro");
        }

        [Fact]
        public void EveryTrackOnAMultiDiscAlbumGetsTheDiscNumber()
        {
            // Slayyyter's two-disc edition had both of these as track 01 in one folder
            var album = AlbumWithDiscs("1", "2");

            DownloadItem.AddDiscNumber("01 - brand new chanel$", 1, DownloadItem.IsMultiDisc(album, 1)).ShouldBe("101 - brand new chanel$");
            DownloadItem.AddDiscNumber("01 - DANCE...", 2, DownloadItem.IsMultiDisc(album, 2)).ShouldBe("201 - DANCE...");
        }

        [Fact]
        public void DiscTenAndLaterKeepTheWholeDiscNumber()
        {
            DownloadItem.AddDiscNumber("01 - Intro", 10, true).ShouldBe("1001 - Intro");
        }

        [Fact]
        public void MissingDiscNumbersCountAsOneDisc()
        {
            DownloadItem.IsMultiDisc(null, 1).ShouldBeFalse();
            DownloadItem.IsMultiDisc(new JObject(), 1).ShouldBeFalse();
            DownloadItem.IsMultiDisc(new JObject { ["SONGS"] = new JArray() }, 1).ShouldBeFalse();
            DownloadItem.IsMultiDisc(AlbumWithDiscs("", "0", null), 1).ShouldBeFalse();
        }

        [Fact]
        public void ALaterDiscCountsWithoutTheSongList()
        {
            DownloadItem.IsMultiDisc(new JObject(), 2).ShouldBeTrue();
        }

        [Fact]
        public void DifferentNamesAreKept()
        {
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            DownloadItem.ClaimFileName(claimed, "101 - Intro").ShouldBe("101 - Intro");
            DownloadItem.ClaimFileName(claimed, "201 - Intro").ShouldBe("201 - Intro");
        }

        [Fact]
        public void RepeatedNamesAreNumbered()
        {
            // names that differ only in case are one file on Windows and macOS
            var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            DownloadItem.ClaimFileName(claimed, "01 - Intro").ShouldBe("01 - Intro");
            DownloadItem.ClaimFileName(claimed, "01 - INTRO").ShouldBe("2-01 - INTRO");
            DownloadItem.ClaimFileName(claimed, "01 - Intro").ShouldBe("3-01 - Intro");
        }

        [Theory]
        [InlineData("2", 2)]
        [InlineData("0", 1)]
        [InlineData("", 1)]
        [InlineData(null, 1)]
        public void DiscNumberDefaultsToOne(string value, int expected)
        {
            DownloadItem.ParseDisc(value == null ? null : JToken.FromObject(value)).ShouldBe(expected);
        }

        [Fact]
        public void AllFilesPresentPasses()
        {
            var files = new[] { "/a/01.flac", "/a/02.flac" };

            DownloadItem.GetMissingFilesMessage(files, 2, _ => true).ShouldBeNull();
        }

        [Fact]
        public void MissingFileFails()
        {
            var files = new[] { "/a/01.flac", "/a/02.flac" };

            DownloadItem.GetMissingFilesMessage(files, 2, f => f != "/a/02.flac")
                .ShouldBe("All 2 tracks downloaded, but the download folder has 1 of the 2 track files, so Lidarr would import an incomplete album.");
        }

        [Fact]
        public void SamePathTwiceCountsOnce()
        {
            // two tracks written to one path is the overwrite this check exists for
            var files = new[] { "/a/01 - Intro.flac", "/a/01 - intro.flac" };

            DownloadItem.GetMissingFilesMessage(files, 2, _ => true).ShouldNotBeNull();
        }

        [Fact]
        public void FailureMessageWithoutVerificationFailures()
        {
            DownloadItem.GetFailureMessage(2, 0, 10)
                .ShouldBe("2 of 10 tracks failed to download. The Lidarr log has the error for each track.");
        }

        [Fact]
        public void FailureMessageNamesVerificationFailures()
        {
            var message = DownloadItem.GetFailureMessage(3, 1, 10);

            message.ShouldStartWith("3 of 10 tracks failed to download. 1 downloaded but failed the audio check");
            message.ShouldContain("30-second preview");
        }
    }
}
