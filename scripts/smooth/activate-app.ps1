# Windows PowerShell 5.1. Invoked only when Windows failed to activate the Store app.
function Get-KianaActivationError([string]$Message) {
  if ($Message -match '\bwindows\.uiAccess\b' -and $Message -match '\b0x80070005\b') { return 'uiAccess' }
  if ($Message -match '\b0x80073D02\b') { return 'busy' }
}

function Get-KianaFailedUpdate($Current,[datetime]$Since,[string]$Reason) {
  # Match the current user's failed operation, not an arbitrary folder or an older Store error.
  $log = 'Microsoft-Windows-AppXDeploymentServer/Operational'
  $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User
  # COM activation may return just before the corresponding event is published.
  for ($attempt=0; $attempt -lt 3; $attempt++) {
    $events = @(Get-WinEvent -FilterHashtable @{LogName=$log; Id=404; StartTime=$Since} -MaxEvents 16 -ErrorAction SilentlyContinue)
    if ($events.Count -or $attempt -eq 2) { break }
    Start-Sleep -Milliseconds 200
  }
  foreach ($event in $events) {
    if ($event.UserId -ne $sid -or -not $event.ActivityId) { continue }
    $fields = @{}
    foreach ($data in ([xml]$event.ToXml()).Event.EventData.Data) { $fields[$data.Name] = $data.'#text' }
    if ((Get-KianaActivationError $fields.SummaryError) -ne $Reason) { continue }
    $name = $fields.PackageFullName
    if ($name -cnotmatch '\AOpenAI\.Codex_([0-9]{1,5}(?:\.[0-9]{1,5}){3})_(x64|arm64)__2p2nqsd0c76g0\z') { continue }
    $version = [version]$Matches[1]
    if ($version -le [version]$Current.Version -or $Current.PackageFullName -cne "OpenAI.Codex_$($Current.Version)_$($Matches[2])__2p2nqsd0c76g0") { continue }
    $filter = "*[System[Correlation[@ActivityID='{$($event.ActivityId)}'] and (EventID=855 or EventID=9641)]]"
    $pair = $service = $false
    foreach ($related in (Get-WinEvent -LogName $log -FilterXPath $filter -ErrorAction SilentlyContinue)) {
      $text = ([xml]$related.ToXml()).Event.EventData.InnerText
      if ($related.Id -eq 855 -and $text.Contains($Current.PackageFullName) -and $text.Contains($name)) { $pair=$true }
      if ($related.Id -eq 9641 -and $text.Contains('OpenAI.Codex_2p2nqsd0c76g0!App')) { $service=$true }
    }
    if ($pair -and ($Reason -ne 'busy' -or $service)) { return $name }
  }
}

