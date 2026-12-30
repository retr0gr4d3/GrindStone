param(
    [string]$RootDir
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($RootDir)) {
    $RootDir = Split-Path -Parent $PSScriptRoot
}

$RootDir = [System.IO.Path]::GetFullPath($RootDir)

$AppBin = Join-Path $RootDir "Skua.App.Avalonia\bin\Release\net10.0-windows"
$ManagerBin = Join-Path $RootDir "Skua.Manager.Avalonia\bin\Release\net10.0"
$CoreDir = Join-Path $RootDir "Skua.Core"
$SkillsDir = Join-Path $CoreDir "Skills"
$FFDecDir = Join-Path $RootDir "FFDec"
$SwfSource = Join-Path $RootDir "Skua.AS3\skua\bin\skua.swf"
$As3BuildScript = Join-Path $RootDir "Skua.AS3\compile-as3.ps1"

if (-not (Test-Path -LiteralPath $As3BuildScript -PathType Leaf)) {
    throw "The AS3 compiler script is missing: $As3BuildScript"
}

$FlexSetupScript = Join-Path $RootDir "Skua.AS3\Setup-Flex.ps1"
if (-not (Test-Path -LiteralPath $FlexSetupScript -PathType Leaf)) {
    throw "The Apache Flex setup script is missing: $FlexSetupScript"
}

Write-Host "Preparing Apache Flex SDK for the ActionScript build..." -ForegroundColor Cyan
& $FlexSetupScript

# Compile once during packaging. BuildProject.bat deliberately delegates AS3 work here
# so the packaged client always contains the output from the current ActionScript sources.
$SwfDirectory = Split-Path -Parent $SwfSource
$SwfBuildTemp = Join-Path $SwfDirectory "skua.build-$PID-$([guid]::NewGuid().ToString('N')).tmp.swf"

try {
    Write-Host "Compiling ActionScript sources into a temporary SWF..." -ForegroundColor Cyan
    & $As3BuildScript -OutputPath $SwfBuildTemp

    if (-not (Test-Path -LiteralPath $SwfBuildTemp -PathType Leaf)) {
        throw "The AS3 compiler completed without producing the expected SWF: $SwfBuildTemp"
    }

    # Replace the previous SWF only after compilation succeeds.
    Move-Item -LiteralPath $SwfBuildTemp -Destination $SwfSource -Force
}
finally {
    if (Test-Path -LiteralPath $SwfBuildTemp -PathType Leaf) {
        Remove-Item -LiteralPath $SwfBuildTemp -Force
    }
}

if (-not (Test-Path -LiteralPath $SwfSource -PathType Leaf)) {
    throw "The compiled ActionScript client is missing: $SwfSource"
}

$SwfStream = [System.IO.File]::OpenRead($SwfSource)
try {
    $SwfHeader = New-Object byte[] 3
    [void]$SwfStream.Read($SwfHeader, 0, $SwfHeader.Length)
}
finally {
    $SwfStream.Dispose()
}

$SwfSignature = [System.Text.Encoding]::ASCII.GetString($SwfHeader)
if ($SwfSignature -notin @('FWS', 'CWS', 'ZWS')) {
    throw "The compiled ActionScript client is not a valid SWF (signature: $SwfSignature): $SwfSource"
}

Write-Host "Using freshly compiled ActionScript client: $SwfSource" -ForegroundColor Green

if (-not (Test-Path -LiteralPath $AppBin -PathType Container)) {
    throw "The application build output is missing. Build Skua.sln before packaging: $AppBin"
}

Copy-Item -LiteralPath $SwfSource -Destination (Join-Path $AppBin "skua.swf") -Force

$GetArchitecture = Join-Path $PSScriptRoot "Get-ExeArchitecture.ps1"
$Architecture = & $GetArchitecture -Path (Join-Path $AppBin "GrindStone.exe")
Write-Host "Packaging GrindStone for Windows $Architecture" -ForegroundColor Cyan

$LegacyAnyCPU = Join-Path $RootDir "Build\AnyCPU"
if (Test-Path $LegacyAnyCPU) {
    Remove-Item $LegacyAnyCPU -Recurse -Force -ErrorAction SilentlyContinue
}

