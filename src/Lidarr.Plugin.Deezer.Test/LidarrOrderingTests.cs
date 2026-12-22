using System;
using System.Collections.Generic;
using System.Linq;
using Moq;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.DecisionEngine;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Profiles.Delay;
using NzbDrone.Core.Profiles.Qualities;
using NzbDrone.Core.Qualities;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // Runs the plugin's ranking through Lidarr's own DownloadDecisionPriorizationService, with Lidarr's default quality
    // definitions, so a Lidarr update that changes how it orders results shows up here.
    public class LidarrOrderingTests
    {
        private const int IndexerPriority = 25;

        private static readonly Artist Artist = new()
        {
            Id = 1,
            Name = "Stace Cadet",
            Tags = new HashSet<int>(),
            QualityProfile = new QualityProfile
            {
                Items = new List<QualityProfileQualityItem>
                {
                    new() { Quality = Quality.MP3_320, Allowed = true },
                    new() { Quality = Quality.FLAC, Allowed = true }
                }
            }
        };

        private static ReleaseInfo Found(string album, long size, string format = "FLAC", string searched = "Energy")
        {
            return new DeezerReleaseInfo
            {
                IsOtherVersion = searched != null && !DeezerResultFilter.IsExactTitle(album, searched),
                Album = album,
                Size = size,
                Title = $"Stace Cadet - {album} (2020) [{format}] [WEB]",
                DownloadProtocol = "DeezerDownloadProtocol",
                IndexerPriority = IndexerPriority
            };
        }

        private static List<ReleaseInfo> Prioritize(int albumDurationSeconds, bool rank, params ReleaseInfo[] found)
        {
            var album = new Album
            {
                Id = 1,
                Title = "Energy",
                ReleaseDate = new DateTime(2020, 1, 1),
                AnyReleaseOk = true,
                AlbumReleases = new List<AlbumRelease> { new() { Duration = albumDurationSeconds * 1000, Monitored = true } }
            };

            IList<ReleaseInfo> releases = found.ToList();
            if (rank)
            {
                releases = DeezerParser.RankSearchedTitleFirst(releases);
            }

            var decisions = releases.Select(r => new DownloadDecision(new RemoteAlbum
            {
                Release = r,
                ParsedAlbumInfo = Parser.ParseAlbumTitle(r.Title),
                Artist = Artist,
                Albums = new List<Album> { album },
                DownloadAllowed = true
            })).ToList();

            var config = new Mock<IConfigService>();
            var delay = new Mock<IDelayProfileService>();
            delay.Setup(d => d.BestForTags(It.IsAny<HashSet<int>>())).Returns(new DelayProfile());
            var definitions = new Mock<IQualityDefinitionService>();
            definitions.Setup(d => d.Get(It.IsAny<Quality>()))
                .Returns((Quality q) => Quality.DefaultQualityDefinitions.Single(d => d.Quality == q));

            return new DownloadDecisionPriorizationService(config.Object, delay.Object, definitions.Object, new AlbumYearMatcher())
                .PrioritizeDecisions(decisions)
                .Select(d => d.RemoteAlbum.Release)
                .ToList();
        }

        // a 4:00 single: Lidarr's preferred FLAC size is 240 s at 895 kbit/s, 27.49 MB. The 26.7 MB original is under it
        // and the 57 MB remix is within 100 MB over it, so Lidarr prefers the remix whatever order they arrive in.
        [Fact]
        public void LidarrPrefersTheLargerRemixOnItsOwn()
        {
            Prioritize(240, false, Found("Energy", 26_700_000), Found("Energy (Mell Hall Remix)", 57_000_000))
                .First().Album.ShouldBe("Energy (Mell Hall Remix)");
        }

        [Theory]
        [InlineData(240)] // the original is under Lidarr's preferred size
        [InlineData(210)] // the original is over it
        [InlineData(0)] // Lidarr has no duration for the album
        public void TheSearchedTitleRanksFirst(int albumDurationSeconds)
        {
            var ranked = Prioritize(albumDurationSeconds,
                true,
                Found("Energy (Mell Hall Remix)", 57_000_000),
                Found("Energy (LO'99 Remix)", 54_600_000),
                Found("Energy", 26_700_000));

            ranked.Select(r => r.Album).ShouldBe(new[] { "Energy", "Energy (Mell Hall Remix)", "Energy (LO'99 Remix)" });
        }

        [Fact]
        public void QualityStillComesFirst()
        {
            var ranked = Prioritize(240,
                true,
                Found("Energy", 8_000_000, "MP3 320"),
                Found("Energy (Mell Hall Remix)", 57_000_000));

            ranked.First().Album.ShouldBe("Energy (Mell Hall Remix)");
        }

        [Fact]
        public void OtherVersionsStayInTheResultsOneStepLower()
        {
            var ranked = DeezerParser.RankSearchedTitleFirst(new List<ReleaseInfo>
            {
                Found("Energy (Mell Hall Remix)", 57_000_000),
                Found("Energy", 26_700_000),
                Found("Energy (LO'99 Remix)", 54_600_000)
            });

            ranked.Select(r => r.Album).ShouldBe(new[] { "Energy", "Energy (Mell Hall Remix)", "Energy (LO'99 Remix)" });
            ranked.Select(r => r.IndexerPriority).ShouldBe(new[] { IndexerPriority, IndexerPriority + 1, IndexerPriority + 1 });
        }

        [Fact]
        public void ASearchThatFindsOnlyOtherVersionsKeepsTheIndexersPriority()
        {
            var found = new List<ReleaseInfo>
            {
                Found("Energy (LO'99 Remix)", 54_600_000),
                Found("Energy (Mell Hall Remix)", 57_000_000)
            };

            var ranked = DeezerParser.RankSearchedTitleFirst(found);

            ranked.ShouldBe(found);
            ranked.ShouldAllBe(r => r.IndexerPriority == IndexerPriority);
        }

        [Fact]
        public void ASearchWithoutATitleIsLeftAlone()
        {
            // an artist search
            var found = new List<ReleaseInfo>
            {
                Found("Energy (Mell Hall Remix)", 57_000_000, searched: null),
                Found("Energy", 26_700_000, searched: null),
                new ReleaseInfo { Album = "Energy", IndexerPriority = IndexerPriority }
            };

            var ranked = DeezerParser.RankSearchedTitleFirst(found);

            ranked.ShouldBe(found);
            ranked.ShouldAllBe(r => r.IndexerPriority == IndexerPriority);
        }
    }
}
