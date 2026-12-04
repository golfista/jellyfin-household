# Household

A Jellyfin 12.4 server plugin that turns linked accounts into a **household with a profile picker**, the way streaming services do it. Each person keeps their own Jellyfin login, history and settings; the picker switches between them without passwords, with an optional 4-digit PIN per profile.

## What it does

| Area | What people get |
|---|---|
| **Profile picker** | After signing in on the web, a full-screen "Who's watching?" picker. Picking a profile switches the browser to that account. The picked profile is remembered for 24 hours (setting). |
| **Linked accounts** | Existing Jellyfin accounts join a household by invite (expires after 7 days) or by a server admin linking them. |
| **Created profiles** | Profiles made inside a household (kids, guests) without their own password, up to 10 profiles per household (setting). Each can have an age rating limit. |
| **PINs** | Optional per profile. Wrong tries lock the profile for a while (5 tries, 15 minutes by default). A device can skip the PIN after it has been entered once. |
| **Pictures** | Default pictures for new profiles, plus preset collections: drop folders of JPEG / PNG / WebP pictures into the pictures folder and they show up in the picker's picture chooser. |
| **Edit** | Order, nicknames, pictures, age ratings, delete a created profile, delete the household. |
| **Merging** | Two households can merge (off by default). |
| **Admin page** | Dashboard → Plugins → Household: every household, linking, settings. |

Native apps use the same JSON API under `/household/*`.

## Install

Requirements:
- Jellyfin **12.4** (target ABI 12.4.0.0).
- For the web picker: the third-party **[File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation)** plugin. Without it the API still works, but the web client gets no picker.

1. Dashboard → Plugins → Repositories → **+**, and add:
   `https://raw.githubusercontent.com/golfista/jellyfin-household/main/manifest.json`
2. Dashboard → Plugins → Catalog → **Household** → Install.
3. Restart Jellyfin.

Out of the box only server admins create households (Dashboard). "Anyone may create or join a household" is a setting.

## Data

Stored in SQLite under Jellyfin's data folder (`household/`): households, members and their nicknames and order, open invites, PIN hashes (never the PIN) with a wrong-try counter, device keys for "skip PIN on this device", a household event log pruned after a year, and daily switch counts. Individual switches and wrong PINs are never logged. Household calls no outside service.

## Build from source

Needs the .NET 10 SDK.

```sh
./build.sh      # dotnet publish -c Release -> dist/
```

Copy `dist/Jellyfin.Plugin.Household.dll` into a `Household_<version>/` folder under Jellyfin's `plugins/` folder and restart.

## Status and licence

Built for one family server and published as is. Issues are welcome; there is no support promise. Works alongside [Sampler](https://github.com/golfista/jellyfin-sampler), but neither needs the other.

MIT licence, see [LICENSE](LICENSE).
