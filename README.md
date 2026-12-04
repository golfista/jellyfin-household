# Household

**"Who's watching?" for Jellyfin.** Link the accounts of the people you live with into a household, and switch between them from a profile picker, without passwords, the way streaming services do it.

[![License: GPL-3.0](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)
[![Jellyfin 12.4](https://img.shields.io/badge/Jellyfin-12.4-AA5CC3)](https://jellyfin.org)
[![Latest release](https://img.shields.io/github/v/release/golfista/jellyfin-household)](https://github.com/golfista/jellyfin-household/releases)

Each person keeps their own Jellyfin account, with its own history, Next Up, favorites and settings. Household only adds the picker and the switching. Native apps use the same JSON API under `/household/*`.

---

## Features

- **Profile picker.** After signing in on the web, a full-screen picker shows every profile in the household. Pick one and the browser switches to that account. The pick is remembered for 24 hours (a setting).
- **PINs.** An optional 4-digit PIN per profile. Wrong tries lock the profile for a while (5 tries, 15 minutes by default), and a device can skip the PIN once it has been entered there.
- **Created profiles.** Make profiles for kids or guests without giving them a sign-in of their own: up to 10 profiles per household (a setting), each with its own age rating limit. A created profile can get its own username and password later.
- **Shared plan.** Created profiles follow the household admin's playback, transcoding and download permissions, and share the admin's number of screens.
- **Invites.** Invite existing accounts with a link, a code or their name. Invites expire after 7 days.
- **Pictures.** Default pictures for new profiles, uploads, and preset collections: drop folders of JPEG, PNG or WebP pictures into the pictures folder and they appear in the picture chooser.
- **Edit mode.** Reorder profiles, change nicknames, pictures, PINs and age ratings, delete created profiles, delete the household.
- **Merging.** Two households can become one (off by default).
- **Admin page.** Dashboard → Plugins → Household: every household, linking accounts, picture collections and settings.

## Install

**Requirements**
- Jellyfin **12.4** (target ABI 12.4.0.0).
- For the web picker: the third-party **[File Transformation](https://github.com/IAmParadox27/jellyfin-plugin-file-transformation)** plugin. Without it the API still works for native apps, but the web client gets no picker.

**Steps**
1. Dashboard → Plugins → Repositories → **+**, and add
   ```
   https://raw.githubusercontent.com/golfista/jellyfin-household/main/manifest.json
   ```
2. Dashboard → Plugins → Catalog → **Household** → Install.
3. Restart Jellyfin.

**Out of the box** only server admins create households (from the admin page), and merging is off. "Anyone may create or join a household" and "Allow merging households" are settings.

## Privacy

Written for the server's admin: on your server you are the operator, and what Household does with your users' accounts is yours to explain to them.

**What a household means for its members:**
- **Anyone signed in to a member's account can switch to any other member's profile and use the server as them** (watch history, ratings, comments, requests), without a password, unless that profile has a PIN.
- Members can also set another member's nickname, picture and PIN; a profile that already has a PIN asks for it first. Adults (members without parental limits) can set the age rating of created or already-limited profiles, without a PIN.
- **Server admins can add an account to a household without asking that person.**

**Stored** in SQLite in Jellyfin's data folder (`household/household.db`):
- households, their members, nicknames and order;
- open invites (deleted when answered, or after 7 days);
- PIN hashes (never the PIN itself) with a wrong-try counter;
- device keys for "skip the PIN on this device", stored as hashes and dropped after 90 days unused;
- a household-level event log (joined, left, renamed, PIN reset by an admin, and so on), **pruned after a year**;
- one server-wide count of profile switches per day.

Individual switches and wrong PINs are never logged. Profile pictures are saved the way Jellyfin saves its own user pictures. Created profiles are real, hidden Jellyfin accounts with a random password nobody sees.

**Who sees what:** members of a household see each other's profile names, pictures and nicknames in the picker. Server admins see every household on the admin page. Nothing is visible to people outside the household.

**Outside services:** none.

**Deleting a person's data:** delete their Jellyfin account. Household then removes their membership, PIN, device keys, invites and the log entries about them, and passes the household admin role on if needed. A created profile without a sign-in of its own is deleted, with its history, when it leaves its household.

## Build from source

Needs the .NET 10 SDK.

```sh
./build.sh      # dotnet publish -c Release -> dist/
```

Copy `dist/Jellyfin.Plugin.Household.dll` into a `Household_<version>/` folder under Jellyfin's `plugins/` folder and restart.

## Status

Built for one family server and shared as is. Issues are welcome; there's no support promise. Development happens elsewhere and versions are published here when they're ready, so commits arrive in batches.

Works alongside **[Sampler](https://github.com/golfista/jellyfin-sampler)** (previews, comments, ratings and a server-built Home), but neither needs the other.

## License

Copyright (C) 2026 golfista

Household is free software: you can redistribute it and/or modify it under the terms of the **GNU General Public License version 3** as published by the Free Software Foundation. It comes with no warranty. See [LICENSE](LICENSE).
