$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$output = Join-Path $PSScriptRoot 'out\sensors'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$app = Join-Path $output 'StatsWindows.exe'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '..\bin\StatsWindows.exe') -Destination $app
$test = Join-Path $output 'StatsWindows.SensorTests.exe'
& (Join-Path $framework 'csc.exe') /nologo /platform:x64 ('/out:'+$test) ('/reference:'+$app) (Join-Path $PSScriptRoot 'SensorTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Sensor test compilation failed' }
& $test
if ($LASTEXITCODE -ne 0) { throw 'Sensor tests failed' }
