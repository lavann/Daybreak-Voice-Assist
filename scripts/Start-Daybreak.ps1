#requires -Version 7.3
[CmdletBinding(DefaultParameterSetName='Run')]
param(
    [Parameter(Mandatory,ParameterSetName='Check')][switch]$Check,
    [Parameter(Mandatory,ParameterSetName='Prepare')][switch]$Prepare,
    [Parameter(Mandatory,ParameterSetName='Run')][ValidatePattern('\Atunnel_[a-zA-Z0-9_-]{1,100}\z')][string]$TunnelId,
    [Parameter(ParameterSetName='Run')][ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9-]{0,35}\z')][string]$Label='My-PC',
    [Parameter(ParameterSetName='Run')][switch]$Actions
)
$ErrorActionPreference='Stop'
$version='v0.0.23'
$zipHash='9a6916c05318ec1eca4caeb2b1706e6f888560476633784aa93b887519bc5e36'
$clientHash='c1a06b0ee0f6f5c50eef66069d97a1936188420717f20f9461e39d5f127932a4'
$client=Join-Path $PSScriptRoot 'tunnel-client.exe'
$server=Join-Path $PSScriptRoot 'Daybreak.Mcp.exe'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use PowerShell 7.3 or later on Windows x64.'}
if(!(Test-Path -LiteralPath $server -PathType Leaf)){throw 'Extract the complete Daybreak Windows ZIP first.'}
if(!(& "$env:ProgramFiles\dotnet\dotnet.exe" --list-runtimes | Select-String '^Microsoft.WindowsDesktop.App 10\.0\.\d+ ')){
    throw 'Install the .NET 10 Desktop Runtime for Windows x64.'
}
if(!(Test-Path -LiteralPath $client)){
    if($PSCmdlet.ParameterSetName -eq 'Check'){
        'Windows and runtime found. Run with -Prepare to download the tunnel client. No connection made.'
        return
    }
    $archive=Join-Path $PSScriptRoot ("client-"+[guid]::NewGuid().ToString('N')+'.zip')
    try {
        Write-Host "Downloading OpenAI tunnel-client $version from GitHub..."
        Invoke-WebRequest -Uri "https://github.com/openai/tunnel-client/releases/download/$version/tunnel-client-$version-windows-amd64.zip" -OutFile $archive
        if((Get-FileHash -LiteralPath $archive).Hash -ne $zipHash){throw 'Tunnel client archive checksum failed.'}
        $zip=[IO.Compression.ZipFile]::OpenRead($archive)
        try {
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('tunnel-client.exe'),$client,$false)
        } finally { $zip.Dispose() }
    } finally {
        if(Test-Path -LiteralPath $archive -PathType Leaf){Remove-Item -LiteralPath $archive}
    }
}
if((Get-FileHash -LiteralPath $client).Hash -ne $clientHash){throw 'Unexpected tunnel client. Use a fresh, private extraction folder.'}
if($PSCmdlet.ParameterSetName -ne 'Run'){ "Ready. Verified OpenAI client $version. No tunnel started."; return }
$principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){
    throw 'Run from a normal PowerShell window without elevation.'
}
$mode='--chatgpt-probe'
if($Actions){
    Write-Warning 'Control allows approved actions on this unlocked desktop. Anyone with raw tunnel access could issue a decision. Use only a private account and a dedicated tunnel that only you can access.'
    if((Read-Host 'Type PRIVATE after checking access and testing the card') -cne 'PRIVATE'){throw 'Control was not started.'}
    $mode='--chatgpt'
}
$start=[Diagnostics.ProcessStartInfo]::new($client)
$start.UseShellExecute=$false
$start.WorkingDirectory=$PSScriptRoot
# Only pass ordinary Windows settings. Ignore inherited client configuration and keys.
$start.Environment.Clear()
foreach($name in 'SystemRoot','WINDIR','SystemDrive','ProgramData','ProgramFiles','ProgramFiles(x86)','ProgramW6432','TEMP','TMP','USERPROFILE','LOCALAPPDATA','APPDATA','PATH','COMSPEC','PATHEXT','USERNAME','USERDOMAIN','HOMEPATH','HOMEDRIVE'){
    $value=[Environment]::GetEnvironmentVariable($name)
    if($value){$start.Environment[$name]=$value}
}
$start.Environment['CONTROL_PLANE_TUNNEL_ID']=$TunnelId
foreach($arg in 'run','--control-plane.base-url','https://api.openai.com',
    '--health.listen-addr','127.0.0.1:0','--admin-ui.enabled=false',
    '--mcp.command',"./Daybreak.Mcp.exe $mode --label $Label",
    '--mcp.stdio-send-initialized-notification','--mcp.stdio-failure-policy=exit'){
    $start.ArgumentList.Add($arg)
}
Write-Host "Starting $Label in $mode mode. Keep this console open. Press Ctrl+C to disconnect."
$key=Read-Host 'Restricted OpenAI tunnel runtime key (Read and Use only)' -AsSecureString
$process=$null
try {
    if(!$key.Length){throw 'A tunnel runtime key is required.'}
    $start.Environment['CONTROL_PLANE_API_KEY']=[Net.NetworkCredential]::new('', $key).Password
    $process=[Diagnostics.Process]::Start($start)
} finally {
    [void]$start.Environment.Remove('CONTROL_PLANE_API_KEY')
    $key.Dispose()
}
try {
    while(!$process.WaitForExit(400)){ Start-Sleep -Milliseconds 50 }
    if($process.ExitCode){throw "Tunnel stopped with exit code $($process.ExitCode). Check access and the tunnel ID."}
} finally {
    if(!$process.HasExited){$process.Kill($true);$process.WaitForExit()}
    $process.Dispose()
}
