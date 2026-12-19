# No real installer, activation, process manipulation or elevation.
$ErrorActionPreference='Stop'
$dir=Join-Path $PSScriptRoot '..\..\scripts\smooth'
. (Join-Path $dir 'activate-app.ps1')
. (Join-Path $dir 'update-chatgpt.ps1')
$Installed='1.0.0.0'
$Target='2.0.0.0'
$Mode='cdp'
$SmoothRoot='X:\mock root'
$old='OpenAI.Codex_1.0.0.0_x64__2p2nqsd0c76g0'
$new='OpenAI.Codex_2.0.0.0_x64__2p2nqsd0c76g0'
$checks=0
function Assert-Update($ok,$case) {
  if (-not $ok) { throw "Failed: $case" }
  $script:checks++
}
function Test-Path { param($LiteralPath,$PathType) return $case -ne 'missing' }
function Join-Path($Path,$ChildPath) { return "$Path\$ChildPath" }
function Get-DreamSkinCodexInstall {
  $ver=if ($script:done) { $Target } else { $Installed }
  $pkg=if ($script:done) { $new } else { $old }
  [pscustomobject]@{PackageFullName=$pkg;Version=[version]$ver;Arch='x64';PackageRoot='X:\mock'}
}
function Get-Process { param($Name) if ($case -eq 'open' -or ($case -eq 'reopened' -and $script:prompts)) { return @{Id=1} } }
function Test-KianaClientBusy { return $case -eq 'busy' }
function Start-Sleep {}
function Test-KianaUpdatePackage($Name) { return ($Name -eq $old -or ($Name -eq $new -and $case -ne 'badSignature')) }
function Test-KianaStaged($Name) {
  if ($Name -cne $new) { throw 'unexpected update target' }
  return ($case -notin 'store','deferred','noOffer','timeout','offline' -or ($case -eq 'deferred' -and $script:delivery))
}
function Get-KianaWinGet { return 'X:\mock\winget.exe' }
function Start-Process {
  param($FilePath,$ArgumentList,$WindowStyle,[switch]$PassThru)
  if ($FilePath -ne 'X:\mock\winget.exe' -or $ArgumentList -cne 'upgrade --id 9PLM9XGG6VKS --exact --source msstore --silent --disable-interactivity') { throw 'Unexpected launch' }
  $script:delivery++
  if ($case -eq 'offline') { throw 'offline' }
  if ($case -eq 'store') { $script:done=$true }
  $job=[pscustomobject]@{ExitCode=0}
  Add-Member -InputObject $job -MemberType ScriptMethod -Name WaitForExit -Value { return $case -ne 'timeout' }
  Add-Member -InputObject $job -MemberType ScriptMethod -Name Dispose -Value {}
  return $job
}
function Add-AppxPackage {
  [CmdletBinding()]param([switch]$Register,[string]$MainPackage)
  if (-not $Register) { throw 'register only' }
  if ($MainPackage -ceq $old) { $script:restores++;return }
  if ($MainPackage -cne $new) { throw 'wrong package' }
  $script:attempts++
  if ($case -in 'admin','decline','reopened','cancel','unrelated') { throw 'windows.uiAccess 0x80070005' }
  $script:done=$true
}
function Get-KianaFailedUpdate { if ($case -ne 'unrelated') { return $new } }
function Request-KianaRegistration {
  $script:prompts++
  if ($case -eq 'admin') { $script:done=$true }
  if ($case -eq 'cancel') { throw 'UAC dismissed' }
}
function Start-KianaAfterUpdate($Current) {
  $script:starts++
  $script:launchVersion=$Current.Version
  $script:attemptedAtLaunch=$KianaAttemptedPackage
  if ($case -eq 'startFailure') { throw 'launch failure' }
}
foreach ($case in 'staged','store','deferred','registered','admin','decline','cancel','unrelated','busy','open','reopened','badSignature','noOffer','offline','timeout','missing','startFailure') {
  $script:done=$case -eq 'registered'
  $script:delivery=$script:starts=$script:attempts=$script:prompts=$script:restores=0
  $code=Invoke-KianaExplicitUpdate
  $expected=@{busy=12;open=12;reopened=12;timeout=15;badSignature=14;noOffer=16;offline=14;missing=13;startFailure=17;cancel=14;unrelated=14;decline=14}
  Assert-Update ($code -eq [int]$expected[$case]) "$case result $code"
  Assert-Update ($script:delivery -eq [int]($case -in 'store','deferred','noOffer','offline','timeout')) "$case store delivery"
  Assert-Update ($script:starts -eq [int]($case -notin 'busy','open','reopened','timeout','missing')) "$case launch"
  Assert-Update ($script:prompts -eq [int]($case -in 'admin','cancel','decline','reopened')) "$case prompt count"
  Assert-Update ($script:attempts -eq [int]($case -in 'admin','cancel','decline','reopened','staged','deferred','unrelated','startFailure')) "$case ordinary registration"
  if ($script:starts) {
    Assert-Update (($script:launchVersion -eq [version]$Target) -eq ($case -in 'staged','store','deferred','registered','admin','startFailure')) "$case launch version"
    if ($script:prompts) { Assert-Update ($script:attemptedAtLaunch -eq $new) "$case duplicate prompt guard" }
  }
}
foreach ($Target in '0.9.0.0','1.0.0.0','x','2.0.0.0;bad') {
  Assert-Update ((Invoke-KianaExplicitUpdate) -eq 11) 'reject malformed or non-upgrade'
}
Write-Output "Update worker passed $checks checks"