# Run in a fresh powershell.exe. Only the scripts in a disposable fixture run.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if ('KianaSmooth.AppActivation' -as [type]) { throw 'Use a fresh PowerShell process.' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$root = Join-Path $repo ('.local/smooth tests ' + [guid]::NewGuid().ToString('N'))
$dir = Join-Path $root 'app/scripts'
$upgrade = Join-Path $repo 'scripts/Update-SmoothLauncher.ps1'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $repo 'ChatGPT平滑联动组件.zip'))
try {
  foreach ($file in 'activate-app.ps1','pet-common.ps1','start-smooth.ps1') {
    [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("scripts/$file"), (Join-Path $dir $file))
  }
} finally { $zip.Dispose() }
$checks = 0
function Assert-Result([bool]$ok,[string]$label) {
  if (-not $ok) { throw "Failed: $label" }
  $script:checks++
}
foreach ($file in 'install.ps1','shortcuts.ps1','scripts/Update-SmoothLauncher.ps1','scripts/smooth/activate-app.ps1') {
  $source = Join-Path $repo $file
  Assert-Result ([BitConverter]::ToString([IO.File]::ReadAllBytes($source)[0..2]) -eq 'EF-BB-BF') "PS 5.1 UTF-8: $file"
}
$path = Join-Path $dir 'activate-app.ps1'
$bytes = [IO.File]::ReadAllBytes($path)
Add-Content -LiteralPath $path -Value '# custom'
& $upgrade -SmoothRoot $root -WarningAction SilentlyContinue
Assert-Result (@(Get-ChildItem $root -Filter 'repair-*').Count -eq 0) 'Skip custom installations'
[IO.File]::WriteAllBytes($path,$bytes)
& $upgrade -SmoothRoot $root
& $upgrade -SmoothRoot $root
$copies = @(Get-ChildItem $root -Filter 'repair-*')
Assert-Result ($copies.Count -eq 1 -and @(Get-ChildItem $copies[0].FullName).Count -eq 3) 'Backup once'
foreach ($file in Get-ChildItem $dir) {
  $null = [scriptblock]::Create([IO.File]::ReadAllText($file.FullName))
}
. (Join-Path $dir 'pet-common.ps1')
. $path
$family = 'OpenAI.Codex_2p2nqsd0c76g0'
function Resolve-Entry([string[]]$ids) {
  $entries = @($ids | ForEach-Object { @{Id=$_; Executable='app/ChatGPT.exe'} })
  Get-DreamSkinCodexAppUserModelIdFromManifest $family @{Package=@{Applications=@{Application=$entries}}}
}
Assert-Result ((Resolve-Entry @('Single')) -ceq "$family!Single") 'Single entry'
Assert-Result ((Resolve-Entry @('Skydive','App')) -ceq "$family!App") 'Unique main entry'
foreach ($ids in @(@('Other','Skydive'),@('App','App'))) {
  $failed = $false
  try { Resolve-Entry $ids } catch { $failed = $true }
  Assert-Result $failed 'Ambiguous entry rejected'
}

# Reproduce PowerShell's MethodInvocationException around a COM failure.
Add-Type -TypeDefinition @'
namespace KianaSmooth {
  public static class AppActivation {
    public static int Calls, Failures;
    public static string Message, FirstArgs;
    public static uint Start(string appId, string args) {
      if (++Calls == 1) FirstArgs = args;
      if (args != FirstArgs) throw new System.Exception("Retry changed arguments");
      if (Calls <= Failures) throw new System.Runtime.InteropServices.COMException(Message);
      return 123;
    }
  }
}
'@
$package = [pscustomobject]@{SignatureKind='Store'; PackageFamilyName=$family; PackageFullName='fixture'; Version='1.2.3.4'}
function Get-DreamSkinCodexInstall {
  $copy = $package.PSObject.Copy()
  if ($case -eq 'changed') { $copy.PackageFullName = 'new' }
  return $copy
}
function Get-DreamSkinCodexAppUserModelId($Codex) {
  if ($case -eq 'entry' -and $script:registrations) { return "$family!Other" }
  return "$family!App"
}
function Get-Process($Name) {
  if ($case -eq 'running' -or ($case -eq 'race' -and $script:registrations)) { return @{Id=7} }
}
function Add-AppxPackage {
  [CmdletBinding()]param([switch]$Register,[string]$MainPackage)
  if (-not $Register -or $MainPackage -ne 'fixture') { throw 'Wrong registration target' }
  $script:registrations++
  if ($case -eq 'denied') { throw 'Registration denied' }
}
foreach ($case in 'normal','recover','unrelated','otherCode','running','changed','unsigned','foreign','denied','entry','race','repeat') {
  $script:registrations = 0
  [KianaSmooth.AppActivation]::Calls = 0
  [KianaSmooth.AppActivation]::Failures = if ($case -eq 'normal') {0} elseif ($case -eq 'repeat') {2} else {1}
  [KianaSmooth.AppActivation]::Message = switch ($case) {
    'unrelated' { 'Access denied 0x80070005' }
    'otherCode' { 'windows.uiAccess 0x80070006' }
    default { '无法注册包。错误 0x80070005: 系统无法注册 windows.uiAccess 扩展: 拒绝访问。' }
  }
  $app = $package.PSObject.Copy()
  if ($case -eq 'unsigned') { $app.SignatureKind = 'Developer' }
  if ($case -eq 'foreign') { $app.PackageFamilyName = 'unrelated' }
  $failed = $false
  try { Start-KianaRegisteredApp $app @('--remote-debugging-address=127.0.0.1','--remote-debugging-port=9435') }
  catch { $failed = $true; $detail = $_.Exception.Message }
  Assert-Result ($failed -eq ($case -notin 'normal','recover')) "$case result $detail"
  Assert-Result ($script:registrations -eq [int]($case -in 'recover','denied','entry','race','repeat')) "$case registrations"
  Assert-Result ([KianaSmooth.AppActivation]::Calls -eq (1 + [int]($case -in 'recover','repeat'))) "$case activation count"
}
Write-Output "Smooth launcher passed $checks checks"
