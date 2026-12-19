param([switch]$Live)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$runtime=Join-Path $repo ('.local/version-tests-'+[guid]::NewGuid().ToString('N'))
$state=Join-Path $runtime 'state'
New-Item -ItemType Directory -Path $state -Force | Out-Null
foreach($item in 'KianaDesktopPet.exe','assets'){
 Copy-Item -LiteralPath (Join-Path $repo $item) -Destination $runtime -Recurse
}
New-Item -ItemType Directory -Path (Join-Path $runtime 'scripts') | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'scripts/smooth') -Destination (Join-Path $runtime 'scripts') -Recurse
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$exe=Join-Path $runtime 'ChatGPTVersionTests.exe'
Copy-Item -LiteralPath (Join-Path $repo 'KianaDesktopPet.exe.config') -Destination ($exe+'.config')
$arguments=@('/nologo','/target:exe','/platform:x64','/utf8output',('/out:'+$exe),('/reference:'+(Join-Path $runtime 'KianaDesktopPet.exe')),('/win32manifest:'+(Join-Path $repo 'source/app.manifest')))
foreach($reference in 'System','System.Core','System.Web.Extensions','System.Xaml','WPF/WindowsBase','WPF/PresentationCore','WPF/PresentationFramework'){
 $arguments+=('/reference:'+(Join-Path $framework ($reference+'.dll')))
}
& (Join-Path $framework 'csc.exe') $arguments (Join-Path $PSScriptRoot 'ChatGPTVersionTests.cs')
if($LASTEXITCODE -ne 0){throw 'Version test compilation failed'}
Write-Output "Test artifacts: $state"
& $exe $state $(if($Live){'live'}else{'offline'})
if($LASTEXITCODE -ne 0){throw 'Version tests failed'}
& powershell.exe -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'Update-Tests.ps1')
if($LASTEXITCODE -ne 0){throw 'Update tests failed'}
