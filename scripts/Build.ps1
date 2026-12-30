#requires -Version 7.3
[CmdletBinding()]
param([switch]$Speech)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$repo=(Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repo
try {
    $version=([xml](Get-Content -LiteralPath src/Daybreak.VoiceAssist.csproj -Raw)).Project.PropertyGroup.Version
    $plugin=(Get-Content -LiteralPath plugins/daybreak-voice/plugin.json -Raw|ConvertFrom-Json)
    if($plugin.version -ne $version -or $version -notmatch '^\d+\.\d+\.\d+$'){throw 'Version mismatch'}
    $sdk=[int]((dotnet --version).Split('.')[0])
    $framework=if($sdk -ge 10){'net10.0-windows'}else{'net9.0-windows'}
    dotnet build tests/VoiceChecks.csproj -c Release -warnaserror --nologo
    dotnet "tests/bin/Release/$framework/VoiceChecks.dll"
    if($Speech){dotnet "tests/bin/Release/$framework/VoiceChecks.dll" --speech}
    $out=Join-Path $repo "artifacts/v$version"
    $stage=(New-Item -ItemType Directory -Path (Join-Path $repo ("artifacts/stage-"+[guid]::NewGuid().ToString('N')))).FullName
    $assets=(New-Item -ItemType Directory -Force -Path $out).FullName
    $name="Daybreak-Voice-Assist-v$version-win-x64"
    $win="$assets/$name.exe"
    $zip="$assets/$name.zip"
    $checksum="$assets/SHA256SUMS.txt"
    if((Test-Path $win) -or (Test-Path $zip) -or (Test-Path $checksum)){
        throw "An existing release is in $assets. Move it aside before rebuilding."
    }
    $published="$stage/publish"
    dotnet publish src/Daybreak.VoiceAssist.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -warnaserror --nologo -o $published
    $exe="$published/Daybreak.VoiceAssist.exe"
    $bundle="$stage/bundle"
    $manifest="$bundle/.agents/plugins"
    $component="$bundle/plugins/daybreak-voice"
    New-Item -ItemType Directory -Path $manifest,"$component/bin" |Out-Null
    Copy-Item -LiteralPath $exe -Destination $win
    Copy-Item -LiteralPath $exe -Destination $bundle
    Copy-Item -LiteralPath $exe -Destination "$component/bin"
    Copy-Item -LiteralPath .agents/plugins/marketplace.json -Destination $manifest
    Copy-Item -LiteralPath plugins/daybreak-voice/plugin.json,plugins/daybreak-voice/mcp.json -Destination $component
    Copy-Item -LiteralPath plugins/daybreak-voice/skills -Destination $component -Recurse
    Copy-Item -LiteralPath LICENSE,NOTICE.md,SETUP.md -Destination $bundle
    Copy-Item -LiteralPath panel/Voice-Remote.html -Destination $bundle
    $pkgFolder=(Get-Content -LiteralPath src/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable).packageFolders.Keys
    $notices=$pkgFolder | ForEach-Object {Join-Path $_ 'system.speech/10.0.12/THIRD-PARTY-NOTICES.TXT'} | Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
    if(!$notices){throw 'Missing System.Speech third-party notices'}
    Copy-Item -LiteralPath $notices -Destination $bundle
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle,$zip)
    @($win,$zip)|ForEach-Object { (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()+"  "+[IO.Path]::GetFileName($_) }|Set-Content -Encoding ascii -LiteralPath $checksum
    "Bundle: $bundle"
    "Release: $assets"
} finally { Pop-Location }
