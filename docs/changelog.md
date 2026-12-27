# Changelog
Each merge to `main` that changes the plugin publishes a release. Merges that only change documentation or CI configuration don't. Every release also lists its commits on the [Releases page](https://github.com/matrix-runout/Lidarr.Plugin.Deezer/releases).

### 10.2.0.150
- Includes DeezNET built from [matrix-runout/DeezNET#19](https://github.com/matrix-runout/DeezNET/pull/19).
- When Deezer's CDN refuses the same recording on another album, the plugin tries the track's next album at that quality. It moves to the quality below only after the last album. Before, one refused copy sent the download straight to the lower quality.
- A file the CDN refused isn't requested again when another album lists it under a different track ID.
- A server error or a rate limit from the CDN for a replacement track, or for another album's copy, now fails the track instead of lowering the quality. A later attempt can still get the better file.
- When no copy downloads, the error in the Lidarr log is the CDN's refusal and not a report that the track has no audio.
- The help text for **Fall Back to Lower Quality** says that the plugin tries a replacement Deezer names for the track at each quality before the next one down.

### 10.2.0.145
- Includes DeezNET built from [matrix-runout/DeezNET#18](https://github.com/matrix-runout/DeezNET/pull/18).
- With **Fall Back to Lower Quality** on, a download that's already below the grabbed quality goes on to the next quality when Deezer's CDN refuses the file. Before, a FLAC grab that the CDN refused at MP3 320 failed without trying MP3 128. After the last quality, the plugin looks for the same recording on the track's other Deezer albums.
- A refusal at the grabbed quality still fails the track, and so does a server error at any quality, so a later attempt can still get the better file.
- The help text for **Fall Back to Lower Quality** gives the order: the track's own lower qualities first, then the same recording on another album.

### 10.2.0.142
- Includes DeezNET 1.2.9, built from [matrix-runout/DeezNET#15](https://github.com/matrix-runout/DeezNET/pull/15), [#16](https://github.com/matrix-runout/DeezNET/pull/16) and [#17](https://github.com/matrix-runout/DeezNET/pull/17).
- A track that Deezer no longer serves under its own ID downloads from the replacement Deezer points it at, as the Deezer app does. Labels that deliver a release again leave the old track IDs without audio, and those tracks used to fail the album. Tags still come from the track Lidarr grabbed.
- With **Fall Back to Lower Quality** on, a FLAC grab that has no MP3 320 either goes on to MP3 128 instead of failing. The setting's help text says so.
- When a track has no audio at any quality, the plugin looks for the same recording on the track's other Deezer albums, such as a reissue or a deluxe edition. It uses the track there with the same ISRC and the same length, to within two seconds.
- The plugin sends a request for a track, album or search page again once, after 2 seconds, when the connection drops or Deezer answers with a server error.
- The plugin tags files with the ISRC, the barcode, the label, the copyright and the composers when Deezer has them.

### 10.2.0.141
- The indexer's **ARL** setting keeps only the ARL from what you paste. It removes spaces and line breaks, surrounding quotes, a trailing semicolon and a leading `arl=`, so a value copied from the browser's cookie list works as pasted.

### 10.2.0.140
- The plugin tries a track download that fails because of the connection up to three times before the track counts as failed. Before, one stalled, reset or closed connection failed the track, which failed the album, and Lidarr blocklisted a release that would have downloaded on the next try.
- The plugin tries again after a stall, an incomplete download, a failed or reset connection, a timeout, and an error page from Deezer in place of an answer. It doesn't try again after a rejected ARL, a track with no audio, an error status from Deezer's CDN or a failed audio check. A missing or too-long download path and a full disk also fail the track at once.
- The wait before each new attempt starts at 2 seconds and grows with each attempt and with the **Download Delay** setting, up to one minute.

### 10.2.0.134
- Album searches list the release titled like the searched album ahead of other versions of it. Lidarr's release title parser drops the part of a title in parentheses, so a search for the single `Energy` also accepted `Energy (Mell Hall Remix)` and four more remix singles. Lidarr then preferred the remixes for their size, and an automatic search could grab one instead of the original. When a search finds both the searched title and other versions, the plugin now gives the other versions an indexer priority one step lower, which Lidarr compares before size.
- The other versions still appear in the results and you can still grab them. A search that finds only other versions leaves them at the indexer's priority. A search for a remix release by its own title, such as `Energy (Mell Hall Remix)`, treats that title as the searched one.
- Quality, custom format score and year still come first, so a FLAC remix ranks above an MP3 copy of the original. At the same quality, a lowered result also ranks below a result from another indexer that has the same priority as Deezer.

### 10.2.0.129
- A barcode lookup that Deezer's public API refuses no longer fails the indexer. Deezer plans to close this API to unauthenticated callers in January 2027, and the barcode search is the plugin's only use of it in searches. Before, an HTTP error or a failed connection there counted as an indexer failure, so Lidarr skipped the title-only search and paused the Deezer indexer for every other search. The plugin now treats a refused lookup as no result and carries on.
- After a refused lookup, the plugin skips barcode lookups for an hour and writes one warning to the Lidarr log. Searches by artist and title aren't affected. A barcode lookup also gives up after 15 seconds.
- Includes DeezNET 1.2.8, built from [matrix-runout/DeezNET#14](https://github.com/matrix-runout/DeezNET/pull/14). Tagging waits at most 10 seconds for an album's genres from the public API, then tags the track without them. Before, a public API that didn't answer failed the tag write after 100 seconds.

### 10.2.0.120
- Files from a multi-disc album now have the disc number in front of the track number, such as `101 - Intro` and `201 - Intro`. Deezer restarts track numbers on each disc, so the download folder had two tracks numbered `01`, two numbered `02`, and so on. Single-disc albums keep names like `01 - Intro`. Let multi-disc downloads finish and import before you update, because a download that restarts after the update leaves its old files next to the new ones. The same happens if you grab an album again while files from an earlier version are still in its download folder, so import or delete those first.

### 10.2.0.113
- Downloads no longer fail when Deezer lists a track as longer than its real length. Deezer lists every track of `Best Of Moody Recordings, Vol. 1` at about 1.6 times its real length, so the completeness check rejected complete tracks as incomplete at every quality. A track now also passes when it's as long as the matching track on the album's MusicBrainz release. The plugin compares tracks by position, so it uses MusicBrainz lengths only when the monitored release has the same number of tracks as Deezer's album. A 30-second preview still fails.
- Searches for a single or an EP skip Deezer results with more than twice the tracks of the longest MusicBrainz release. Deezer often lists an album under its title track's name. A search for a 2-track single could return the 12-track album, and Lidarr then imported it over the album you already had. Album searches have no such limit, because Deezer's deluxe editions can have many more tracks than any MusicBrainz release.

### 10.2.0.111
- Track title tags include the version Deezer keeps apart from the title, such as `Watch The Sunrise (Axwell Remode)` instead of `Watch The Sunrise`. Without it, every track of a remix release had the same title. Lidarr matches tracks by title, so it often paired them with the wrong tracks and rejected the import with `Album match is not close enough`. Includes DeezNET built from [matrix-runout/DeezNET#11](https://github.com/matrix-runout/DeezNET/pull/11).

### 10.2.0.109
- Album searches find releases that Deezer files under another credited artist. Deezer files a release that two artists share under one of them, so Till West's `Same Man` appeared as `DJ Delicious - Same Man`, which Lidarr rejected as `Unknown Artist`. When a result titled like the searched album credits the searched artist, the plugin now lists the result under the searched artist. Artist searches still show Deezer's artist name.

### 10.2.0.106
- Album searches no longer reject the right Deezer release as `Wrong album` when the album's title has a part in parentheses, such as `Blow Your Mind (Mwah)`. Lidarr's release title parser drops that part ([Lidarr/Lidarr#5849](https://github.com/Lidarr/Lidarr/issues/5849)), so the plugin now lists a result titled exactly like the searched album without the parentheses (`Blow Your Mind Mwah`), which Lidarr matches. Other results keep Deezer's title, so a different version, such as `Blow Your Mind (Mwah) (Acoustic)`, is still rejected.

### 10.2.0.104
- Album searches find albums that Deezer lists under a different title or artist name. When the usual searches find nothing, the plugin tries, in order:
  - the titles of the album's other MusicBrainz releases, for example `Vol. 1` for `Volume One`
  - the album's barcodes, read from MusicBrainz and looked up on Deezer
  - the album title without the artist, which helps with Various Artists compilations

  Each extra search runs only when every search before it found nothing, so albums the plugin already found take no longer. The plugin lists a result it found by barcode or by another release's exact title under Lidarr's artist and album names, so Lidarr matches it to the searched album.

### 10.2.0.101
- Includes DeezNET 1.2.7, built from `matrix-runout/DeezNET`, where DeezNET moved. Its MusicBrainz user agent now links to the new address.

### 10.2.0.98
- The repository moved to `matrix-runout/Lidarr.Plugin.Deezer`. Lidarr installs this update into a new plugin folder, so the plugin removes the copy under the previous owner on its first start and logs a warning asking you to restart Lidarr. After the restart, one copy loads. See [Installed before the move to matrix-runout?](switching.md#installed-before-the-move-to-matrix-runout).

### 10.2.0.73
- A track whose Deezer release date is 0000-00-00 now downloads. Before, building its file name threw an error and the track failed to download.

### 10.2.0.71
- The plugin no longer writes an empty `.lrc` file when a track has no synced lyrics, or only blank lines for instrumental breaks. Tracks whose Deezer synced lyrics are all blank now fall back to LRCLIB.

### 10.2.0.68
- When the Deezer session expires while two albums download at the same time, the downloads share one session refresh. Before, each download refreshed the session separately at the same moment, a burst of requests that risks getting the ARL flagged.

### 10.2.0.65
- Tagging no longer stalls when Deezer's public API is over its request quota. The plugin retries three times, then tags the track without genres. Before, it retried every 5 seconds until Deezer accepted the request.

### 10.2.0.63
- A track that times out now fails the album download. Before, the plugin deleted the partial file, skipped the track, and marked the album Completed, so Lidarr imported it with the track missing.
- Large FLAC downloads no longer time out after 100 seconds on slow connections. A download that stops receiving data for 60 seconds fails instead of waiting forever.
- Tracks no longer get a CDN error page embedded as cover art when the cover is unavailable.
- Tracks with a release date of `0000-00-00` on Deezer are tagged. Before, the plugin left them without tags.
- Tracks are tagged with their disc number, and multi-disc albums get per-disc track counts.

### 10.2.0.57
- Album searches skip a Deezer release with fewer than half the tracks of the album's shortest MusicBrainz release. Deezer often lists the title-track single under the album's name, and Lidarr would grab it and then fail the import with `Has missing tracks`. Editions a few tracks longer or shorter are still offered.
- The missing-edition warning on **System** > **Status** no longer lists a single grabbed under an album's name. It only covers releases with at least half the tracks of the album's shortest MusicBrainz release.

### 10.2.0.56
- A track no longer fails when the plugin can't fetch its lyrics from Deezer or LRCLIB. The plugin tags and saves the track without lyrics and writes a warning to the Lidarr log. Before, one dropped connection to LRCLIB marked a fully downloaded album as failed, Lidarr blocklisted it, and the affected track had no tags.

### 10.2.0.51
- Searching for an album Deezer doesn't have now finishes in a second or two. When Deezer returns the artist's releases but none with the album's title, the indexer returns no Deezer results instead of looking up each release. A title still counts as the album if Lidarr would match it inexactly, for example with a small spelling difference or `Vol` for `Volume`.

### 10.2.0.49
- Album searches only look up Deezer results whose title matches the album. Deezer's search returns most of the artist's catalogue, and each result cost a paced album lookup that Lidarr then rejected. Title matching ignores case, accents, punctuation, and notes such as `(Deluxe Edition)`, `[Explicit]`, ` - EP` and ` - Single`.

### 10.2.0.47
- Searches skip Deezer results by other artists before looking them up. This now covers the plain artist-and-album search that answers most searches. A result counts when the searched artist is its main artist or one of its credited artists.

### 10.2.0.45
- First version of the artist filter for search results. It only applied to Deezer's `artist:` search, which returns nothing for most searches, so searches weren't noticeably faster until 10.2.0.47.

### 10.2.0.42
- Lidarr may not match a Deezer album on import when no MusicBrainz release of the album has the same number of tracks. When Lidarr grabs such an album, a warning on **System** > **Status** lists it with a [Harmony](https://harmony.pulsewidth.org.uk/) link for adding Deezer's edition to MusicBrainz. The warning clears once a release with the same track count appears after an artist refresh, or after 30 days. The plugin keeps the list in memory, so it starts empty after a restart.

### 10.2.0.41
- A health check on **System** > **Status** reports an error when Deezer no longer accepts the indexer's ARL or the account has no streaming subscription. It reports a warning when it can't reach Deezer. The check runs at startup, every 6 hours, after you save a Deezer indexer, and right after Deezer rejects the ARL during a search or download. Lidarr sends health check issues to any notification set up for them.
- Messages that said to replace the ARL in the download client now point to the indexer. Only the indexer has an ARL setting.

### 10.2.0.38
- Builds no longer show hundreds of DeezNET documentation warnings or repeat Lidarr's package advisories. No change to the plugin itself.

### 10.2.0.35
- When Deezer's edition of an album has a different track count from the monitored MusicBrainz release, downloaded files no longer carry that release's ID. Before, the ID made Lidarr compare the files with that release only, and the import failed with `Has missing tracks`.

### 10.2.0.34
- Failed downloads now appear in **Activity** with the number of tracks that failed. Lidarr blocklists the release, searches again if that's turned on, and deletes the download folder when the download client's **Remove Failed** setting is on. Before, failed albums disappeared from the queue and left their files behind.
- When Deezer rejects the ARL during a download, the item shows a warning instead of failing, so Lidarr doesn't blocklist a release that isn't at fault.
- Each quality downloads into its own folder, such as `Album [FLAC]`, so a failed attempt no longer shares a folder with a later grab of the same album.
- When a track fails after the plugin starts writing its file, the plugin deletes that file, so imports no longer pick up empty or partial files.
- If an album has one unavailable track, Lidarr now deletes the whole album's folder when **Remove Failed** is on. Turn it off to keep the files for a manual import.

### 10.2.0.31
- Searches recover when Deezer rejects the session token, which can happen well before the plugin's daily token refresh. Before, every search failed with `ArgumentNullException` and Lidarr paused the indexer for up to an hour. If Deezer still rejects the session after a refresh, the indexer reports that the ARL has probably expired.

### 10.2.0.30
- Builds pass again after new advisories for `SixLabors.ImageSharp` 3.1.12, which comes from Lidarr and doesn't ship with the plugin. The fixed versions need a paid license key to build, so the plugin suppresses these advisories until Lidarr updates. No change to the plugin itself.

### 10.2.0.27
- Builds against Lidarr 3.1.6.5078.

### 10.2.0.24
- Fixed a `MissingMethodException` in the duplicate install health check on Lidarr 3.1.5 and later. The check failed every time Lidarr ran its health checks.
- Releases target `main` again, so **System** > **Plugins** offers them as updates. Lidarr skipped 10.2.0.15 and 10.2.0.19 until their releases targeted `main`.

### 10.2.0.19
- **Hide Albums With Missing Tracks** now also catches tracks that Deezer lists but won't serve, which show as greyed out in the Deezer app. Before, Lidarr could grab an album with such a track, and the download failed on that track with error 2002.
- Merges that only change documentation or CI configuration no longer publish a release.

### 10.2.0.15
- Each release tag now points at the commit CI built, and releases publish one at a time so each changelog is complete. No change to the plugin itself.

### 10.2.0.13
- After a search, the plugin looks up each album at most two at a time with a short pause, instead of sending a whole page of lookups to Deezer at once.

### 10.2.0.12
- The indexer fields read **ARL** and **Saved ARL**, and Saved ARL sits directly below ARL.

### 10.2.0.9
- The plugin reports the repository CI built it from, so updating and uninstalling from **System** > **Plugins** use the right folder. Forks get this automatically.
- A health check reports an error on **System** > **Status** when it finds more than one installed copy of the plugin, and lists each folder.

### 10.2.0.7
- Lidarr masks the ARL in its interface and API. A new Saved ARL field shows its last four characters.
- Removed the code that downloaded shared ARLs from a public web page.
- Removed unused packages from the plugin: AngleSharp, AngleSharp.XPath, and a SkiaSharp preview build.
- Builds fail on high or critical NuGet advisories. CI runs DeezNET's decryption tests, pins its actions to commit SHAs, and attests build provenance. Verify a release with `gh attestation verify Lidarr.Plugin.Deezer.net8.0.zip --repo matrix-runout/Lidarr.Plugin.Deezer` (or the `net10.0` zip).
- Each release has two zips: `net8.0` for Lidarr 3.x and `net10.0` for Lidarr 4.x. Lidarr installs the one for its own .NET version.
- Dependabot updates the DeezNET submodule.

### 10.2.0.5
First release of this fork. Compared with TrevTV's 10.1.0.18:

**ARL and account safety**
- A rejected ARL now fails the validity check. Before, the check passed for any ARL.
- The plugin checks the ARL before downloading, and stops requesting an album's remaining tracks once Deezer rejects the ARL.
- Downloads pause between tracks (**Download Delay**, 1.5 seconds by default, with random extra time), and the indexer waits 1 second between search requests.

**Downloads**
- Search results only offer FLAC or MP3 320 when every available track on the album has a file at that quality. Before, the plugin offered FLAC for albums Deezer can't serve in FLAC, and every track failed with `NoSourcesAvailableException`.
- New advanced download client option, **Fall Back to Lower Quality** (off by default), downloads the next lower quality when a track isn't available at the grabbed one.
- Includes DeezNET 1.2.3. It fixes stale bytes at the end of decrypted tracks and limits session retries. See the [DeezNET changelog](https://github.com/matrix-runout/DeezNET#changelog).

**Tagging**
- Downloaded files get MusicBrainz release, release group, artist, and recording IDs from the album Lidarr matched. Based on [TrevTV/Lidarr.Plugin.Deezer#27](https://github.com/TrevTV/Lidarr.Plugin.Deezer/pull/27) by jtstothard, with recording IDs matched by track position so multi-disc albums tag correctly.

**Releases**
- Versions start at 10.2.0 so they sort above TrevTV's 10.1.0.x, and releases publish automatically instead of as drafts.
