using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.Parser;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // Lidarr/Lidarr#5849: Lidarr's release title parser drops "(Mwah)" from "Blow Your Mind (Mwah)", and an album search
    // then rejects the result as "Wrong album". These run Lidarr's own parser and comparison, so a Lidarr update that
    // changes either shows up here.
    public class ParenthesisedTitleTests
    {
        private static string ParsedAlbum(string albumInTitle)
        {
            return Parser.ParseAlbumTitle($"Dua Lipa - {albumInTitle} (2016) [Explicit] [FLAC] [WEB]")!.AlbumTitle;
        }

        // the comparison SingleAlbumSearchMatchSpecification makes before rejecting a result as "Wrong album"
        private static bool PassesWrongAlbumCheck(string searched, string parsed)
        {
            return searched.CleanArtistName() == parsed.CleanArtistName();
        }

        [Theory]
        [InlineData("Blow Your Mind (Mwah)")]
        [InlineData("Legacy: The Creedence Clearwater Revival Years (John's Version)")]
        [InlineData("Hybrid Theory (20th Anniversary Edition) (Deluxe)")]
        public void TheSearchedAlbumPassesLidarrsWrongAlbumCheck(string title)
        {
            // what Lidarr does with Deezer's title today
            PassesWrongAlbumCheck(title, ParsedAlbum(title)).ShouldBeFalse();

            PassesWrongAlbumCheck(title, ParsedAlbum(DeezerResultFilter.ReleaseTitleAlbum(title, title))).ShouldBeTrue();
        }

        [Fact]
        public void TheFlattenedTitleReadsNaturally()
        {
            DeezerResultFilter.ReleaseTitleAlbum("Blow Your Mind (Mwah)", "Blow Your Mind (Mwah)").ShouldBe("Blow Your Mind Mwah");
        }

        [Theory]
        [InlineData("Blow Your Mind (Mwah) (Acoustic)", "Blow Your Mind (Mwah)")]
        [InlineData("Blow Your Mind (Mwah)", null)]
        [InlineData("Blow Your Mind (Mwah)", "Blow your mind (Mwah)")]
        public void OtherResultsKeepDeezersTitle(string deezerTitle, string searched)
        {
            DeezerResultFilter.ReleaseTitleAlbum(deezerTitle, searched).ShouldBe(deezerTitle);
        }

        [Fact]
        public void AnotherVersionIsStillRejected()
        {
            const string searched = "Blow Your Mind (Mwah)";
            var acoustic = DeezerResultFilter.ReleaseTitleAlbum("Blow Your Mind (Mwah) (Acoustic)", searched);

            PassesWrongAlbumCheck(searched, ParsedAlbum(acoustic)).ShouldBeFalse();
        }

        [Theory]
        [InlineData("Best of Moody Recordings, Volume One")]
        [InlineData("Selected Ambient Works [Remastered]")]
        public void TitlesLidarrAlreadyParsesWholeAreUnchanged(string title)
        {
            PassesWrongAlbumCheck(title, ParsedAlbum(title)).ShouldBeTrue();
            DeezerResultFilter.ReleaseTitleAlbum(title, title).ShouldBe(title);
        }
    }
}
