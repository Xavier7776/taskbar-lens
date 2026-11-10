$ErrorActionPreference='Stop'
$testRoot=$PSScriptRoot
$projectRoot=Split-Path $testRoot -Parent
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$testOutput=Join-Path $testRoot 'out'
New-Item -ItemType Directory -Path $testOutput -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'bin\StatsWindows.exe') -Destination $testOutput
$testExecutable=Join-Path $testOutput 'StatsWindows.IpcTests.exe'
& (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 ('/out:'+$testExecutable) ('/reference:'+(Join-Path $testOutput 'StatsWindows.exe')) ('/reference:'+(Join-Path $framework 'System.Core.dll')) (Join-Path $testRoot 'ThermalIpcTests.cs')
if($LASTEXITCODE -ne 0){throw 'IPC test compilation failed'}
$testResult=& $testExecutable
if($LASTEXITCODE -ne 0){throw 'IPC integration test failed'}
$testResult | Set-Content -LiteralPath (Join-Path $projectRoot 'reference\ipc-test-result.json') -Encoding utf8
$testResult
