# Prints which processor a Windows program is for: x64, arm64 or x86. The packaging scripts use it so that the libraries,
# the Java runtime and the installer always match the GrindStone.exe that was built.
param([Parameter(Mandatory = $true)][string]$Path)

$ErrorActionPreference = 'Stop'
$bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).ProviderPath)
$machine = [BitConverter]::ToUInt16($bytes, [BitConverter]::ToInt32($bytes, 0x3C) + 4)
switch ($machine) {
    0x8664 { 'x64' }
    0xAA64 { 'arm64' }
    0x014C { 'x86' }
    default { throw ("{0} is for an unknown processor (0x{1:X4})." -f $Path, $machine) }
}
