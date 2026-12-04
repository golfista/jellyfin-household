#!/bin/sh
# Build the plugin DLL. Needs the .NET 10 SDK. Output: dist/
set -e
cd "$(dirname "$0")"
dotnet publish src/Jellyfin.Plugin.Household/Jellyfin.Plugin.Household.csproj -c Release -o dist
ls -l dist/Jellyfin.Plugin.Household.dll
