# Install Deezer for Lidarr
This requires Lidarr 3.1.6.5078 or later. Plugin support reached the `master` branch in [3.1.6.5079](https://github.com/Lidarr/Lidarr/releases/tag/v3.1.6.5079), so any current release works. Lidarr 4.x needs 4.0.0.5222 or later.

Each version has two releases: one with `Lidarr.Plugin.Deezer.net8.0.zip` for Lidarr 3.x, and one tagged `-net10.0` with `Lidarr.Plugin.Deezer.net10.0.zip` for Lidarr 4.x. Lidarr installs the one for its own .NET version and skips a release whose **Minimum Lidarr Version** is newer than itself. On an older Lidarr, it installs the newest release that still supports it.

My docker-compose is set up like the following.
```yml
  lidarr:
    image: ghcr.io/hotio/lidarr:release
    container_name: lidarr
    environment:
      - PUID:100
      - PGID:1001
      - TZ:Etc/UTC
    volumes:
      - /path/to/config/:/config
      - /path/to/downloads/:/downloads
      - /path/to/music:/music
    ports:
      - 8686:8686
    restart: unless-stopped
```

1. In Lidarr, go to `System -> Plugins`, paste `https://github.com/matrix-runout/Lidarr.Plugin.Deezer` into the GitHub URL box, and press Install.
2. Go into the Indexer settings and press Add. In the modal, choose `Deezer` (under Other at the bottom).
3. Paste your Deezer ARL into the ARL box and press Save. It will load for a while as it makes several calls to Deezer. After saving, the ARL is masked, and the Saved ARL field shows its last four characters so you can compare it with a new one.
4. Go into the Download Client settings and press Add. In the modal, choose `Deezer` (under Other at the bottom).
5. Put the path you want to download tracks to and fill out the other settings to your choosing.
   - If you want `.lrc` files to be saved, go into the Media Management settings and enable Import Extra Files and add `lrc` to the list.
6. Go into the Profile settings and find the Delay Profiles. On each (by default there is only one), click the wrench on the right and toggle Deezer on.
7. Optional: To prevent Lidarr from downloading all track files into the base artist folder rather than into their own separate album folder, go into the Media Management settings and enable Rename Tracks. You can change the formats to your liking, but it helps to let each album have their own folder.
