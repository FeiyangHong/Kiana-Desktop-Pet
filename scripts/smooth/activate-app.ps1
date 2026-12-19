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
  try {
    $launchedPid = [KianaSmooth.AppActivation]::Start($appId,$argumentLine)
  } catch {
    # A deferred Store update can fail while Windows activates the app.
    # Re-register only the same signed package for this user, without forcing shutdown.
    $failure = $_.Exception.GetBaseException()
    if ($failure.Message -notmatch '\bwindows\.uiAccess\b' -or $failure.Message -notmatch '\b0x80070005\b' -or
        $Codex.SignatureKind -ne 'Store' -or
        $Codex.PackageFamilyName -ne 'OpenAI.Codex_2p2nqsd0c76g0' -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw }
    $current = Get-DreamSkinCodexInstall
    if ($current.PackageFullName -ne $Codex.PackageFullName -or
        $current.PackageFamilyName -ne $Codex.PackageFamilyName -or
        (Get-DreamSkinCodexAppUserModelId -Codex $current) -cne $appId -or
        (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue)) { throw }
    Write-Host "更新注册失败（windows.uiAccess 0x80070005），正在重新注册当前版本 $($current.Version) 并重试一次……"
    try {
      Add-AppxPackage -Register -MainPackage $current.PackageFullName -ErrorAction Stop
      if ((Get-DreamSkinCodexAppUserModelId -Codex $current) -cne $appId) {
        throw '注册后 ChatGPT 主入口发生变化，已停止重试。'
      }
      if (Get-Process -Name ChatGPT -ErrorAction SilentlyContinue) {
        throw 'ChatGPT 已由其他进程启动，已停止重试。'
      }
      $launchedPid = [KianaSmooth.AppActivation]::Start($appId,$argumentLine)
    } catch {
      throw "Windows 注册 ChatGPT 更新失败（windows.uiAccess 0x80070005），自动恢复未完成。请在 Microsoft Store 检查更新。详情：$($_.Exception.Message)"
    }
  }
  Write-Host "Windows 应用激活已返回，进程 ID：$launchedPid"
}
