#!/usr/bin/env bash
# Builds the game player for Linux from the Mugetsu folder and puts it, with its license texts, where the
# Skua.App.Avalonia build looks for it: player/<version>-linux/Mugetsu.
#
#   bash BuildTools/build-player.sh             (normal, needs a CPU with AVX2)
#   bash BuildTools/build-player.sh --no-avx2   (for CPUs without AVX2)
#
# Needs Rust (the version in Mugetsu/source/RUST_VERSION), Java 17 or newer, git, curl, unzip and the libraries
# listed in Mugetsu/source/README.md.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
source="$root/Mugetsu/source"

suffix=""
unset MUGETSU_TARGET_CPU MUGETSU_TARGET_FEATURES
case "${1:-}" in
    "") ;;
    --no-avx2)
        suffix="-x86-64-v2"
        export MUGETSU_TARGET_CPU=x86-64-v2 MUGETSU_TARGET_FEATURES=+avx,+fma,+f16c ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
esac

for tool in git cargo java curl unzip; do
    if ! command -v "$tool" >/dev/null; then
        echo "Building the game player needs '$tool' on PATH. See 'Building the game player' in BuildTools/README.md." >&2
        exit 1
    fi
done
rust="$(tr -d '[:space:]' < "$source/RUST_VERSION")"
if [[ "$(cargo --version)" != "cargo $rust "* ]]; then
    echo "Building the game player needs Rust $rust, but cargo is '$(cargo --version)'. Run: rustup toolchain install $rust; rustup default $rust" >&2
    exit 1
fi

version="$(sed -nE 's/^\+ProductVersion = "([0-9.]+-grindstone\.[0-9]+)".*/\1/p' "$source/patches/skua.patch")"
if [[ -z "$version" ]]; then echo "No player version found in Mugetsu/source/patches/skua.patch." >&2; exit 1; fi

echo "Building game player $version$suffix from source. This takes a while, but only once per player version."
bash "$source/build-linux.sh"

# Files first, program last: the program's presence is what marks the player as complete.
destination="$root/player/$version-linux$suffix/Mugetsu"
rm -rf "$destination"
mkdir -p "$destination/LICENSES"
cp "$source"/release-linux/* "$destination/"
cp "$source"/release/LICENSES/* "$destination/LICENSES/"
cp "$root/Mugetsu/LICENSE" "$destination/LICENSES/Mugetsu-LICENSE-GPL-3.0.txt"
cp "$source/build/out/Mugetsu" "$destination/"
echo "Game player ready in $destination"
