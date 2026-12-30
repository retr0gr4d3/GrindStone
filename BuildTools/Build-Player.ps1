# Builds the game player for Windows from the Mugetsu folder and puts it, with its license texts, where the
# Skua.App.Avalonia build looks for it: player\<version>-windows\Mugetsu (ARM64: player\<version>-windows-arm64\Mugetsu).
#
#   powershell -ExecutionPolicy Bypass -File BuildTools\Build-Player.ps1          (normal, needs a CPU with AVX2)
#   powershell -ExecutionPolicy Bypass -File BuildTools\Build-Player.ps1 -NoAvx2  (for CPUs without AVX2)
#
# Builds for x64 or ARM64, whichever the installed Rust toolchain is for; -Arch only checks that it's the expected one.
#
# Needs Rust (the version in Mugetsu\source\RUST_VERSION), the Visual C++ build tools, Java 17 or newer and git.
param([switch]$NoAvx2, [ValidateSet('', 'x64', 'arm64')][string]$Arch = '')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$mugetsu = Join-Path $root 'Mugetsu'
$source = Join-Path $mugetsu 'source'

foreach ($tool in 'git', 'cargo', 'rustc', 'java') {
    if (-not (Get-Command $tool -ErrorAction SilentlyContinue)) {
        throw "Building the game player needs '$tool' on PATH. See 'Building the game player' in BuildTools\README.md."
    }
}
$rust = (Get-Content (Join-Path $source 'RUST_VERSION') -Raw).Trim()
if ((& cargo --version) -notmatch "^cargo $([regex]::Escape($rust))\b") {
    throw "Building the game player needs Rust $rust, but cargo is '$(& cargo --version)'. Run: rustup toolchain install $rust; rustup default $rust"
}

$version = [regex]::Match((Get-Content (Join-Path $source 'patches\skua.patch') -Raw), '[0-9.]+-grindstone\.[0-9]+').Value
if (-not $version) { throw 'No player version found in Mugetsu\source\patches\skua.patch.' }

$triple = [regex]::Match(((& rustc -vV) -join "`n"), 'host: (\S+)').Groups[1].Value
$rustArch = if ($triple -like 'aarch64-*') { 'arm64' } else { 'x64' }
if ($Arch -and $Arch -ne $rustArch) {
    $wanted = if ($Arch -eq 'arm64') { "$rust-aarch64-pc-windows-msvc" } else { "$rust-x86_64-pc-windows-msvc" }
    throw "An $Arch game player is needed, but the installed Rust ($triple) builds $rustArch ones. Run: rustup toolchain install $wanted; rustup default $wanted. (On Windows on Arm an x64 player works too: set SkuaPlayerArch=x64.)"
}
if ($NoAvx2 -and $rustArch -ne 'x64') { throw '-NoAvx2 is only for x64 players.' }

$suffix = if ($rustArch -eq 'arm64') { '-arm64' } else { '' }
if ($NoAvx2) {
    $suffix = '-x86-64-v2'
    $env:MUGETSU_TARGET_CPU = 'x86-64-v2'
    $env:MUGETSU_TARGET_FEATURES = '+avx,+fma,+f16c'
} else {
    $env:MUGETSU_TARGET_CPU = $null
    $env:MUGETSU_TARGET_FEATURES = $null
}

Write-Host "Building game player $version$suffix from source. This takes a while, but only once per player version."
& (Join-Path $source 'build-windows.ps1')

# Files first, program last: the program's presence is what marks the player as complete.
$destination = Join-Path $root "player\$version-windows$suffix\Mugetsu"
if (Test-Path $destination) { Remove-Item -Recurse -Force $destination }
New-Item -ItemType Directory -Force (Join-Path $destination 'LICENSES') | Out-Null
Copy-Item (Join-Path $source 'release\*') $destination -Recurse -Force
Copy-Item (Join-Path $mugetsu 'LICENSE') (Join-Path $destination 'LICENSES\Mugetsu-LICENSE-GPL-3.0.txt')
Copy-Item (Join-Path $source 'build\out\Mugetsu.exe') $destination
Write-Host "Game player ready in $destination"
