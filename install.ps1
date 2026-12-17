param([switch]$Uninstall,[switch]$NoLaunch)
$ErrorActionPreference='Stop'
$cli=Join-Path $env:LOCALAPPDATA 'Programs\OpenAI\Codex\bin\codex.exe'
if (!(Test-Path -LiteralPath $cli)) { $cli=(Get-Command codex.exe -ErrorAction Stop).Source }
$exe=Join-Path $PSScriptRoot 'plugins\mist-quota\MistQuota.exe'
function Invoke-MistPluginCli {
    $lines=& $cli plugin @args --json
    if ($LASTEXITCODE) {throw 'Codex plugin command failed.'}
    ($lines -join [Environment]::NewLine) | ConvertFrom-Json
}
$market=(Invoke-MistPluginCli marketplace list).marketplaces | Where-Object { $_.name -eq 'qstyle-local' }
if ($market -and [IO.Path]::GetFullPath($market.root).TrimEnd('\') -ne $PSScriptRoot.TrimEnd('\')) {
    throw 'qstyle-local already points to another folder. Use the original installation folder.'
}
if ($Uninstall) {
    if (!$market) {Write-Host 'Plugin marketplace is not registered.'; return}
    & $exe --quit | Out-Null
    Start-Sleep -Milliseconds 700
    $current=Invoke-MistPluginCli list --marketplace qstyle-local
    if ($current.installed.pluginId -contains 'mist-quota@qstyle-local') {
        Invoke-MistPluginCli remove mist-quota@qstyle-local | Out-Null
    }
    Invoke-MistPluginCli marketplace remove qstyle-local | Out-Null
    Write-Host 'Removed Mist Quota. Local preferences retained.'
    return
}
if (!(Test-Path -LiteralPath $exe)) { throw 'Missing MistQuota.exe. Run build.ps1 first.' }
if (!$market) { Invoke-MistPluginCli marketplace add $PSScriptRoot | Out-Null }
$installed=Invoke-MistPluginCli add mist-quota@qstyle-local
$status=Invoke-MistPluginCli list --marketplace qstyle-local
if (!($status.installed | Where-Object { $_.pluginId -eq 'mist-quota@qstyle-local' -and $_.enabled })) {
    throw 'Plugin is not enabled.'
}
Write-Host "Enabled mist-quota@qstyle-local $($installed.version)"
if (!$NoLaunch) { Start-Process -FilePath $exe }
