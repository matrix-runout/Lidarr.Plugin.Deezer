# Switch from another Deezer plugin
Only one copy of a Deezer plugin can be installed. Two copies (for example TrevTV's plugin and this fork) define the same indexer and download client, and Lidarr then fails with `Sequence contains more than one matching element` in the logs. This plugin shows a health check error on the System > Status page when it finds more than one copy.

To switch from TrevTV's plugin:
1. Back up Lidarr (System > Backup > Backup Now).
2. In System > Plugins, uninstall the TrevTV Deezer plugin, then restart Lidarr.
3. Install this plugin from `https://github.com/matrix-runout/Lidarr.Plugin.Deezer`, then restart Lidarr again.

Your Deezer indexer and download client settings are kept in Lidarr's database, so you don't need to add them again.

If you installed this fork's 10.1.0.1 release, the uninstall button can't remove it, because that build reports TrevTV as its owner. Remove its folder manually instead:
1. Stop Lidarr.
2. In Lidarr's `plugins` folder, delete the `Lidarr.Plugin.Deezer` folder that sits under an owner folder other than `matrix-runout` or `TrevTV`. The `plugins` folder is `/var/lib/lidarr/plugins` for a native Linux install, or `/config/plugins` in Docker.
3. Start Lidarr and install the current release.

### Installed before the move to matrix-runout?
This fork moved to `matrix-runout/Lidarr.Plugin.Deezer` from its previous GitHub account. Lidarr keeps each plugin in a folder named after the repository owner, so the first update after the move installs into a new folder next to the old one. On its first start, the updated plugin removes the old copy and logs a warning asking you to restart Lidarr. Restart once and the duplicate is gone. Your indexer and download client settings are kept.

If System > Plugins still lists Deezer twice after the restart, uninstall both, install from `https://github.com/matrix-runout/Lidarr.Plugin.Deezer`, and restart Lidarr.
