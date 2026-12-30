# Build Tools

Build and packaging helpers used by the repository's root-level entry points.

## Main Windows build

Run `BuildProject.bat` from the repository root. It restores and builds the .NET projects, invokes `package-build.ps1`, and launches the packaged client.

During packaging, `Setup-Flex.ps1` is run automatically. It reuses a configured or discoverable Flex SDK, or downloads Apache Flex 4.16.1 when none is available. That first-time bootstrap requires a Java 8 JDK on `PATH`; CI provisions Java 8 automatically. The finished application bundles a separate Java 21 runtime for FFDec, so this build-time Java requirement does not apply to end users.

## Building the game player

The game player is built from the [`Mugetsu`](../Mugetsu) folder. The first build of `Skua.App.Avalonia` does this by itself when `player\<version>-<os>` is missing; later builds reuse it. That first build is long and needs, on `PATH`:

- [Rust](https://rustup.rs) 1.99.0 (`rustup toolchain install 1.99.0`, then `rustup default 1.99.0`). On Windows it also needs the Visual C++ build tools; on an ARM PC, that includes the ARM64 ones, unless you build the x64 player (see below).
- Java 17 or newer (the ActionScript build above needs Java 8, so build the player first if you switch between them)
- git

To build it on its own, run `BuildTools\Build-Player.ps1` (Windows) or `BuildTools/build-player.sh` (Linux). `-NoAvx2` / `--no-avx2` makes the extra player for CPUs without AVX2, which releases include. GitHub Actions builds them all, for x64 and ARM64, in `player.yml` and keeps them until the player's source changes.

The player is built for the same processor as the client: x64, or ARM64 on an ARM computer. On Windows on Arm, an x64 player that's already in `player\` is used too, and Windows emulates it. To build that one on purpose, set `SkuaPlayerArch=x64` and use the `1.99.0-x86_64-pc-windows-msvc` toolchain.

After changing the player, raise its version (`3.0.0-grindstone.N`, three places in `Mugetsu/source/patches/skua.patch`) so it gets built again.

## Release packaging

Run `Publish-Release.bat` from the repository root. It calls `BuildProject.bat` and then creates Velopack release assets for your computer's processor (x64 or ARM64). Pushing a `v*` tag makes all of them on GitHub.

## Android remote controller

Run:

```powershell
.\BuildTools\Build-AndroidApp.ps1
```

The generated APK is copied to the repository root and the Android project folder.

## Internal helpers

- `Get-ExeArchitecture.ps1` tells which processor a program is for, so packages always match it.
- `package-build.ps1` compiles the ActionScript client and assembles the Windows output.
- `Build-FFDecRuntime.ps1` stages the private Java 21 runtime used by bundled FFDec.

The AS3 compiler entry point remains in `Skua.AS3\compile-as3.ps1`, alongside its Flex-specific setup files.
