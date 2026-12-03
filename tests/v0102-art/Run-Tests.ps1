param([string]$AppRoot)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$AppRoot) { $AppRoot = $repo }
$testId = [Guid]::NewGuid().ToString('N')
$sandbox = Join-Path $repo ('.local/tests/art-' + $testId)
$state = Join-Path $sandbox 'state'
New-Item -ItemType Directory -Path $state -Force | Out-Null
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
# The real renderer resolves assets relative to its executable. Run beside the
# build so this test can reuse the artwork while isolating all settings writes.
$runner = Join-Path $AppRoot ('ArtTest-' + $testId + '.exe')
$arguments = @('/nologo','/target:exe','/platform:x64','/utf8output',('/out:'+$runner),('/reference:'+(Join-Path $AppRoot 'KianaDesktopPet.exe')),('/win32manifest:'+(Join-Path $repo 'source/app.manifest')))
foreach ($library in @('System.dll','System.Core.dll','System.Web.Extensions.dll','System.Xaml.dll','WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll')) {
    $arguments += '/reference:' + (Join-Path $framework $library)
}
$arguments += Join-Path $PSScriptRoot 'art-tests.cs'
try {
    & (Join-Path $framework 'csc.exe') $arguments
    if ($LASTEXITCODE -ne 0) { throw 'Art tests failed to compile.' }
    & $runner $state
    if ($LASTEXITCODE -ne 0) { throw 'Art tests failed.' }
} finally {
    if (Test-Path -LiteralPath $runner -PathType Leaf) { Remove-Item -LiteralPath $runner -Force }
}
