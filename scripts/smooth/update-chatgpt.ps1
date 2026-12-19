# Runs as the desktop user, after the pet has observed a full, voluntary client exit.
[CmdletBinding()]
param([string]$Installed,[string]$Target,[string]$SmoothRoot,
      [ValidateSet('cdp','hooks','auto')][string]$Mode='cdp',[switch]$CheckOnly)

function Get-DreamSkinCodexInstall {
  $apps=@(Get-AppxPackage -Name OpenAI.Codex -ErrorAction Stop)
  $app=$apps[0]
  if ($apps.Count -ne 1 -or $app.PackageFamilyName -cne 'OpenAI.Codex_2p2nqsd0c76g0' -or
      $app.Publisher -cne 'CN=50BDFD77-8903-4850-9FFE-6E8522F64D5B' -or
      $app.SignatureKind -ne 'Store' -or $app.IsDevelopmentMode -or
      $app.PackageFullName -cnotmatch '\AOpenAI\.Codex_([0-9]{1,5}(?:\.[0-9]{1,5}){3})_(x64|arm64)__2p2nqsd0c76g0\z' -or
      $Matches[1] -cne "$($app.Version)" -or -not $app.InstallLocation) { throw 'Invalid Store registration.' }
  return [pscustomobject]@{PackageFullName=$app.PackageFullName;PackageRoot=$app.InstallLocation;Version=[version]$app.Version;Arch=$Matches[2]}
}

function Get-KianaWinGet {
  $pkg=Get-AppxPackage -Name Microsoft.DesktopAppInstaller -ErrorAction Stop
  if ($pkg.PackageFamilyName -cne 'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe' -or
      $pkg.SignatureKind -notin 'Store','System' -or $pkg.IsDevelopmentMode) { throw 'WinGet unavailable.' }
  $path=Join-Path $pkg.InstallLocation 'winget.exe'
  if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw 'WinGet unavailable.' }
  return $path
}

function Test-KianaStaged($Name) {
  $folder=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) ('WindowsApps\'+$Name)
  return (Test-Path -LiteralPath (Join-Path $folder 'AppxManifest.xml') -PathType Leaf)
}

function Invoke-KianaDelivery($Current) {
  $exe=Get-KianaWinGet
  if ((Test-KianaClientBusy $Current.PackageRoot) -or (Get-DreamSkinCodexInstall).PackageFullName -cne $Current.PackageFullName) { return 12 }
  # Only this Store ID. No forced restart, uninstall, or automatic agreement acceptance.
  $arguments='upgrade --id 9PLM9XGG6VKS --exact --source msstore --silent --disable-interactivity'
  $job=Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
  try {
    if (-not $job.WaitForExit(900000)) { return 15 }
    Write-Host "WinGet exit code $($job.ExitCode)"
  } finally { $job.Dispose() }
  # WinGet exit codes alone do not establish which version is registered.
  return 0
}

function Start-KianaAfterUpdate($Current) {
  if (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) { return }
  if ($Mode -eq 'cdp') {
    & (Join-Path $SmoothRoot 'app\scripts\start-smooth.ps1') -StateRoot $SmoothRoot -NoDialog | Out-Host
  } else {
    Start-Process -FilePath (Join-Path $env:SystemRoot 'explorer.exe') -ArgumentList 'shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App'
  }
}

function Invoke-KianaExplicitUpdate {
  $pattern='\A[0-9]{1,5}(?:\.[0-9]{1,5}){3}\z'
  if ($Installed -notmatch $pattern -or $Target -notmatch $pattern -or [version]$Target -le [version]$Installed) { return 11 }
  $current=Get-DreamSkinCodexInstall
  $name="OpenAI.Codex_$($Target)_$($current.Arch)__2p2nqsd0c76g0"
  if ($Mode -eq 'cdp' -and -not (Test-Path -LiteralPath (Join-Path $SmoothRoot 'app\scripts\start-smooth.ps1') -PathType Leaf)) { return 13 }
  if (-not (Test-KianaUpdatePackage $current.PackageFullName)) { return 11 }
  if ($CheckOnly) {
    Write-Host "Current $($current.PackageFullName), target $name, staged=$(Test-KianaStaged $name), busy=$(Test-KianaClientBusy $current.PackageRoot)"
    Write-Host "WinGet $(Get-KianaWinGet)"
    return 0
  }
  if ($current.Version -lt [version]$Installed) { return 11 }
  # The UI can disappear a few seconds before its package's native jobs drain.
  for ($i=0; $i -lt 30; $i++) {
    if (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) { return 12 }
    if (-not (Test-KianaClientBusy $current.PackageRoot)) { break }
    if ($i -eq 29) { return 12 }
    Start-Sleep -Seconds 2
  }

  $KianaAttemptedPackage=$null
  $result=0
  try {
    if ($current.Version -lt [version]$Target -and -not (Test-KianaStaged $name)) {
      Write-Host 'Kiana:store'
      $delivery=Invoke-KianaDelivery $current
      if ($delivery) { return $delivery }
    }
    $before=Get-DreamSkinCodexInstall
    if ($before.Arch -cne $current.Arch -or $before.Version -lt $current.Version) { return 11 }
    if ($before.Version -lt [version]$Target -and (Test-KianaStaged $name)) {
      Write-Host 'Kiana:register'
      $KianaAttemptedPackage=$name
      Repair-KianaStoreUpdate $before $name
    }
  } catch {
    Write-Warning $_.Exception.Message
    $result=14
  }

  $after=Get-DreamSkinCodexInstall
  if ($after.Arch -cne $current.Arch -or $after.Version -lt $current.Version -or
      -not (Test-KianaUpdatePackage $after.PackageFullName)) { return 11 }
  if (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) { return 12 }
  if ($after.Version -lt [version]$Target) {
    if (-not $result) { $result=if ($KianaAttemptedPackage) { 14 } else { 16 } }
    if ($KianaAttemptedPackage -and $after.PackageFullName -ceq $before.PackageFullName) {
      if (Test-KianaClientBusy $after.PackageRoot) { return 12 }
      try { Add-AppxPackage -Register -MainPackage $after.PackageFullName -ErrorAction Stop }
      catch { Write-Warning $_.Exception.Message }
    }
  }
  Write-Host 'Kiana:restore'
  try { Start-KianaAfterUpdate $after } catch { Write-Warning $_.Exception.Message;return 17 }
  return $result
}

if ($MyInvocation.InvocationName -eq '.') { return }
$ErrorActionPreference='Stop'
$env:PSModulePath=$PSHOME+'\Modules'
. (Join-Path $PSScriptRoot 'activate-app.ps1')
$sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
# Share the launcher's mutex. A nested start-smooth call can re-enter on this thread.
$gate=[Threading.Mutex]::new($false,"Local\CodexDreamSkin.$sid.Operation")
$locked=$false
try {
  try { $locked=$gate.WaitOne(0) } catch [Threading.AbandonedMutexException] { $locked=$true }
  if (-not $locked) { exit 18 }
  exit (Invoke-KianaExplicitUpdate)
} catch { Write-Warning $_.Exception.Message;exit 19 }
finally { if ($locked) { $gate.ReleaseMutex() };$gate.Dispose() }
