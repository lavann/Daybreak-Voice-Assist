# Run from the extracted ZIP as the Windows user who runs the ChatGPT desktop app.
[CmdletBinding()]
param([switch]$Vision,[switch]$InputControl)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'Daybreak.Mcp.exe')).Path
$options=@('--mcp')
if($Vision){$options+='--vision'}
if($InputControl){
    if(!$Vision){throw 'Input control requires -Vision.'}
    $options+='--input'
}
$cli=Get-Command codex.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if(!$cli){throw 'Use a Windows terminal where the Codex CLI is installed and codex.exe is on PATH. See SETUP.md.'}
# Avoid replacing another integration or printing configuration for unrelated servers.
$servers= & $cli.Source mcp list --json | ConvertFrom-Json
if($LASTEXITCODE){throw 'Could not check Codex configuration.'}
$existing=@($servers|Where-Object {$_.name -eq 'daybreak'})
if($existing.Count){
    if($existing.Count -eq 1 -and $existing[0].enabled -and $existing[0].transport.command -eq $exe -and
        ($existing[0].transport.args -join ' ') -eq ($options -join ' ')){
        'Daybreak is already registered for this host.'
        return
    }
    throw 'A different or disabled registration named daybreak exists. Review it with codex mcp get daybreak before making changes.'
}
& $cli.Source mcp add daybreak -- $exe @options
if($LASTEXITCODE){throw 'Registration failed.'}
'Registered for this Windows user. Start a new connected Codex conversation. Test daybreak_check_approval before using real actions.'
