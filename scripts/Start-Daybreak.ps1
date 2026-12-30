#requires -Version 7.3
[CmdletBinding(DefaultParameterSetName='Run')]
param(
    [Parameter(Mandatory,ParameterSetName='Check')][switch]$Check,
    [Parameter(Mandatory,ParameterSetName='Prepare')][switch]$Prepare,
    [Parameter(Mandatory,ParameterSetName='Run')][ValidatePattern('\Atunnel_[a-zA-Z0-9_-]{1,100}\z')][string]$TunnelId,
    [Parameter(ParameterSetName='Run')][ValidatePattern('\A[A-Za-z0-9][A-Za-z0-9-]{0,35}\z')][string]$Label='My-PC',
    [Parameter(ParameterSetName='Run')][switch]$SaveProfile,
    [Parameter(Mandatory,ParameterSetName='Resume')][switch]$Resume,
    [Parameter(Mandatory,ParameterSetName='Status')][switch]$Status,
    [Parameter(Mandatory,ParameterSetName='Startup')][switch]$EnableStartup,
    [Parameter(Mandatory,ParameterSetName='Disable')][switch]$DisableStartup,
    [Parameter(Mandatory,ParameterSetName='Forget')][switch]$Forget,
    [Parameter(ParameterSetName='Resume')][Parameter(ParameterSetName='Run')][switch]$Actions,
    [Parameter(ParameterSetName='Resume')][Parameter(ParameterSetName='Run')][switch]$Vision,
    [Parameter(ParameterSetName='Resume')][Parameter(ParameterSetName='Run')][switch]$InputControl
)
$ErrorActionPreference='Stop'
if($InputControl -and !$Vision){throw 'Input control requires -Actions -Vision and individual reviews.'}
if($Vision -and !$Actions){throw 'Vision requires -Actions and individual reviews. Probe mode never captures images.'}
$version='v0.0.23'
$zipHash='9a6916c05318ec1eca4caeb2b1706e6f888560476633784aa93b887519bc5e36'
$clientHash='c1a06b0ee0f6f5c50eef66069d97a1936188420717f20f9461e39d5f127932a4'
$client=Join-Path $PSScriptRoot 'tunnel-client.exe'
$server=Join-Path $PSScriptRoot 'Daybreak.Mcp.exe'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use PowerShell 7.3 or later on Windows x64.'}
$state=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Harten\VoiceAssist'
$settings=Join-Path $state 'host.json'
$live=Join-Path $state 'session.json'
$shortcut=Join-Path ([Environment]::GetFolderPath('Startup')) 'Daybreak Voice Assist (probe).lnk'
$command=$PSCmdlet.ParameterSetName
$startupName='Daybreak Voice Assist - connection check only'
function Get-ActiveSession {
    if(!(Test-Path -LiteralPath $live -PathType Leaf)){return}
    $session=Get-Content -Raw -LiteralPath $live | ConvertFrom-Json
    $task=Get-Process -Id ([int]$session.process) -ErrorAction SilentlyContinue
    if($task -and $task.ProcessName -eq 'tunnel-client' -and $task.StartTime.ToFileTimeUtc().ToString() -eq $session.started){return $session}
}
function Get-TunnelHealth([string]$Path){
    # The client writes the OS-assigned loopback address. Never follow redirects.
    try {
        $url=[IO.File]::ReadAllText($Path).Trim().TrimEnd('/')
        if($url -cnotmatch '\Ahttp://127\.0\.0\.1:[0-9]{1,5}\z'){return 'Waiting for local client'}
        $response=Invoke-WebRequest -Uri "$url/readyz" -NoProxy -MaximumRedirection 0 -TimeoutSec 2 -SkipHttpErrorCheck
        if($response.StatusCode -eq 200){return 'Client ready. Check daybreak_status in ChatGPT.'}
        return 'Client is not ready. Check network, tunnel ID and permissions.'
    } catch {return 'Waiting for local client'}
}
if($command -eq 'Status'){
    $session=Get-ActiveSession
    [pscustomobject]@{
        SavedProfile=(Test-Path -LiteralPath $settings)
        ProbeAtSignIn=(Test-Path -LiteralPath $shortcut)
        HostLabel=$session.label
        Mode=if($session){$session.mode}else{'stopped'}
        Connection=if($session){Get-TunnelHealth (Join-Path $state ("health-"+[int]$session.launcher+".url"))}else{'No active VA launcher'}
    }
    return
}
if($command -in 'Disable','Forget'){
    if($command -eq 'Forget' -and (Get-ActiveSession)){throw 'Disconnect with Ctrl+C before forgetting the profile.'}
    if(Test-Path -LiteralPath $shortcut){
        $link=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
        if($link.Description -ne $startupName){throw 'An unrelated startup link has this name.'}
        Remove-Item -LiteralPath $shortcut
    }
    if($command -eq 'Forget' -and (Test-Path -LiteralPath $settings)){Remove-Item -LiteralPath $settings}
    if($command -eq 'Forget'){'Removed saved profile and startup. Revoke the dedicated key in Platform settings.'}
    else {'Startup disabled. Any current connection continues until Ctrl+C.'}
    return
}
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
if($command -in 'Check','Prepare'){ "Ready. Verified OpenAI client $version. No tunnel started."; return }
$principal=[Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)){
    throw 'Run from a normal PowerShell window without elevation.'
}
if($command -in 'Resume','Startup'){
    if(!(Test-Path -LiteralPath $settings -PathType Leaf)){throw 'First use -TunnelId with -SaveProfile.'}
    $config=Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json
    $TunnelId=[string]$config.tunnel
    $Label=[string]$config.label
    if($TunnelId -cnotmatch '\Atunnel_[a-zA-Z0-9_-]{1,100}\z' -or $Label -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9-]{0,35}\z'){
        throw 'Invalid saved settings. Forget this profile and save it again.'
    }
    if($command -eq 'Startup'){
        if(Test-Path -LiteralPath $shortcut){throw 'Startup link exists. Disable it first to change the path.'}
        $link=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
        $link.TargetPath=Join-Path $PSHOME 'pwsh.exe'
        $link.Arguments='-NoProfile -File "'+$PSCommandPath+'" -Resume'
        $link.WorkingDirectory=$PSScriptRoot
        $link.Description=$startupName
        $link.Save()
        'At Windows sign-in VA will start visibly in probe mode only. Use -DisableStartup to undo.'
        return
    }
}
if(Get-ActiveSession){throw 'VA is already running. Stop it with Ctrl+C before changing modes.'}
if($SaveProfile -and (Test-Path -LiteralPath $settings)){throw 'Use -Forget before saving a different profile.'}
$null=New-Item -ItemType Directory -Path $state -Force
$healthFile=Join-Path $state "health-$PID.url"
$mode='--chatgpt-probe'
if($Actions){
    Write-Warning 'Control allows approved actions on this unlocked desktop. Anyone with raw tunnel access could issue a decision. Use only a private account and a dedicated tunnel that only you can access.'
    if($Vision){Write-Warning 'Vision permits one reviewed active window image at a time. It can include private content and will reach the connected chat.'}
    if($InputControl){Write-Warning 'Input control moves the real pointer and sends reviewed actions to the foreground app. Keep hands off the PC during a gesture. Never share this connection.'}
    if((Read-Host 'Type PRIVATE after checking access and testing the card') -cne 'PRIVATE'){throw 'Control was not started.'}
    $mode='--chatgpt'
    if($Vision){$mode+=' --vision'}
    if($InputControl){$mode+=' --input'}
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
    '--health.listen-addr','127.0.0.1:0','--health.url-file',$healthFile,
    '--admin-ui.enabled=false','--log.format','struct-text','--log.level','warn',
    '--mcp.command',"./Daybreak.Mcp.exe $mode --label $Label",
    '--mcp.stdio-send-initialized-notification','--mcp.stdio-failure-policy=restart'){
    $start.ArgumentList.Add($arg)
}
if($command -eq 'Resume'){
    $key=ConvertTo-SecureString -String $config.protectedKey
} else {
    if($SaveProfile){Write-Host 'Saving the restricted key with Windows user protection. Other software running as you can also decrypt it.'}
    $key=Read-Host 'Restricted OpenAI tunnel runtime key (Read and Use only)' -AsSecureString
}
$process=$null
$guard=$null
try {
    if(!$key.Length){throw 'A tunnel runtime key is required.'}
    $guard=[IO.File]::Open((Join-Path $state 'host.lock'),'OpenOrCreate','ReadWrite','None')
    if($SaveProfile){
        $data=@{label=$Label;tunnel=$TunnelId;protectedKey=ConvertFrom-SecureString $key} | ConvertTo-Json
        $file=[IO.File]::Open($settings,'CreateNew','Write','None')
        try { $file.Write([Text.Encoding]::UTF8.GetBytes($data)) } finally { $file.Dispose() }
    }
    Write-Host "Starting $Label in $mode mode. Keep this console open. Press Ctrl+C to disconnect."
    try {
        $start.Environment['CONTROL_PLANE_API_KEY']=[Net.NetworkCredential]::new('', $key).Password
        $process=[Diagnostics.Process]::Start($start)
    } finally {
        [void]$start.Environment.Remove('CONTROL_PLANE_API_KEY')
        $key.Dispose()
    }
    @{process=$process.Id;started=$process.StartTime.ToFileTimeUtc().ToString();launcher=$PID;mode=$mode;label=$Label} |
        ConvertTo-Json | Set-Content -LiteralPath $live -Encoding utf8
    $last=''
    $nextCheck=[datetime]::MinValue
    while(!$process.WaitForExit(400)){
        if([datetime]::UtcNow -ge $nextCheck){
            $current=Get-TunnelHealth $healthFile
            if($last -ne $current){Write-Host $current;$last=$current}
            $nextCheck=[datetime]::UtcNow.AddSeconds(10)
        }
        Start-Sleep -Milliseconds 50
    }
    if($process.ExitCode){throw "Tunnel stopped with exit code $($process.ExitCode). Check access and the tunnel ID."}
} finally {
    $key.Dispose()
    if($process){
        if(!$process.HasExited){$process.Kill($true);$process.WaitForExit()}
        $process.Dispose()
        Remove-Item -LiteralPath $live,$healthFile -ErrorAction SilentlyContinue
    }
    if($guard){$guard.Dispose()}
}
