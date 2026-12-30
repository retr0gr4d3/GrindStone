#!/usr/bin/env bash
# Builds the Linux release: a self-contained GrindStone for this computer's processor (x64 or ARM64) with its game player, skua.swf and plugins,
# packed as Build/GrindStone-<version>-linux-<x64|arm64>.tar.gz (one GrindStone/ folder; extract it and run ./GrindStone.Manager),
# plus, when vpk is installed, a self-updating Velopack AppImage in Build/Releases-linux.
#
#   ./package-linux.sh            (version from Directory.Build.props)
#   ./package-linux.sh 2.2.0
#
# Set SkuaPlayerLocal=<folder with the Mugetsu binary> to use that player instead of building it from Mugetsu/, and
# SkuaPlayerAvx=true to also build the one for CPUs without AVX2.
set -euo pipefail

root="$(cd "$(dirname "$0")" && pwd)"
version="${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props" | head -n 1)}"
case "$(uname -m)" in
    x86_64) arch=x64; rust_target=x86_64-unknown-linux-gnu ;;
    aarch64) arch=arm64; rust_target=aarch64-unknown-linux-gnu ;;
    *) echo "Unsupported processor: $(uname -m)" >&2; exit 1 ;;
esac
rid="linux-$arch"
out="$root/Build/$rid"

rm -rf "$out"
cargo build --release --target "$rust_target" --manifest-path "$root/Skua.X11Host/Cargo.toml"
dotnet publish "$root/Skua.App.Avalonia/Skua.App.Avalonia.csproj" -c Release -r "$rid" --self-contained true -o "$out"
# The manager is the launcher (and Velopack entry point); it starts ./GrindStone from the same folder.
dotnet publish "$root/Skua.Manager.Avalonia/Skua.Manager.Avalonia.csproj" -c Release -r "$rid" --self-contained true -o "$out"

# Plugins next to the app are copied into the data folder at startup (see PluginManager).
mkdir -p "$out/plugins"
for plugin in Skua.Plugin.DailyTracker Skua.Plugin.ButlerV5 Skua.Plugin.Cosmetics; do
    dotnet build "$root/$plugin/$plugin.csproj" -c Release
done
cp "$root/Skua.Plugin.DailyTracker/bin/Release/net10.0/Skua.Plugin.DailyTracker.dll" \
   "$root/Skua.Plugin.ButlerV5/bin/Release/net10.0/ButlerV5.dll" \
   "$root/Skua.Plugin.Cosmetics/bin/Release/net10.0/Skua.Plugin.Cosmetics.dll" \
   "$out/plugins/"

chmod +x "$out/GrindStone" "$out/GrindStone.Manager" "$out/player/Mugetsu"
if [[ -f "$out/player-x86-64-v2/Mugetsu" ]]; then chmod +x "$out/player-x86-64-v2/Mugetsu"; fi
archive="$root/Build/GrindStone-$version-$rid.tar.gz"
tar -C "$root/Build" --transform "s,^$rid,GrindStone," --owner=0 --group=0 --numeric-owner -czf "$archive" "$rid"
echo "Built $archive"

# Velopack AppImage + update feed. The channel must match ClientUpdateService.ChannelFor; it also keeps
# the nupkg/releases json names apart from the Windows ones in the same GitHub release.
if command -v vpk >/dev/null; then
    rm -rf "$root/Build/Releases-linux"
    vpk pack -u GrindStone -v "$version" -p "$out" -e GrindStone.Manager -r "$rid" --channel "$rid" \
        --packTitle "GrindStone Manager" -i "$root/Skua.Shared.Avalonia/Assets/SkuaImage.png" \
        -o "$root/Build/Releases-linux"
    echo "Built Velopack release in $root/Build/Releases-linux"
else
    echo "vpk not found; skipped the AppImage (dotnet tool install -g vpk)"
fi