$Targets = @(
    (Join-Path $RootDir "Build")
)

# Stage a private Java 21 runtime beside FFDec so end users never need a system Java installation.
if (-not (Test-Path (Join-Path $FFDecDir "ffdec.jar"))) {
    throw "The bundled FFDec JAR is missing: $(Join-Path $FFDecDir 'ffdec.jar')"
}

$BundledJavaRuntime = Join-Path $RootDir "Build\FFDec\Runtime"
$BundledJavaExecutable = Join-Path $BundledJavaRuntime "bin\java.exe"
# Always x64: FFDec hangs on the ARM64 Java, and ARM PCs run the x64 one.
if ((Test-Path -LiteralPath $BundledJavaExecutable -PathType Leaf) -and (& $GetArchitecture -Path $BundledJavaExecutable) -ne "x64") {
    Write-Host "Replacing the bundled Java runtime, which is not the x64 one."
    Remove-Item -LiteralPath $BundledJavaRuntime -Recurse -Force
}
if (-not (Test-Path -LiteralPath $BundledJavaExecutable -PathType Leaf)) {
    $RuntimeBuilder = Join-Path $PSScriptRoot "Build-FFDecRuntime.ps1"
    if (-not (Test-Path -LiteralPath $RuntimeBuilder -PathType Leaf)) {
        throw "The FFDec runtime setup script is missing: $RuntimeBuilder"
    }

    & $RuntimeBuilder -DestinationDirectory $BundledJavaRuntime -Architecture x64
    if (-not (Test-Path -LiteralPath $BundledJavaExecutable -PathType Leaf)) {
        throw "The portable Java runtime was not staged successfully: $BundledJavaExecutable"
    }
}

