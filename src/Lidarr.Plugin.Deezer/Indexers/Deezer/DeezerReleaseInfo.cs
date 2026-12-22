using NzbDrone.Core.Parser.Model;

namespace NzbDrone.Core.Indexers.Deezer
{
    public class DeezerReleaseInfo : ReleaseInfo
    {
        // an album search result whose Deezer title isn't the searched title: an edition or version of it, such as
        // "Energy (Mell Hall Remix)" for "Energy"
        public bool IsOtherVersion { get; set; }
    }
}
