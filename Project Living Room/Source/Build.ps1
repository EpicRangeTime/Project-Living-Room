param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$Cmake = 'cmake',
    [string]$Ninja = 'ninja',
    [string]$Clang = 'x86_64-w64-mingw32-clang',
    [string]$ClangXX = 'x86_64-w64-mingw32-clang++'
)

$ErrorActionPreference = 'Stop'

function Invoke-BuildTool([string]$Tool, [string[]]$Arguments) {
    & $Tool @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Tool exited with code $LASTEXITCODE"
    }
}

$project = Split-Path $PSScriptRoot
$solution = Join-Path (Split-Path $project) 'Project Living Room.slnx'
$archive = Join-Path $project 'Resources\mGBA-source.zip'
$objectRoot = Join-Path $PSScriptRoot 'obj'
$sourceCache = Join-Path $objectRoot "source-$((Get-FileHash -LiteralPath $archive).Hash.Substring(0, 16))"
$nativeBuild = Join-Path $sourceCache 'build'
$coreSource = Join-Path $sourceCache 'mgba'
$playerOutput = Join-Path $objectRoot 'player'
$sdlRelease = 'SDL3-3.4.22'
$sdlArchive = Join-Path $project "Build Resources\$sdlRelease.zip"
$sdlCache = Join-Path $objectRoot "sdl-$((Get-FileHash -LiteralPath $sdlArchive).Hash.Substring(0, 16))"
$sdlSource = Join-Path $sdlCache $sdlRelease

if (!(Test-Path -LiteralPath (Join-Path $coreSource 'CMakeLists.txt'))) {
    Expand-Archive -LiteralPath $archive -DestinationPath $sourceCache -Force
}
if (!(Test-Path -LiteralPath (Join-Path $sdlSource 'CMakeLists.txt'))) {
    Expand-Archive -LiteralPath $sdlArchive -DestinationPath $sdlCache -Force
}

$cmakePath = (Get-Command $Cmake -CommandType Application).Source
$ninjaPath = (Get-Command $Ninja -CommandType Application).Source
$clangPath = (Get-Command $Clang -CommandType Application).Source
$clangXXPath = (Get-Command $ClangXX -CommandType Application).Source
Invoke-BuildTool $cmakePath @(
    '-S', (Join-Path $PSScriptRoot 'Player'), '-B', $nativeBuild, '-G', 'Ninja',
    "-DCMAKE_MAKE_PROGRAM=$ninjaPath", "-DCMAKE_C_COMPILER=$clangPath",
    "-DCMAKE_CXX_COMPILER=$clangXXPath", '-DCMAKE_BUILD_TYPE=Release',
    "-DMGBA_SOURCE_DIR=$coreSource", "-DSDL_SOURCE_DIR=$sdlSource"
)
Invoke-BuildTool $cmakePath @('--build', $nativeBuild, '--target', 'mgba-player')

New-Item -ItemType Directory -Path $playerOutput -Force | Out-Null
$player = Join-Path $playerOutput 'mgba-player.exe'
$catalog = Join-Path $playerOutput 'mgba-options.tsv'
Copy-Item -LiteralPath (Join-Path $nativeBuild 'mgba-player.exe') -Destination $player
$process = Start-Process -FilePath $player -ArgumentList @('--options', ('"{0}"' -f $catalog)) -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode -ne 0) {
    throw "mGBA option catalog generation exited with code $($process.ExitCode)"
}

Invoke-BuildTool 'dotnet' @('build', $solution, '--configuration', $Configuration)
