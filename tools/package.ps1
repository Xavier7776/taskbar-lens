$ErrorActionPreference='Stop'
$projectRoot=Split-Path $PSScriptRoot -Parent
$executable=Join-Path $projectRoot 'bin\StatsWindows.exe'
$version=(Get-Item -LiteralPath $executable).VersionInfo.FileVersion -replace '\.0$',''
$distRoot=Join-Path $projectRoot 'dist'
New-Item -ItemType Directory -Path $distRoot -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Write-Archive([string]$Target,[string]$Base,[string[]]$Files){
    $stream=[IO.File]::Open($Target,[IO.FileMode]::Create)
    try{
        $zip=New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create,$false)
        try{foreach($file in $Files){
            $relative=$file.Substring($Base.TrimEnd('\').Length+1).Replace('\','/')
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$file,$relative,[IO.Compression.CompressionLevel]::Optimal)|Out-Null
        }}finally{$zip.Dispose()}
    }finally{$stream.Dispose()}
}
$runtimeFiles=@('StatsWindows.exe','README.md','LICENSE','LICENSE-Stats.txt') | ForEach-Object {Join-Path (Join-Path $projectRoot 'bin') $_}
# Include local assets and documents linked by the public README.
foreach($relative in @('docs\images\taskbar.png','docs\analysis.md','licenses\Stats-MIT.txt')){
    $destination=Join-Path $projectRoot ('bin\'+$relative)
    New-Item -ItemType Directory -Path (Split-Path $destination -Parent) -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $projectRoot $relative) -Destination $destination
    $runtimeFiles+=$destination
}
Write-Archive (Join-Path $distRoot "TaskbarLens-$version-x64.zip") (Join-Path $projectRoot 'bin') $runtimeFiles
$sourceFiles=@('README.md','PRODUCT.md','DESIGN.md','LICENSE','build.ps1','StatsWindows.csproj','app.manifest','.gitignore') | ForEach-Object {Join-Path $projectRoot $_}
foreach($directory in @('src','tools','assets','licenses','docs','tests')){
    $sourceFiles+=Get-ChildItem -LiteralPath (Join-Path $projectRoot $directory) -File -Recurse |
        Where-Object {$_.Extension -ne '.dmg' -and $_.FullName -notlike (Join-Path $projectRoot 'tests\out\*')} |
        ForEach-Object FullName
}
$sourceFiles+=Join-Path $projectRoot 'reference\README.md'
Write-Archive (Join-Path $distRoot "TaskbarLens-$version-source.zip") $projectRoot $sourceFiles
Get-Item -LiteralPath (Join-Path $distRoot "TaskbarLens-$version-x64.zip"),(Join-Path $distRoot "TaskbarLens-$version-source.zip") | Select-Object Name,Length
