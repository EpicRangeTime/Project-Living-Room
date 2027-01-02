param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$Cmake = 'cmake',
    [string]$Ninja = 'ninja',
    [string]$Clang = 'x86_64-w64-mingw32-clang',
    [string]$ClangXX = 'x86_64-w64-mingw32-clang++',
    [string]$ReleaseVersion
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
$nestopiaArchive = Join-Path $project 'Resources\Nestopia-source.zip'
$nestopiaCache = Join-Path $objectRoot "nestopia-$((Get-FileHash -LiteralPath $nestopiaArchive).Hash.Substring(0, 16))"
$nestopiaSource = Join-Path $nestopiaCache 'nestopia'
$snes9xArchive = Join-Path $project 'Resources\Snes9x-source.zip'
$snes9xCache = Join-Path $objectRoot "snes9x-$((Get-FileHash -LiteralPath $snes9xArchive).Hash.Substring(0, 16))"
$snes9xSource = Join-Path $snes9xCache 'snes9x'
$stellaArchive = Join-Path $project 'Resources\Stella-source.zip'
$stellaCache = Join-Path $objectRoot "stella-$((Get-FileHash -LiteralPath $stellaArchive).Hash.Substring(0, 16))"
$stellaSource = Join-Path $stellaCache 'stella'
$pceArchive = Join-Path $project 'Resources\BeetlePCE-source.zip'
$pceCache = Join-Path $objectRoot "beetle-pce-$((Get-FileHash -LiteralPath $pceArchive).Hash.Substring(0, 16))"
$pceSource = Join-Path $pceCache 'beetle-pce'
$pceFastArchive = Join-Path $project 'Resources\BeetlePCEFast-source.zip'
$pceFastCache = Join-Path $objectRoot "beetle-pce-fast-$((Get-FileHash -LiteralPath $pceFastArchive).Hash.Substring(0, 16))"
$pceFastSource = Join-Path $pceFastCache 'beetle-pce-fast'
$genesisArchive = Join-Path $project 'Resources\GenesisPlusGX-source.zip'
$genesisCache = Join-Path $objectRoot "genesis-plus-gx-$((Get-FileHash -LiteralPath $genesisArchive).Hash.Substring(0, 16))"
$genesisSource = Join-Path $genesisCache 'genesis-plus-gx'
$picoDriveArchive = Join-Path $project 'Resources\PicoDrive-source.zip'
$picoDriveCache = Join-Path $objectRoot "picodrive-$((Get-FileHash -LiteralPath $picoDriveArchive).Hash.Substring(0, 16))"
$picoDriveSource = Join-Path $picoDriveCache 'picodrive'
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

if (!(Test-Path -LiteralPath (Join-Path $nestopiaSource 'libretro\Makefile.common'))) {
    Expand-Archive -LiteralPath $nestopiaArchive -DestinationPath $nestopiaCache -Force
}

if (!(Test-Path -LiteralPath (Join-Path $snes9xSource 'libretro\Makefile.common'))) {
    Expand-Archive -LiteralPath $snes9xArchive -DestinationPath $snes9xCache -Force
}

if (!(Test-Path -LiteralPath (Join-Path $stellaSource 'src\os\libretro\Makefile.common'))) {
    Expand-Archive -LiteralPath $stellaArchive -DestinationPath $stellaCache -Force
}

if (!(Test-Path -LiteralPath (Join-Path $pceSource 'Makefile.common'))) {
    Expand-Archive -LiteralPath $pceArchive -DestinationPath $pceCache -Force
}
if (!(Test-Path -LiteralPath (Join-Path $pceFastSource 'Makefile.common'))) {
    Expand-Archive -LiteralPath $pceFastArchive -DestinationPath $pceFastCache -Force
}

if (!(Test-Path -LiteralPath (Join-Path $genesisSource 'libretro\Makefile.common'))) {
    Expand-Archive -LiteralPath $genesisArchive -DestinationPath $genesisCache -Force
}
if (!(Test-Path -LiteralPath (Join-Path $picoDriveSource 'platform\common\common.mak'))) {
    Expand-Archive -LiteralPath $picoDriveArchive -DestinationPath $picoDriveCache -Force
}

