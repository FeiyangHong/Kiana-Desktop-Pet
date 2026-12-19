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
  Assert-Result ([KianaSmooth.AppActivation]::Calls -eq ([int]($case -ne 'running') + [int]($case -in 'recover','repeat'))) "$case activation count"
}

# Synthetic event records: a target is usable only for this user and the very
# same update transaction. No machine events or deployment operations are used.
& {
  $old='OpenAI.Codex_1.2.3.4_x64__2p2nqsd0c76g0'
  $targetName='OpenAI.Codex_2.3.4.5_x64__2p2nqsd0c76g0'
  $current=[pscustomobject]@{PackageFullName=$old;Version='1.2.3.4';PackageFamilyName=$family;SignatureKind='Store';PackageRoot='C:\Test'}
  $code=New-KianaRegistrationCommand $old $targetName
  Assert-Result ($code.Contains($targetName) -and $code -notmatch 'ForceTargetApplicationShutdown|ForceApplicationShutdown|Stop-Process|taskkill|ExecutionPolicy|\.ps1') 'No process termination or elevated script file'
  $rejected=$false
  try { New-KianaRegistrationCommand $old ($targetName+"'") } catch { $rejected=$true }
  Assert-Result $rejected 'Strict package name validation'
  function New-TestEvent($id,$xml) {
    $event=[pscustomobject]@{Id=$id;ActivityId=[guid]::NewGuid();UserId=[Security.Principal.WindowsIdentity]::GetCurrent().User;Xml="<Event><EventData>$xml</EventData></Event>"}
    $event|Add-Member -MemberType ScriptMethod -Name ToXml -Value {return $this.Xml}
    return $event
  }
  function Get-WinEvent($LogName,$FilterXPath,$FilterHashtable,$MaxEvents) {
    if ($FilterHashtable) {
      $errorText=if ($reason -eq 'busy') {'0x80073D02'} else {'0x80070005 windows.uiAccess'}
      $event=New-TestEvent 404 "<Data Name='PackageFullName'>$nextName</Data><Data Name='SummaryError'>$errorText</Data>"
      if ($wrongUser) { $event.UserId='other' }
      return $event
    }
    if ($hasPair) { New-TestEvent 855 "<Data>$old is updating to $nextName</Data>" }
    if ($hasService) { New-TestEvent 9641 "<Data>$family!App</Data>" }
  }
  $hasPair=$true; $hasService=$false; $wrongUser=$false; $nextName=$targetName; $reason='uiAccess'
  Assert-Result ((Get-KianaFailedUpdate $current (Get-Date) $reason) -eq $targetName) 'Matched newer version'
  $wrongUser=$true
  Assert-Result (-not (Get-KianaFailedUpdate $current (Get-Date) $reason)) 'Ignore other users'
  $wrongUser=$false; $hasPair=$false
  Assert-Result (-not (Get-KianaFailedUpdate $current (Get-Date) $reason)) 'Missing update pair'
  $hasPair=$true; $reason='busy'
  Assert-Result (-not (Get-KianaFailedUpdate $current (Get-Date) $reason)) 'A busy app cannot trigger elevation'
  $hasService=$true
  Assert-Result ((Get-KianaFailedUpdate $current (Get-Date) $reason) -eq $targetName) 'Service-only failure'
  foreach ($nextName in $old,$targetName.Replace('2.3.4.5','1.0.0.0'),$targetName.Replace('x64','arm64'),$targetName.Replace('OpenAI','Other')) {
    Assert-Result (-not (Get-KianaFailedUpdate $current (Get-Date) $reason)) 'Reject unrelated package, architecture, repeat or downgrade'
  }
  $nextName=$targetName
  function Get-DreamSkinCodexInstall {
    $app=$current.PSObject.Copy()
    if ($script:updated) { $app.PackageFullName=$targetName; $app.Version='2.3.4.5' }
    return $app
  }
  function Get-DreamSkinCodexAppUserModelId($Codex) { return "$family!App" }
  function Get-Process($Name) { if ($scenario -eq 'reopened' -and $script:prompts) { return @{Id=87} } }
  function Test-KianaUpdatePackage($Name) { return ($scenario -ne 'invalid') }
  function Test-KianaClientBusy($Folder) { return ($scenario -eq 'job') }
  function Add-AppxPackage {
    [CmdletBinding()]param([switch]$Register,[string]$MainPackage)
    if ($MainPackage -eq $old) { $script:restores++; return }
    if ($MainPackage -ne $targetName -or -not $Register) { throw 'Wrong target' }
    $script:attempts++
    if ($scenario -eq 'ordinary') { $script:updated=$true;return }
    if ($scenario -eq 'unexpected') { throw 'unrelated' }
    if ($reason -eq 'busy') { throw '0x80073D02' }
    throw 'windows.uiAccess 0x80070005'
  }
  function Request-KianaRegistration($Current,$Target) {
    $script:prompts++
    if ($scenario -eq 'uacCancelled') { throw 'cancelled' }
    if ($scenario -in 'admin','serviceBusy') { $script:updated=$true }
  }
  foreach ($scenario in 'ordinary','admin','serviceBusy','decline','uacCancelled','unexpected','invalid','reopened','job') {
    $script:attempts=$script:restores=$script:prompts=0
    $script:updated=$false
    $reason=if ($scenario -eq 'serviceBusy') {'busy'} else {'uiAccess'}
    [KianaSmooth.AppActivation]::Calls=0
    [KianaSmooth.AppActivation]::Failures=1
    [KianaSmooth.AppActivation]::Message=if ($reason -eq 'busy') {'0x80073D02'} else {'windows.uiAccess 0x80070005'}
    $failed=$false
    try { Start-KianaRegisteredApp $current @('--remote-debugging-port=9435') } catch { $failed=$true }
    $blocked=$scenario -in 'reopened','job'
    Assert-Result ($failed -eq $blocked) "$scenario result"
    Assert-Result ($script:attempts -eq [int]($scenario -notin 'invalid','job')) "$scenario regular attempt"
    Assert-Result ($script:prompts -eq [int]($scenario -in 'admin','serviceBusy','reopened','decline','uacCancelled')) "$scenario prompt count"
    Assert-Result ($script:restores -eq [int]($scenario -in 'decline','uacCancelled','unexpected','invalid')) "$scenario fallback"
    Assert-Result ([KianaSmooth.AppActivation]::Calls -eq (1+[int](-not $blocked))) "$scenario activation retries"
  }
  $KianaAttemptedPackage=$targetName
  $scenario='decline'
  $script:attempts=$script:restores=$script:prompts=0
  [KianaSmooth.AppActivation]::Calls=0
  [KianaSmooth.AppActivation]::Failures=1
  Start-KianaRegisteredApp $current @('--remote-debugging-port=9435')
  Assert-Result ($script:prompts -eq 0 -and $script:attempts -eq 0 -and $script:restores -eq 1) 'No second prompt after an explicit update attempt'
}

