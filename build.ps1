param([switch]$Run, [switch]$Test, [string]$OutputDirectory='bin')
$ErrorActionPreference = 'Stop'
$taskRoot = $PSScriptRoot
$frameworkPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compilerPath = Join-Path $frameworkPath 'csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath)) { throw '.NET Framework 4.8 is required (included with Windows 10/11).' }
$outputPath = if([IO.Path]::IsPathRooted($OutputDirectory)){$OutputDirectory}else{Join-Path $taskRoot $OutputDirectory}
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $taskRoot 'assets\Stats.ico'))) { & (Join-Path $taskRoot 'tools\generate-icon.ps1') }
$references = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Management.dll','System.Runtime.Serialization.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationClient.dll','WPF\UIAutomationTypes.dll')
$arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/utf8output',('/win32manifest:' + (Join-Path $taskRoot 'app.manifest')),('/out:' + (Join-Path $outputPath 'StatsWindows.exe')))
$arguments += '/win32icon:' + (Join-Path $taskRoot 'assets\Stats.ico')
foreach ($reference in $references) { $arguments += '/reference:' + (Join-Path $frameworkPath $reference) }
$arguments += Get-ChildItem -LiteralPath (Join-Path $taskRoot 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }
& $compilerPath $arguments
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $taskRoot 'README.md') -Destination $outputPath
Copy-Item -LiteralPath (Join-Path $taskRoot 'LICENSE') -Destination $outputPath
$upstreamLicense=Join-Path $taskRoot 'upstream\LICENSE'
if (-not (Test-Path -LiteralPath $upstreamLicense)) { $upstreamLicense=Join-Path $taskRoot 'licenses\Stats-MIT.txt' }
Copy-Item -LiteralPath $upstreamLicense -Destination (Join-Path $outputPath 'LICENSE-Stats.txt')
Write-Output "Built: $(Join-Path $outputPath 'StatsWindows.exe')"
if ($Test) {
    $testProcess = Start-Process -FilePath (Join-Path $outputPath 'StatsWindows.exe') -ArgumentList '--self-test' -PassThru -Wait -WindowStyle Hidden
    Get-Content -LiteralPath (Join-Path $outputPath 'self-test.json')
    if ($testProcess.ExitCode -ne 0) { throw "Self-test failed with exit code $($testProcess.ExitCode)" }
}
if ($Run) { Start-Process -FilePath (Join-Path $outputPath 'StatsWindows.exe') -WindowStyle Hidden }