foreach ($Target in $Targets) {
    if (-not (Test-Path $Target)) {
        New-Item -ItemType Directory -Path $Target -Force | Out-Null
    }

    $AssembliesDir = Join-Path $Target "Assemblies"
    $TargetSkillsDir = Join-Path $AssembliesDir "Skills"
    $TargetFFDecDir = Join-Path $Target "FFDec"
    $PluginsDir = Join-Path $Target "plugins"

    New-Item -ItemType Directory -Path $AssembliesDir -Force | Out-Null
    New-Item -ItemType Directory -Path $TargetSkillsDir -Force | Out-Null
    New-Item -ItemType Directory -Path $TargetFFDecDir -Force | Out-Null
    New-Item -ItemType Directory -Path $PluginsDir -Force | Out-Null

    # 1. Copy Root Files from AppBin
    $RootAppFiles = @(
        "GrindStone.exe", "GrindStone.dll", "GrindStone.runtimeconfig.json", "GrindStone.deps.json",
        "QuestData.json", "AdvancedSkills.json"
    )
    foreach ($file in $RootAppFiles) {
        $src = Join-Path $AppBin $file
        if (Test-Path $src) {
            try {
                Copy-Item $src (Join-Path $Target $file) -Force -ErrorAction Stop
            } catch {
                Write-Warning "File in use, skipped copying $file to $Target"
            }
        }
    }

    # 1b. Copy the scripts that Omniscope's generators need, without files left over from an earlier build.
    $TargetScriptsDir = Join-Path $Target "Scripts"
    if (Test-Path -LiteralPath $TargetScriptsDir) {
        Remove-Item -LiteralPath $TargetScriptsDir -Recurse -Force
    }
    Copy-Item -LiteralPath (Join-Path $AppBin "Scripts") -Destination $TargetScriptsDir -Recurse -Force

    # 2. Copy Root Files from ManagerBin
    $RootManagerFiles = @("GrindStone.Manager.exe", "GrindStone.Manager.dll", "GrindStone.Manager.runtimeconfig.json", "Velopack.dll")
    foreach ($file in $RootManagerFiles) {
        $src = Join-Path $ManagerBin $file
        if (Test-Path $src) {
            try {
                Copy-Item $src (Join-Path $Target $file) -Force -ErrorAction Stop
            } catch {
                Write-Warning "File in use, skipped copying $file to $Target"
            }
        }
    }

    # 3. Copy the freshly compiled ActionScript client.
    Copy-Item -LiteralPath $SwfSource -Destination (Join-Path $Target "skua.swf") -Force

    # 4. Copy all DLLs and XMLs into Assemblies (excluding root DLLs)
    $ExcludedDlls = @("GrindStone.dll", "GrindStone.Manager.dll", "Skua.dll", "Skua.Manager.dll")
    $ManagerDlls = Get-ChildItem -Path $ManagerBin -Filter "*.dll" -File
    foreach ($dll in $ManagerDlls) {
        if ($ExcludedDlls -notcontains $dll.Name) {
            Copy-Item $dll.FullName (Join-Path $AssembliesDir $dll.Name) -Force
        }
    }

    $AppDlls = Get-ChildItem -Path $AppBin -Filter "*.dll" -File
    foreach ($dll in $AppDlls) {
        if ($ExcludedDlls -notcontains $dll.Name) {
            Copy-Item $dll.FullName (Join-Path $AssembliesDir $dll.Name) -Force
        }
    }

    $XmlDocs = Get-ChildItem -Path $AppBin -Filter "*.xml" -File
    foreach ($xml in $XmlDocs) {
        Copy-Item $xml.FullName (Join-Path $AssembliesDir $xml.Name) -Force
    }

    # 5. Copy the Windows runtimes for this processor and for 32-bit clients to Assemblies (skip Mac and Linux)
    $RuntimesSrc = Join-Path $AppBin "runtimes"
    if (Test-Path $RuntimesSrc) {
        $TargetRuntimes = Join-Path $AssembliesDir "runtimes"
        if (Test-Path $TargetRuntimes) {
            Remove-Item $TargetRuntimes -Recurse -Force -ErrorAction SilentlyContinue
        }
        New-Item -ItemType Directory -Path $TargetRuntimes -Force | Out-Null

        $AllowedRuntimes = @("win-$Architecture", "win-x86")
        foreach ($runtime in $AllowedRuntimes) {
            $src = Join-Path $RuntimesSrc $runtime
            if (Test-Path $src) {
                Copy-Item $src (Join-Path $TargetRuntimes $runtime) -Recurse -Force
            }
        }
    }

    # 6. Copy Skills to Assemblies\Skills
    if (Test-Path $SkillsDir) {
        Get-ChildItem -Path $SkillsDir -Filter "*.cs" -File | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $TargetSkillsDir $_.Name) -Force
        }
    }

    # 7. Copy FFDec and its private Java runtime.
    if (Test-Path $FFDecDir) {
        Copy-Item (Join-Path $FFDecDir "*") $TargetFFDecDir -Recurse -Force
    }

    # 7b. Copy the game player (built from Mugetsu\ by the Skua.App.Avalonia build)
    $PlayerSourceDir = Join-Path $AppBin "player"
    if (Test-Path $PlayerSourceDir) {
        $TargetPlayerDir = Join-Path $Target "player"
        New-Item -ItemType Directory -Path $TargetPlayerDir -Force | Out-Null
        Copy-Item (Join-Path $PlayerSourceDir "*") $TargetPlayerDir -Recurse -Force
    } else {
        throw "The game player is missing from $PlayerSourceDir; the build should have put it there."
    }

    # The x86-64-v2 player for CPUs without AVX2 (only when it was built, see SkuaPlayerAvx)
    $AvxPlayerSourceDir = Join-Path $AppBin "player-x86-64-v2"
    if (Test-Path $AvxPlayerSourceDir) {
        $TargetAvxPlayerDir = Join-Path $Target "player-x86-64-v2"
        New-Item -ItemType Directory -Path $TargetAvxPlayerDir -Force | Out-Null
        Copy-Item (Join-Path $AvxPlayerSourceDir "*") $TargetAvxPlayerDir -Recurse -Force
    }

    $TargetJavaRuntime = Join-Path $TargetFFDecDir "Runtime"
    $TargetJavaExecutable = Join-Path $TargetJavaRuntime "bin\java.exe"
    if (-not (Test-Path -LiteralPath $TargetJavaExecutable -PathType Leaf)) {
        New-Item -ItemType Directory -Path $TargetJavaRuntime -Force | Out-Null
        Get-ChildItem -LiteralPath $BundledJavaRuntime -Force |
            Copy-Item -Destination $TargetJavaRuntime -Recurse -Force
    }

    if (-not (Test-Path -LiteralPath $TargetJavaExecutable -PathType Leaf)) {
        throw "The packaged FFDec Java runtime is missing: $TargetJavaExecutable"
    }

    # 8. Copy Plugins
    $PluginSourceDir = Join-Path $RootDir "Skua.Plugin.DailyTracker\bin\Release\net10.0"
    if (Test-Path $PluginSourceDir) {
        Get-ChildItem -Path $PluginSourceDir -Filter "Skua.Plugin.*.dll" -File | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $PluginsDir $_.Name) -Force
        }
    }
    $ButlerSourceDir = Join-Path $RootDir "Skua.Plugin.ButlerV5\bin\Release\net10.0"
    if (Test-Path $ButlerSourceDir) {
        $butlerDll = Join-Path $ButlerSourceDir "ButlerV5.dll"
        if (Test-Path $butlerDll) {
            Copy-Item $butlerDll (Join-Path $PluginsDir "ButlerV5.dll") -Force
        }
    }
    $CosmeticsSourceDir = Join-Path $RootDir "Skua.Plugin.Cosmetics\bin\Release\net10.0"
    if (Test-Path $CosmeticsSourceDir) {
        $cosmeticsDll = Join-Path $CosmeticsSourceDir "Skua.Plugin.Cosmetics.dll"
        if (Test-Path $cosmeticsDll) {
            Copy-Item $cosmeticsDll (Join-Path $PluginsDir "Skua.Plugin.Cosmetics.dll") -Force
        }
    }

    # 9. Ensure OMNISCOPE is built and copy the staged DLL into the client package.
    $OmniscopeDll = Join-Path $RootDir "Build\plugins\Skua.Plugin.Omniscope.dll"
    if (-not (Test-Path $OmniscopeDll)) {
        $OmniscopeProject = Join-Path $RootDir "Skua.Plugin.Omniscope\Skua.Plugin.Omniscope.csproj"
        Write-Host "OMNISCOPE output is missing. Building the plugin before packaging..."
        & dotnet build $OmniscopeProject --configuration Release --verbosity minimal
        if ($LASTEXITCODE -ne 0) {
            throw "OMNISCOPE build failed with exit code $LASTEXITCODE."
        }
    }

    if (-not (Test-Path $OmniscopeDll)) {
        throw "OMNISCOPE build completed without staging the expected DLL: $OmniscopeDll"
    }

    $OmniscopeTargetDll = Join-Path $PluginsDir "Skua.Plugin.Omniscope.dll"
    if ([System.IO.Path]::GetFullPath($OmniscopeDll) -ne [System.IO.Path]::GetFullPath($OmniscopeTargetDll)) {
        Copy-Item $OmniscopeDll $OmniscopeTargetDll -Force
    }

    # 10. Clean up stray files from target root
    $AllowedRootFiles = @(
        "GrindStone.exe", "GrindStone.dll", "GrindStone.runtimeconfig.json", "GrindStone.deps.json",
        "GrindStone.Manager.exe", "GrindStone.Manager.dll", "GrindStone.Manager.runtimeconfig.json", "GrindStone.Manager.deps.json",
        "Velopack.dll", "skua.swf", "AdvancedSkills.json", "QuestData.json"
    )

    Get-ChildItem -Path $Target -File | Where-Object {
        $AllowedRootFiles -notcontains $_.Name
    } | ForEach-Object {
        Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue
    }

    # Clean culture directories and extra runtimes from target root
    $CultureDirs = @("cs", "de", "es", "fr", "it", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-Hans", "zh-Hant", "runtimes")
    foreach ($cd in $CultureDirs) {
        $rootCd = Join-Path $Target $cd
        if (Test-Path $rootCd) { Remove-Item $rootCd -Recurse -Force -ErrorAction SilentlyContinue }
    }

    # Clean culture directories from Assemblies
    foreach ($cd in $CultureDirs) {
        if ($cd -ne "runtimes") {
            $asmCd = Join-Path $AssembliesDir $cd
            if (Test-Path $asmCd) { Remove-Item $asmCd -Recurse -Force -ErrorAction SilentlyContinue }
        }
    }
}

Write-Host "Packaging complete for Build."
