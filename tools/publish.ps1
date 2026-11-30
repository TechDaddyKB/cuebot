# Publishes self-contained Cuebot builds.
#   ./tools/publish.ps1                 -> win-x64 and linux-x64
#   ./tools/publish.ps1 -Runtimes win-x64
#   ./tools/publish.ps1 -Runtimes win-x64 -NoZip   (publish only; CI signs the files, then zips with -ZipOnly)
#   ./tools/publish.ps1 -Runtimes win-x64 -ZipOnly
param(
    [string[]]$Runtimes = @("win-x64", "linux-x64"),
    [string]$Configuration = "Release",
    [switch]$NoZip,
    [switch]$ZipOnly
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $root "artifacts"

# The update helper (cuebot-update, src/Cuebot.Update): Native AOT when this machine can build it for the runtime (on
# Windows that needs the C++ build tools; it cannot be built for another operating system), otherwise a trimmed
# self-contained single file. CUEBOT_HELPER_AOT: auto (default), require (no fallback, for CI) or off.
function Publish-Helper([string]$rid, [string]$folder) {
    $mode = if ($env:CUEBOT_HELPER_AOT) { $env:CUEBOT_HELPER_AOT } else { "auto" }
    $project = Join-Path $root "src/Cuebot.Update/Cuebot.Update.csproj"
    $built = Join-Path $artifacts "helper/$rid"
    if (Test-Path $built) { Remove-Item -Recurse -Force $built }
    $ok = $false
    if ($mode -ne "off") {
        dotnet publish $project -c $Configuration -r $rid -o $built -p:DebugType=none -p:CuebotHelperAot=true
        $ok = $LASTEXITCODE -eq 0
        if (-not $ok -and $mode -eq "require") { throw "Native AOT failed for $rid" }
    }
    if (-not $ok) {
        Write-Warning "cuebot-update for $rid is built without Native AOT (single file instead)"
        if (Test-Path $built) { Remove-Item -Recurse -Force $built }
        dotnet publish $project -c $Configuration -r $rid -o $built -p:DebugType=none -p:CuebotHelperAot=false
        if ($LASTEXITCODE -ne 0) { throw "publishing the update helper failed for $rid" }
    }
    $name = if ($rid -like "win-*") { "cuebot-update.exe" } else { "cuebot-update" }
    Copy-Item (Join-Path $built $name) $folder
}

foreach ($rid in $Runtimes) {
    $out = Join-Path $artifacts "publish/$rid"
    if (-not $ZipOnly) {
        if (Test-Path $out) { Remove-Item -Recurse -Force $out }
        dotnet publish (Join-Path $root "src/Cuebot.App/Cuebot.App.csproj") `
            -c $Configuration -r $rid --self-contained true -o $out -p:DebugType=none
        if ($LASTEXITCODE -ne 0) { throw "publish failed for $rid" }
        Publish-Helper $rid $out
        # Every file of the package, so that an update knows what is Cuebot's (tools/write-file-list.sh).
        $list = Join-Path $out "cuebot-files.txt"
        Set-Content -Path $list -Value "" -NoNewline
        $base = (Resolve-Path $out).Path
        $files = Get-ChildItem -Path $out -Recurse -File | ForEach-Object { $_.FullName.Substring($base.Length + 1).Replace('\', '/') } | Sort-Object
        [System.IO.File]::WriteAllLines($list, [string[]]$files)
    }

    if ($rid -like "win-*") {
        if ($NoZip) { Write-Host "Windows build: $out (not zipped)"; continue }
        $zip = Join-Path $artifacts "Cuebot-$rid.zip"
        if (Test-Path $zip) { Remove-Item $zip }
        Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip
        Write-Host "Windows package: $zip"
    } else {
        Write-Host "Linux build: $out (run packaging/linux/build-appimage.sh on Linux to make the AppImage)"
    }
}
