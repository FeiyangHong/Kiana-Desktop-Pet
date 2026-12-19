[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$SmoothRoot)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $SmoothRoot 'app/scripts'
# Only migrate known 1.0.3 versions. Never execute installed code.
$stock = @{
  'pet-common.ps1'   = '26B8226719B01BC9196DAA96A10168B3CED817169517083CA7A44F6E0592400B'
  'start-smooth.ps1' = 'E5A9FD66E1F09E8464B1AF253EE90A512C4B3D9CA535093A28D7D99EBA8DB572'
  'activate-app.ps1' = '291B1B1C9166AC2BEB04DA5044EC4B534C562DA03B929B7486D6709CF0BE6D53'
}
$hotfix = @{
  'pet-common.ps1'   = '9EAB188209BB81992BF71465A48D55B9A07734A3FAF2A530CB388F5C6FC59C53'
  'start-smooth.ps1' = '5885F63638F2B0A7B0BEC826FE1F0D2C804FC0073F10CB4D11A414032A1FB3C3'
  'activate-app.ps1' = '213731EBF9539DDFDD6A677852AF9AAA4EA1D6164C986BD3F4748B8FFF337B5B'
}
$changes = [ordered]@{}
$activation = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'smooth/activate-app.ps1')).Replace("`r`n","`n")
foreach ($name in 'pet-common.ps1','start-smooth.ps1','activate-app.ps1') {
  $path = Join-Path $dir $name
  $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
  $original = [IO.File]::ReadAllText($path)
  if ($name -eq 'activate-app.ps1' -and $original -ceq $activation) { continue }
  if ($hash -eq $hotfix[$name] -and $name -ne 'activate-app.ps1') { continue }
  $previous = $name -eq 'activate-app.ps1' -and $hash -in @('C5A040E0CAC931C9AF177388061811A30ADDFE06DC3864EC8B55A1965669C8FF','2F86A17E0F3C1051E8285DB9C7E3336B26371B8284376E19BDAFB87715AD6012')
  if (-not $previous -and $hash -notin @($stock[$name],$hotfix[$name])) {
    Write-Warning "保留自定义或新版平滑启动器，未修改任何脚本（$name）。"
    return
  }
  if ($name -eq 'activate-app.ps1') {
    $updated = $activation
  } else {
    if ($name -eq 'pet-common.ps1') {
      $anchor = '  if ($matches.Count -ne 1) {'
      $insert = @'
  # Store versions with a secondary Skydive entry share the same executable.
  if ($matches.Count -gt 1) {
    $matches = @($matches | Where-Object { $_.Id -ceq 'App' })
  }
'@
      $original = $original.Replace('The registered Codex package must expose exactly one app/ChatGPT.exe application entry.', 'Could not identify a unique main application for app/ChatGPT.exe.')
    } else {
      $anchor = '    $until = (Get-Date).AddSeconds(45)'
      $insert = @'
    # Successful activation may have applied a Store update and changed the EXE path.
    $activated = Get-DreamSkinCodexInstall
    if ($activated.PackageFamilyName -ne $app.PackageFamilyName) { throw 'ChatGPT 应用包身份已变更，请检查后重试。' }
    $app = $activated
'@
    }
    $newline = if ($original.Contains("`r`n")) { "`r`n" } else { "`n" }
    $updated = $original.Replace($anchor, $insert.Replace("`r`n","`n").Replace("`n",$newline) + $newline + $anchor)
  }
  $changes[$name] = @{ text=$updated; hash=$hash }
}
if ($changes.Count -eq 0) { return }
$backup = Join-Path $SmoothRoot ('repair-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $backup | Out-Null
foreach ($name in $changes.Keys) {
  $tmp = Join-Path $backup ($name + '.tmp')
  [IO.File]::WriteAllText($tmp, $changes[$name].text, [Text.UTF8Encoding]::new($true))
  if ($name -ne 'activate-app.ps1' -and (Get-FileHash -LiteralPath $tmp).Hash -ne $hotfix[$name]) {
    throw "启动脚本生成校验失败：$name"
  }
}
foreach ($name in $changes.Keys) {
  $path = Join-Path $dir $name
  if ((Get-FileHash -LiteralPath $path).Hash -ne $changes[$name].hash) { throw "启动脚本已被修改：$name" }
  [IO.File]::Replace((Join-Path $backup ($name + '.tmp')),$path,(Join-Path $backup $name))
}
Write-Output "已更新 ChatGPT 平滑启动器，原脚本备份在 $backup"
