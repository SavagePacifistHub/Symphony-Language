param([string]$OutDir = 'artifacts/release', [switch]$UseExistingHost)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
Push-Location $root
try {
    New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
    $OutDir = (Resolve-Path -LiteralPath $OutDir).Path
    $hostDir = "$root/artifacts/win-x64"
    if (-not $UseExistingHost) {
        dotnet publish src/Symphony/Symphony.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $hostDir
        if ($LASTEXITCODE -ne 0) { throw 'Windows host build failed.' }
    }
    $assets = Get-Content -LiteralPath "$root/src/Symphony/obj/project.assets.json" -Raw | ConvertFrom-Json
    $packageId = 'microsoft.netcore.app.runtime.win-x64'
    $dependency = @($assets.project.frameworks.PSObject.Properties.Value.downloadDependencies | Where-Object { $_.name -ieq $packageId })
    if ($dependency.Count -ne 1) { throw "Cannot identify the exact runtime pack in project.assets.json." }
    $version = ($dependency[0].version.Trim('[',']').Split(',')[0]).Trim()
    $runtimePack = $null
    foreach ($folder in $assets.packageFolders.PSObject.Properties.Name) {
        $candidate = Join-Path (Join-Path $folder $packageId) $version
        if (Test-Path -LiteralPath "$candidate/LICENSE.TXT" -PathType Leaf) { $runtimePack = $candidate; break }
    }
    if (-not $runtimePack) { throw "Missing runtime license for $packageId $version in restored package folders." }
    Write-Host "Runtime notices: $packageId $version ($runtimePack)"
    $payloadDir = "$root/artifacts/payload-win"
    New-Item -ItemType Directory -Path $payloadDir -Force | Out-Null
    Copy-Item -LiteralPath "$hostDir/symphony.exe","$root/LICENSE","$root/README.md" -Destination $payloadDir -Force
    Copy-Item -LiteralPath "$runtimePack/LICENSE.TXT" -Destination "$payloadDir/DOTNET-LICENSE.txt" -Force
    Copy-Item -LiteralPath "$runtimePack/THIRD-PARTY-NOTICES.TXT" -Destination "$payloadDir/DOTNET-THIRD-PARTY-NOTICES.txt" -Force
    $zip = "$OutDir/Symphony-0.1.53-windows-x64.zip"
    Compress-Archive -LiteralPath (Get-ChildItem -LiteralPath $payloadDir -File).FullName -DestinationPath $zip -Force
    $setupDir = "$root/artifacts/setup-win"
    dotnet publish installer/windows/Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true "-p:PayloadPath=$zip" -o $setupDir
    if ($LASTEXITCODE -ne 0) { throw 'Windows installer build failed.' }
    Copy-Item -LiteralPath "$setupDir/Symphony-0.1.53-windows-x64-setup.exe" -Destination $OutDir -Force
    Get-ChildItem -LiteralPath $OutDir -File | Select-Object Name,Length
} finally { Pop-Location }
