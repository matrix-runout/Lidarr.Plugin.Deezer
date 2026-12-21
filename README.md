# Deezer for Lidarr
This plugin provides a Deezer indexer and downloader client for Lidarr using direct communication rather than using Deemix as a middleman.

### ⚠️ WARNING: Deezer seems to be cracking down on downloading tools and this wasn't designed super well for that, I've made minor changes to try to improve it, but there's still no guarantee you won't be limited or banned. ⚠️

## Documentation
- [Installation](docs/installation.md): Lidarr versions, which release Lidarr installs, and setup steps.
- [Switching from another Deezer plugin](docs/switching.md): moving from TrevTV's plugin, and removing a duplicate copy.
- [Changelog](docs/changelog.md): what changed in each release.

## About this fork
This is a fork of [TrevTV/Lidarr.Plugin.Deezer](https://github.com/TrevTV/Lidarr.Plugin.Deezer). The upstream plugin's last release was 10.1.0.18 in November 2025, and its maintainer isn't merging pull requests. This fork fixes problems that cost users their ARLs or left them with failed downloads, and protects the ARL in Lidarr's interface.

The main differences from upstream:
- **ARL protection:** Lidarr masks the ARL in its interface and API, and a Saved ARL field shows only its last four characters.
- **Gentler on your account:** the plugin paces track downloads and search lookups, stops an album as soon as Deezer rejects the ARL, and no longer retries a dead session without limit.
- **Fewer failed grabs:** search results only offer FLAC or MP3 320 when every track on the album is available at that quality.
- **Problems you can see:** failed downloads appear in Activity so Lidarr can search again, and **System** > **Status** reports a dead ARL or a Deezer edition missing from MusicBrainz.
- **MusicBrainz tagging:** downloaded files carry the release, artist, and recording IDs Lidarr matched, which helps imports.
- **Maintained dependencies:** the plugin builds [a maintained fork of DeezNET](https://github.com/matrix-runout/DeezNET) from source, and Dependabot, CodeQL, and signed build provenance cover both projects.

You can't install this fork alongside TrevTV's plugin. See [Switching from another Deezer plugin](docs/switching.md).

## Licensing
All of these libraries have been merged into the final plugin assembly due to (what I believe is) a bug in Lidarr's plugin system.
- [Newtonsoft.Json](https://github.com/JamesNK/Newtonsoft.Json) is licensed under the MIT license. See [LICENSE](https://github.com/JamesNK/Newtonsoft.Json/blob/master/LICENSE.md) for the full license.
- [BouncyCastle.Cryptography](https://github.com/bcgit/bc-csharp) is licensed under the MIT license. See [LICENSE](https://github.com/bcgit/bc-csharp/blob/master/LICENSE.md) for the full license.
- [TagLibSharp](https://github.com/mono/taglib-sharp) is licensed under the LGPL-2.1 license. See [COPYING](https://github.com/mono/taglib-sharp/blob/main/COPYING) for the full license.
- [DeezNET](https://github.com/matrix-runout/DeezNET) (a fork of [TrevTV/DeezNET](https://github.com/TrevTV/DeezNET)) is licensed under the GPL-3.0 license. See [LICENSE](https://github.com/matrix-runout/DeezNET/blob/main/LICENSE) for the full license.
