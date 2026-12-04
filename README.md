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

## Privacy

Written for the server's admin: on your server you are the operator, and what Household keeps about your users is yours to explain to them.

**Stored** in SQLite in Jellyfin's data folder (`household/household.db`):
- households, their members, nicknames and order;
- open invites (deleted when answered, or after 7 days);
- PIN hashes (never the PIN itself) with a wrong-try counter;
- device keys for "skip the PIN on this device", stored as hashes and dropped after 90 days unused;
- a household-level event log (joined, left, renamed, PIN reset by an admin…), **pruned after a year**;
- one server-wide count of profile switches per day.

Individual switches and wrong PINs are never logged. Profile pictures are saved the way Jellyfin saves its own user pictures. Created profiles are real (hidden) Jellyfin accounts with a random password nobody sees.

**Who sees what:** members of a household see each other's profile names, pictures and nicknames in the picker. Server admins see every household on the admin page. Nothing is visible to people outside the household.

**Outside services:** none.

**Deleting a person's data:** delete their Jellyfin account. Household then removes their membership, PIN, device keys, invites and the log entries about them, and passes the household admin role on if needed. A created profile with no sign-in of its own is deleted with its history when it leaves its household.

## Build from source

Needs the .NET 10 SDK.

```sh
./build.sh      # dotnet publish -c Release -> dist/
```

Copy `dist/Jellyfin.Plugin.Household.dll` into a `Household_<version>/` folder under Jellyfin's `plugins/` folder and restart.

## Status and licence

Built for one family server and published as is. Issues are welcome; there is no support promise. Works alongside [Sampler](https://github.com/golfista/jellyfin-sampler), but neither needs the other.

MIT licence, see [LICENSE](LICENSE).
