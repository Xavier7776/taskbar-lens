param([string]$ApplicationPath)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
if(-not $ApplicationPath){$ApplicationPath=Join-Path $projectRoot 'bin\StatsWindows.exe'}
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$testOutput=Join-Path $PSScriptRoot 'out\ui'
New-Item -ItemType Directory -Path $testOutput -Force | Out-Null
Copy-Item -LiteralPath $ApplicationPath -Destination (Join-Path $testOutput 'StatsWindows.exe')
$testExecutable=Join-Path $testOutput 'StatsWindows.UiTests.exe'
$arguments=@('/nologo','/debug:pdbonly','/target:exe','/platform:x64',('/out:'+$testExecutable),('/reference:'+(Join-Path $testOutput 'StatsWindows.exe')))
foreach($reference in @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll')){$arguments+='/reference:'+(Join-Path $framework $reference)}
$arguments+=Join-Path $PSScriptRoot 'PopupLifecycleTests.cs'
& (Join-Path $framework 'csc.exe') $arguments
if($LASTEXITCODE -ne 0){throw 'UI test compilation failed'}
$testResult=& $testExecutable
if($LASTEXITCODE -ne 0){throw 'UI integration test failed'}
$testResult | Set-Content -LiteralPath (Join-Path $projectRoot 'reference\ui-test-result.json') -Encoding utf8
$testResult
