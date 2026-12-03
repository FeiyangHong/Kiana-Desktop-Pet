$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$workspace=Join-Path $repo ('.local/tests/shared-merge-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workspace -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo 'KianaDesktopPet.exe') -Destination $workspace
$framework=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$test=Join-Path $workspace 'SharedSyncTests.exe'
& (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 /utf8output ('/out:'+$test) ('/reference:'+(Join-Path $workspace 'KianaDesktopPet.exe')) ('/reference:'+(Join-Path $framework 'System.Web.Extensions.dll')) (Join-Path $PSScriptRoot 'shared-sync-tests.cs')
if($LASTEXITCODE -ne 0){throw 'Shared sync tests failed to compile.'}
& $test $workspace
if($LASTEXITCODE -ne 0){throw 'Shared sync tests failed.'}
