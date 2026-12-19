param([string]$Destination = (Join-Path $PSScriptRoot '..\src\Resources'))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Pinned official Win64 console build. SHA-256 also matches public package metadata.
$version = '2.5.1'
$assetName = "PresentMon-$version-x64.exe"
$sha = '9bec3083069f58f911e6a512f4806db51a27bd096103087bc1d05ef54c80a191'
$assetUrl = "https://github.com/GameTechDev/PresentMon/releases/download/v$version/$assetName"
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Get-Item -LiteralPath $Destination).FullName
$target = Join-Path $Destination $assetName
# Check the pinned version and asset URL against official release metadata.
$headers = @{'User-Agent'='FailControl-Build'; 'Accept'='application/vnd.github+json'}
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/GameTechDev/PresentMon/releases/tags/v$version" -Headers $headers -TimeoutSec 60
$assets = @($release.assets | Where-Object { $_.name -ceq $assetName })
if ($assets.Count -ne 1 -or $assets[0].browser_download_url -cne $assetUrl) {
    throw 'The expected official PresentMon release asset was not found.'
}
$asset = $assets[0]
if (($asset.PSObject.Properties.Name -contains 'digest') -and $asset.digest) {
    if ($asset.digest -ine "sha256:$sha") { throw 'Official release digest does not match the pinned SHA-256.' }
}
$valid = (Test-Path -LiteralPath $target -PathType Leaf) -and ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ieq $sha)
if (-not $valid) {
    $partial = Join-Path $Destination ("download-" + [Guid]::NewGuid().ToString('N') + ".tmp")
    try {
        Invoke-WebRequest -UseBasicParsing -Uri $assetUrl -OutFile $partial -TimeoutSec 120
        if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ine $sha) {
            throw 'PresentMon SHA-256 verification failed. Refusing to package this file.'
        }
        Move-Item -LiteralPath $partial -Destination $target -Force
    } finally {
        if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force }
    }
}
foreach ($name in @('LICENSE.txt','THIRD_PARTY.txt')) {
    $out = Join-Path $Destination ("PresentMon-" + $name)
    Invoke-WebRequest -UseBasicParsing -Uri "https://raw.githubusercontent.com/GameTechDev/PresentMon/v$version/$name" -OutFile $out -TimeoutSec 60
    if ((Get-Item -LiteralPath $out).Length -lt 100) { throw "Missing or invalid license resource: $name" }
}
Write-Host "Verified and staged the official PresentMon console v$version for embedding."