# These functions are also used inside the one-shot elevated command. No script,
# log, executable, or other path from the pet directory runs with admin rights.
function Test-KianaUpdatePackage($Name) {
  if ($Name -cnotmatch '\AOpenAI\.Codex_([0-9]{1,5}(?:\.[0-9]{1,5}){3})_(x64|arm64)__2p2nqsd0c76g0\z') { return $false }
  $version=$Matches[1]; $arch=$Matches[2]
  $folder=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) ('WindowsApps\'+$Name)
  $publisher='CN=50BDFD77-8903-4850-9FFE-6E8522F64D5B'
  $signature=Get-AuthenticodeSignature -LiteralPath (Join-Path $folder 'AppxSignature.p7x')
  if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -ne $publisher -or
      $signature.SignerCertificate.Issuer -notlike 'CN=Microsoft Marketplace*') { return $false }
  $xml=[xml][IO.File]::ReadAllText((Join-Path $folder 'AppxManifest.xml'))
  $identity=$xml.Package.Identity
  if ($identity.Name -cne 'OpenAI.Codex' -or $identity.Publisher -ne $publisher -or
      $identity.Version -ne $version -or $identity.ProcessorArchitecture -ne $arch) { return $false }
  $main=@($xml.Package.Applications.Application | Where-Object { $_.Id -ceq 'App' -and $_.Executable.Replace('/','\') -ieq 'app\ChatGPT.exe' })
  if ($main.Count -ne 1) { return $false }
  foreach ($relative in 'app\ChatGPT.exe','app\resources\skydive\Skydive.exe') {
    $file=Join-Path $folder $relative
    if ($relative -ne 'app\ChatGPT.exe' -and -not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
    $exe=Get-AuthenticodeSignature -LiteralPath $file
    if ($exe.Status -ne 'Valid' -or $exe.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'OpenAI OpCo, LLC') { return $false }
  }
  return $true
}

function Test-KianaClientBusy([string]$Folder) {
  $prefix=$Folder.TrimEnd('\')+'\'
  $service=$prefix+'app\resources\codex-windows-sandbox-service.exe'
  foreach ($p in (Get-CimInstance Win32_Process -Property Name,ExecutablePath -ErrorAction Stop)) {
    if ($p.Name -eq 'ChatGPT.exe' -or ($p.ExecutablePath -and $p.ExecutablePath.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -and $p.ExecutablePath -ine $service)) { return $true }
  }
  return $false
}

function Invoke-KianaAdminRegistration($Sid,$Old,$Target) {
  $ErrorActionPreference='Stop'
  if ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value -ne $Sid) { return 21 }
  $app=Appx\Get-AppxPackage -Name OpenAI.Codex
  if ($app.PackageFullName -cne $Old -or $app.PackageFamilyName -cne 'OpenAI.Codex_2p2nqsd0c76g0' -or
      $app.SignatureKind -ne 'Store' -or $app.IsDevelopmentMode -or
      -not (Test-KianaUpdatePackage $Target) -or [version]($Target.Split('_')[1]) -le [version]$app.Version) { return 23 }
  if (Test-KianaClientBusy $app.InstallLocation) { return 22 }
  # A packaged service alone can block AppX (event 9641). Request a clean
  # stop only for that exact service. Never force-close clients or dependencies.
  $name='CodexSandboxService.OpenAI.Codex'
  $service=Get-CimInstance Win32_Service -Filter 'Name=''CodexSandboxService.OpenAI.Codex''' -ErrorAction Stop
  $restore=$false
  try {
    if ($service -and $service.State -ne 'Stopped') {
      $expected=Join-Path $app.InstallLocation 'app\resources\codex-windows-sandbox-service.exe'
      if ($service.PathName.Trim([char]34) -ine $expected -or -not $service.AcceptStop -or $service.State -ne 'Running') { return 24 }
      $restore=$true
      Stop-Service -Name $name -ErrorAction Stop
    }
    if ((Test-KianaClientBusy $app.InstallLocation) -or (Appx\Get-AppxPackage -Name OpenAI.Codex).PackageFullName -cne $Old) { return 22 }
    Appx\Add-AppxPackage -Register -MainPackage $Target -ErrorAction Stop
  } finally {
    if ($restore -and (Get-Service -Name $name).Status -eq 'Stopped') { Start-Service -Name $name -ErrorAction Stop }
  }
  return 0
}

function New-KianaRegistrationCommand($Old,$Target) {
  $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  $pattern='\AOpenAI\.Codex_[0-9]{1,5}(?:\.[0-9]{1,5}){3}_(x64|arm64)__2p2nqsd0c76g0\z'
  if ($sid -notmatch '\AS-1-[0-9-]+\z' -or $Old -cnotmatch $pattern -or $Target -cnotmatch $pattern) { throw '无效的商店包标识。' }
  $code = @(
    '$env:PSModulePath=$PSHOME+''\Modules'''
    ('function Test-KianaUpdatePackage {'+${function:Test-KianaUpdatePackage}.ToString()+'}')
    ('function Test-KianaClientBusy {'+${function:Test-KianaClientBusy}.ToString()+'}')
    ('function Invoke-KianaAdminRegistration {'+${function:Invoke-KianaAdminRegistration}.ToString()+'}')
    "exit (Invoke-KianaAdminRegistration '$sid' '$Old' '$Target')"
  ) -join [Environment]::NewLine
  if ($code.Contains([char]34)) { throw '无法构造受限注册命令。' }
  $null=[scriptblock]::Create($code)
  return $code
}

function Request-KianaRegistration($Current,$Target) {
  $code=New-KianaRegistrationCommand $Current.PackageFullName $Target
  $version=$Target.Split('_')[1]
  Add-Type -AssemblyName System.Windows.Forms
  $message="Windows 未能完成 ChatGPT $version 的商店更新。是否允许 Windows PowerShell 请求一次管理员权限？"+[Environment]::NewLine+
    '仅为当前用户注册已验证的新版本，必要时临时停止并恢复 ChatGPT 后台服务。不会强制退出应用。选择“否”将尝试继续使用当前版本。'
  $choice=[System.Windows.Forms.MessageBox]::Show($message,'琪亚娜桌宠 · ChatGPT 更新','YesNo','Question','Button2','DefaultDesktopOnly')
  if ($choice -ne 'Yes') { Write-Host '已跳过管理员修复。'; return }
  $system=[Environment]::GetFolderPath('System')
  $process=Start-Process -FilePath (Join-Path $system 'WindowsPowerShell\v1.0\powershell.exe') -Verb RunAs -WorkingDirectory $system -WindowStyle Hidden -Wait -PassThru -ArgumentList @('-NoLogo','-NoProfile','-NonInteractive','-Command',([string][char]34+$code+[char]34))
  Write-Host "管理员注册进程退出码 $($process.ExitCode)"
}

function Repair-KianaStoreUpdate($Current,$Target) {
  if (-not (Test-KianaUpdatePackage $Target)) { throw '待注册包签名或主入口校验失败。' }
  if (Test-KianaClientBusy $Current.PackageRoot) { throw 'ChatGPT 或同包任务正在运行，跳过修复。' }
  Write-Host "正在以普通权限重试已下载的商店更新 $Target"
  $since=Get-Date
  try {
    Add-AppxPackage -Register -MainPackage $Target -ErrorAction Stop
  } catch {
    $reason=Get-KianaActivationError $_.Exception.Message
    if (-not $reason -or (Get-KianaFailedUpdate $Current $since $reason) -cne $Target) { throw }
    if ((Get-DreamSkinCodexInstall).PackageFullName -cne $Current.PackageFullName -or (Test-KianaClientBusy $Current.PackageRoot)) { return }
    Write-Host "普通权限更新失败（$reason）。"
    Request-KianaRegistration $Current $Target
  }
}

function Start-KianaRegisteredApp {
  param([Parameter(Mandatory=$true)][object]$Codex,[string[]]$Arguments)
  $appId = Get-DreamSkinCodexAppUserModelId -Codex $Codex
  if (-not ('KianaSmooth.AppActivation' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
namespace KianaSmooth {
  [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IApplicationActivationManager {
    [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
      [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint processId);
    [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string appId, IntPtr items,
      [MarshalAs(UnmanagedType.LPWStr)] string verb, out uint processId);
    [PreserveSig] int ActivateForProtocol([MarshalAs(UnmanagedType.LPWStr)] string appId, IntPtr items, out uint processId);
  }
  public static class AppActivation {
    public static uint Start(string appId, string arguments) {
      object manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("45ba127d-10a8-46ea-8ab7-56ea9078943c")));
      try {
        uint processId;
        int hr = ((IApplicationActivationManager)manager).ActivateApplication(appId, arguments, 0, out processId);
        Marshal.ThrowExceptionForHR(hr);
        return processId;
      } finally { Marshal.FinalReleaseComObject(manager); }
    }
  }
}
'@
  }
  $argumentLine = (@($Arguments | ForEach-Object { ConvertTo-DreamSkinProcessArgument -Value $_ }) -join ' ')
  if (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) { throw 'ChatGPT 正在运行，跳过应用激活。' }
  $since=Get-Date
  try {
    $launchedPid = [KianaSmooth.AppActivation]::Start($appId,$argumentLine)
  } catch {
    $reason=Get-KianaActivationError $_.Exception.GetBaseException().Message
    if (-not $reason -or $Codex.SignatureKind -ne 'Store' -or
        $Codex.PackageFamilyName -ne 'OpenAI.Codex_2p2nqsd0c76g0' -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw }
    $current = Get-DreamSkinCodexInstall
    if ($current.PackageFullName -ne $Codex.PackageFullName -or
        $current.PackageFamilyName -ne $Codex.PackageFamilyName -or
        (Get-DreamSkinCodexAppUserModelId -Codex $current) -cne $appId -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw }
    $target=$null
    try { $target=Get-KianaFailedUpdate $current $since $reason }
    catch { Write-Warning ("无法核对商店更新记录："+$_.Exception.Message) }
    # The explicit update worker already tried this transaction. Never repeat a declined UAC prompt on relaunch.
    $alreadyTried = Get-Variable -Name KianaAttemptedPackage -ValueOnly -ErrorAction SilentlyContinue
    if ($target -and $alreadyTried -ceq $target) {
      Write-Host 'Store update already attempted. Restoring the current registration.'
    } elseif ($target) {
      try { Repair-KianaStoreUpdate $current $target }
      catch { Write-Warning ("商店更新未完成："+$_.Exception.Message) }
    } elseif ($reason -ne 'uiAccess') { throw }

    # Verify the actual registration even on cancellation or a nonzero exit.
    $after = Get-DreamSkinCodexInstall
    if ($after.PackageFamilyName -ne $current.PackageFamilyName -or $after.SignatureKind -ne 'Store' -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw '检测到应用状态变化，已停止重试。' }
    if ($after.PackageFullName -eq $current.PackageFullName) {
      if ($target -and (Test-KianaClientBusy $current.PackageRoot)) { throw '同包任务正在运行，稍后可再试。' }
      Write-Host "更新未应用，尝试恢复当前版本 $($current.Version)。"
      Add-AppxPackage -Register -MainPackage $current.PackageFullName -ErrorAction Stop
    } elseif ($after.PackageFullName -cne $target) {
      throw '商店包版本发生变化，请重新检查联动。'
    } else { Write-Host "商店更新已注册，版本 $($after.Version)。" }
    if ((Get-DreamSkinCodexAppUserModelId -Codex $after) -cne $appId -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw '主入口已改变或应用已启动，已停止重试。' }
    $launchedPid = [KianaSmooth.AppActivation]::Start($appId,$argumentLine)
  }
  Write-Host "Windows 应用激活已返回，进程 ID：$launchedPid"
}
