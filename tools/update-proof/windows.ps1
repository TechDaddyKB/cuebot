# The Windows half of .github/workflows/update-proof.yml. Steps, in order; only ever on a runner:
#   -Build     the real build of 1.1.0 (from the newest release's code) and 1.1.1 for the proof (artifacts/proof/<version>), and a throwaway update key
#   -SelfSign  signs both with a code-signing certificate made for this run and trusted on this runner only; then -Variants
#   -Variants  the packages: both versions, a broken one, and those that must be refused
#   -Run       the proof
#   -Clean     removes the certificates, the update key and the packages
param([switch]$Build, [switch]$SelfSign, [switch]$Variants, [switch]$Run, [switch]$Clean, [switch]$Signed)
$ErrorActionPreference = "Stop"
if ($env:GITHUB_ACTIONS -ne "true") { throw "This changes the certificate stores: it only runs on a GitHub runner." }
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$proof = Join-Path $root "artifacts/proof"
$key = Join-Path $env:RUNNER_TEMP "update-proof.key"
$tools = Join-Path $env:RUNNER_TEMP "update-proof-tools"
$work = Join-Path $env:RUNNER_TEMP "update-proof-work"
$publisher = "CN=Cuebot Update Proof"
$other = "CN=Somebody Else"

function Invoke-Checked([scriptblock]$command) { & $command; if ($LASTEXITCODE -ne 0) { throw "$command ended with $LASTEXITCODE" } }

function Own([string]$folder) {
    # What build.yml signs.
    @(Get-ChildItem $folder -File | Where-Object { $_.Name -in 'Cuebot.exe', 'cuebot-update.exe' -or $_.Name -like 'Cuebot*.dll' })
}

function New-Publisher([string]$subject) {
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddDays(2)
    $file = Join-Path $env:RUNNER_TEMP "$($cert.Thumbprint).cer"
    Export-Certificate -Cert $cert -FilePath $file | Out-Null
    foreach ($store in 'Root', 'TrustedPublisher') { Import-Certificate -FilePath $file -CertStoreLocation "Cert:\LocalMachine\$store" | Out-Null }
    Remove-Item $file
    $cert
}

function Set-Publisher([string]$folder, $cert) {
    foreach ($file in (Own $folder)) {
        $signature = Set-AuthenticodeSignature -FilePath $file.FullName -Certificate $cert -HashAlgorithm SHA256
        if ($signature.Status -ne 'Valid') { throw "$($file.Name): $($signature.Status) $($signature.StatusMessage)" }
    }
}

function Pack([string]$folder, [string]$name) {
    $zip = Join-Path $proof $name
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path (Join-Path $folder "*") -DestinationPath $zip
}

if ($Build) {
    Invoke-Checked { dotnet build (Join-Path $root "tools/update-key") -c Release -o "$tools/update-key" }
    Invoke-Checked { dotnet build (Join-Path $root "tests/Cuebot.Update.Proof") -c Release -o "$tools/proof" }
    $env:CUEBOT_UPDATE_PROOF_KEY = (dotnet "$tools/update-key/update-key.dll" generate --out $key | Out-String).Trim()
    $env:CuebotUpdateProof = "true"
    $env:CUEBOT_HELPER_AOT = "require"
    New-Item -ItemType Directory -Force $proof | Out-Null
    # As released.sh does; "bash" may be another one here.
    $tag = git -C $root ls-remote --tags --refs origin 'v*' | ForEach-Object { ($_ -split 'refs/tags/')[1] } |
        Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | Sort-Object { [version]$_.Substring(1) } | Select-Object -Last 1
    if (-not $tag) { throw "There is no release to start from." }
    $released = Join-Path $env:RUNNER_TEMP "released"
    Invoke-Checked { git -C $root fetch --quiet --depth 1 origin "refs/tags/${tag}:refs/tags/$tag" }
    Invoke-Checked { git -C $root worktree add --detach $released "refs/tags/$tag" }
    Write-Host "The old version is built from $tag"
    foreach ($version in '1.1.0', '1.1.1') {
        $env:CuebotProofVersion = $version
        $from = if ($version -eq '1.1.0') { $released } else { $root }
        & (Join-Path $from "tools/publish.ps1") -Runtimes win-x64 -NoZip
        Move-Item (Join-Path $from "artifacts/publish/win-x64") (Join-Path $proof $version)
        $answer = (& (Join-Path $proof "$version/cuebot-update.exe") --version | Out-String).Trim()
        if ($answer -ne $version) { throw "cuebot-update.exe of $version says '$answer'" }
    }
    Copy-Item -Recurse (Join-Path $proof "1.1.1") (Join-Path $proof "unsigned")
}

if ($SelfSign) {
    $cert = New-Publisher $publisher
    foreach ($version in '1.1.0', '1.1.1') { Set-Publisher (Join-Path $proof $version) $cert }
}

if ($SelfSign -or $Variants) {
    Pack (Join-Path $proof "1.1.0") "old.zip"
    Pack (Join-Path $proof "1.1.1") "new.zip"
    # It cannot start: the runtime is missing. Cuebot's own files are as signed.
    $broken = Join-Path $proof "broken"
    Copy-Item -Recurse (Join-Path $proof "1.1.1") $broken
    Remove-Item (Join-Path $broken "coreclr.dll")
    Pack $broken "broken.zip"
    # Validly signed, by somebody else.
    $different = Join-Path $proof "different"
    Copy-Item -Recurse (Join-Path $proof "unsigned") $different
    Set-Publisher $different (New-Publisher $other)
    Pack $different "different.zip"
    # One library changed after it was signed.
    $tampered = Join-Path $proof "tampered"
    Copy-Item -Recurse (Join-Path $proof "1.1.1") $tampered
    $file = Join-Path $tampered "Cuebot.Core.dll"
    $bytes = [System.IO.File]::ReadAllBytes($file)
    $bytes[8192] = $bytes[8192] -bxor 1
    [System.IO.File]::WriteAllBytes($file, $bytes)
    if ((Get-AuthenticodeSignature $file).Status -ne 'HashMismatch') { throw "The tampered library still looks whole." }
    Pack $tampered "tampered.zip"
    Pack (Join-Path $proof "unsigned") "unsigned.zip"
}

if ($Run) {
    $arguments = @('--kind', 'zip', '--old', "$proof/old.zip", '--new', "$proof/new.zip", '--broken', "$proof/broken.zip", '--key', $key, '--work', $work,
        '--different', "$proof/different.zip", '--tampered', "$proof/tampered.zip", '--unsigned', "$proof/unsigned.zip",
        '--click', (Join-Path $PSScriptRoot "click.ps1"))
    if ($Signed) { $arguments += '--signed' }
    Invoke-Checked { & "$tools/proof/update-proof.exe" @arguments }
}

if ($Clean) {
    foreach ($subject in $publisher, $other) {
        foreach ($store in 'CurrentUser\My', 'LocalMachine\Root', 'LocalMachine\TrustedPublisher') {
            Get-ChildItem "Cert:\$store" | Where-Object Subject -eq $subject | Remove-Item
        }
    }
    if (Test-Path $key) { Remove-Item $key }
    if (Test-Path $proof) { Remove-Item -Recurse -Force $proof }
}