# Exercise the privileged branch in-process with inert substitutes only.
& {
  $body=${function:Invoke-KianaAdminRegistration}.ToString()
  $body=$body.Replace('Appx\Get-AppxPackage','Read-TestPackage').Replace('Appx\Add-AppxPackage','Register-TestPackage')
  $body=$body.Replace('Get-CimInstance','Read-TestService').Replace('Get-Service','Read-TestService').Replace('Stop-Service','Suspend-TestService').Replace('Start-Service','Resume-TestService')
  if ($body -match 'AppxPackage|Stop-Service|Start-Service|Start-Process') {throw 'Unsafe service test fixture'}
  $invoke=[scriptblock]::Create($body)
  $oldName='OpenAI.Codex_1.2.3.4_x64__2p2nqsd0c76g0'
  $newName=$oldName.Replace('1.2.3.4','2.3.4.5')
  function Read-TestPackage {
    [pscustomobject]@{PackageFullName=$oldName;PackageFamilyName=$family;SignatureKind='Store';IsDevelopmentMode=$false;Version='1.2.3.4';InstallLocation='C:\Fixture'}
  }
  function Test-KianaUpdatePackage($Name) { return $Name -eq $newName }
  function Test-KianaClientBusy($Folder) { return ($mode -eq 'busy' -or ($mode -eq 'race' -and $script:stops)) }
  function Read-TestService {
    $path=if ($mode -eq 'foreign') {'C:\other.exe'} else {'"C:\Fixture\app\resources\codex-windows-sandbox-service.exe"'}
    $status=if ($script:stops -or $mode -eq 'alreadyStopped') {'Stopped'} else {'Running'}
    return [pscustomobject]@{PathName=$path;AcceptStop=$true;State=$status;Status=$status}
  }
  function Suspend-TestService { $script:stops++ }
  function Resume-TestService { $script:starts++ }
  function Register-TestPackage {
    [CmdletBinding()]param([switch]$Register,[string]$MainPackage)
    if (-not $Register -or $MainPackage -ne $newName) { throw 'Unexpected package' }
    $script:requests++
    if ($mode -eq 'failed') { throw 'Mock deployment failed' }
  }
  foreach ($mode in 'success','failed','busy','race','foreign','alreadyStopped') {
    $script:starts=$script:stops=$script:requests=0
    try { $result=& $invoke ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value) $oldName $newName }
    catch { if ($_.Exception.Message -ne 'Mock deployment failed') {throw}; $result=1 }
    Assert-Result ($result -eq @{success=0;failed=1;busy=22;race=22;foreign=24;alreadyStopped=0}[$mode]) "$mode admin result"
    Assert-Result ($script:stops -eq [int]($mode -in 'success','failed','race') -and $script:starts -eq $script:stops) "$mode preserve service"
    Assert-Result ($script:requests -eq [int]($mode -in 'success','failed','alreadyStopped')) "$mode register only when idle"
  }
}
Write-Output "Smooth launcher passed $checks checks"
