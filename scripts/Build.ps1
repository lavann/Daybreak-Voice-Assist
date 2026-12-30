#requires -Version 7.3
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Push-Location (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
try {
    $version=([xml](Get-Content -LiteralPath src/Daybreak.VoiceAssist.csproj -Raw)).Project.PropertyGroup.Version
    if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid version'}
    $framework=if([int]((dotnet --version).Split('.')[0]) -ge 10){'net10.0-windows'}else{'net9.0-windows'}
    dotnet build tests/VoiceChecks.csproj -c Release -warnaserror --nologo
    dotnet "tests/bin/Release/$framework/VoiceChecks.dll"
    $assets=(New-Item -ItemType Directory -Force "artifacts/v$version").FullName
    $bundle=(New-Item -ItemType Directory -Path ("artifacts/bundle-"+[guid]::NewGuid().ToString('N'))).FullName
    $name="Daybreak-MCP-v$version-win-x64"
    $win="$assets/$name.exe"
    $zip="$assets/$name.zip"
    if(Get-ChildItem -LiteralPath $assets){throw "Move the previous artifacts from $assets before building."}
    dotnet publish src/Daybreak.VoiceAssist.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -warnaserror --nologo -o $bundle
    Copy-Item -LiteralPath "$bundle/Daybreak.Mcp.exe" -Destination $win
    Copy-Item -LiteralPath LICENSE,NOTICE.md,SETUP.md,TABLET-CHECK.md,scripts/Register-Daybreak.ps1,scripts/Start-Daybreak.ps1 -Destination $bundle
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle,$zip)
    @($win,$zip)|ForEach-Object { (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()+"  "+[IO.Path]::GetFileName($_) }|Set-Content -Encoding ascii -LiteralPath "$assets/SHA256SUMS.txt"
    "Release: $assets"
} finally { Pop-Location }
