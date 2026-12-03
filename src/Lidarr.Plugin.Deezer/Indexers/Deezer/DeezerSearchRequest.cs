using NzbDrone.Common.Http;

namespace NzbDrone.Core.Indexers.Deezer
{
    // A search.music page request that remembers what it was searching for. Lidarr hands this same object back on the
    // IndexerResponse, so the parser can filter results even for queries that don't name the artist or album.
    public class DeezerSearchRequest : IndexerRequest
    {
        public DeezerSearchRequest(string url, HttpAccept httpAccept, string searchedArtist, string searchedAlbum, int? minTrackCount, bool isFallback)
            : base(url, httpAccept)
        {
            SearchedArtist = searchedArtist;
            SearchedAlbum = searchedAlbum;
            MinTrackCount = minTrackCount;
            IsFallback = isFallback;
        }

        public string SearchedArtist { get; }

        // null for artist searches; for an alternate-title search, the MusicBrainz release title that was searched
        public string SearchedAlbum { get; }

        // track count of the album's shortest MusicBrainz release; null when unknown or for artist searches
        public int? MinTrackCount { get; }

        // track count of the longest MusicBrainz release, set only when searching a single or EP
        public int? MaxTrackCount { get; init; }

        // the last tier; it never comes back empty just because nothing was credited to the artist
        public bool IsFallback { get; }

        // a public api album/upc: lookup rather than a search.music page; its result is the searched album by barcode,
        // so it skips the artist and title filters
        public bool IsBarcodeLookup { get; init; }

        // when set, matching results are reported under these names instead of Deezer's. Lidarr maps a result to the
        // searched album by its exact title, so a result found through another release's title or a barcode would
        // otherwise be rejected with "Unable to parse albums from release name".
        public string ReportArtistAs { get; init; }

        public string ReportAlbumAs { get; init; }
    }
}
