$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$stage=Join-Path $repo ('.local/tests/walk-regions-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'KianaDesktopPet.exe') -Destination $stage
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$runner=Join-Path $stage 'WalkBoundaryTests.exe'
$refs=@('System.Windows.Forms.dll','System.Xaml.dll','WPF/WindowsBase.dll','WPF/PresentationCore.dll','WPF/PresentationFramework.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
& (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 ('/out:'+$runner) ('/reference:'+(Join-Path $stage 'KianaDesktopPet.exe')) /reference:System.Drawing.dll /reference:System.Web.Extensions.dll @refs (Join-Path $PSScriptRoot 'WalkBoundaryTests.cs')
if($LASTEXITCODE -ne 0){throw 'Walk region test compilation failed'}
& $runner (Join-Path $stage "state")
if($LASTEXITCODE -ne 0){throw 'Walk region regression failed'}