$cmakePath = (Get-Command $Cmake -CommandType Application -TotalCount 1).Source
$ninjaPath = (Get-Command $Ninja -CommandType Application -TotalCount 1).Source
$clangPath = (Get-Command $Clang -CommandType Application -TotalCount 1).Source
$clangXXPath = (Get-Command $ClangXX -CommandType Application -TotalCount 1).Source
Invoke-BuildTool $cmakePath @(
    '-S', (Join-Path $PSScriptRoot 'Player'), '-B', $nativeBuild, '-G', 'Ninja',
    "-DCMAKE_MAKE_PROGRAM=$ninjaPath", "-DCMAKE_C_COMPILER=$clangPath",
    "-DCMAKE_CXX_COMPILER=$clangXXPath", '-DCMAKE_BUILD_TYPE=Release',
    "-DMGBA_SOURCE_DIR=$coreSource", "-DNESTOPIA_SOURCE_DIR=$nestopiaSource", "-DSNES9X_SOURCE_DIR=$snes9xSource", "-DSTELLA_SOURCE_DIR=$stellaSource", "-DBEETLE_PCE_SOURCE_DIR=$pceSource", "-DBEETLE_PCE_FAST_SOURCE_DIR=$pceFastSource", "-DSDL_SOURCE_DIR=$sdlSource",
    "-DGENESIS_PLUS_GX_SOURCE_DIR=$genesisSource", "-DPICODRIVE_SOURCE_DIR=$picoDriveSource"
)
$cores = 'mgba', 'nestopia', 'snes9x', 'stella', 'beetle-pce', 'beetle-pce-fast', 'genesis-plus-gx', 'picodrive'
$targets = $cores | ForEach-Object { "$_-player" }
Invoke-BuildTool $cmakePath (@('--build', $nativeBuild, '--target', 'mame-player', 'disc-player', 'ruffle-player') + $targets)

New-Item -ItemType Directory -Path $playerOutput -Force | Out-Null
foreach ($core in $cores) {
    $playerName = "$core-player.exe"
    $player = Join-Path $nativeBuild $playerName
    $catalogName = "$core-options.tsv"
    $catalog = Join-Path $nativeBuild $catalogName
    $process = Start-Process -FilePath $player -ArgumentList @('--options', ('"{0}"' -f $catalog)) -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) {
        throw "$core option catalog generation exited with code $($process.ExitCode)"
    }
    Copy-Item -LiteralPath $player, $catalog -Destination $playerOutput
}

Copy-Item -LiteralPath (Join-Path $nativeBuild 'disc-player.exe'), (Join-Path $nativeBuild 'ruffle-player.exe') -Destination $playerOutput
$mamePlayer = Join-Path $nativeBuild 'mame-player.exe'
Copy-Item -LiteralPath $mamePlayer -Destination $playerOutput
$mameCores = [ordered]@{ '289' = '0.289'; '174' = '0.174'; '2003-plus' = 'b713018' }
foreach ($revision in $mameCores.Keys) {
    $version = $mameCores[$revision]
    $dll = Join-Path $project "Build Resources\Mame\mame-$revision.dll"
    if (Test-Path -LiteralPath $dll) {
        $catalog = Join-Path $playerOutput "mame-$revision-options.tsv"
        $process = Start-Process -FilePath $mamePlayer -ArgumentList @(
            '--options', ('"{0}"' -f $catalog), ('"{0}"' -f $dll), $version
        ) -WindowStyle Hidden -Wait -PassThru
        if ($process.ExitCode -ne 0) {
            throw "The MAME DLL for revision $version could not be loaded or reports a different version."
        }
        if ($revision -eq '2003-plus') {
            # This core registers options only after a ROM is loaded.
            Copy-Item -LiteralPath (Join-Path $project 'Build Resources\Mame\mame-2003-plus-options.tsv') -Destination $catalog
        }
    }
}

$dotnetArguments = @('build', $solution, '--configuration', $Configuration)
if ($ReleaseVersion) {
    $dotnetArguments += "-p:Version=$ReleaseVersion"
}
Invoke-BuildTool 'dotnet' $dotnetArguments
