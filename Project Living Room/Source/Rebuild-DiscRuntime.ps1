param(
    [string]$Make = 'mingw32-make',
    [string]$Bash = 'bash',
    [int]$Jobs = 8
)

$ErrorActionPreference = 'Stop'
$resources = Join-Path (Split-Path $PSScriptRoot) 'Resources\Disc'
$archive = Join-Path $resources 'RetroArch-1.22.2-source.tar.gz'
$patch = Join-Path $resources 'RetroArch-SharedAudioSession.patch'
$runtime = Join-Path $resources 'retroarch.zip'
$intermediate = Join-Path $PSScriptRoot 'obj\disc-runtime'
New-Item -ItemType Directory -Path $intermediate -Force | Out-Null
$work = Join-Path $intermediate ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null

function Invoke-Checked([string]$Command, [string[]]$Arguments) {
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$Command exited with code $LASTEXITCODE."
    }
}

if ((Get-FileHash -LiteralPath $archive).Hash -ne '245EF18C8FA8FBD9FBB5EB25CF43E17C6AACE2F95C1ED99873CBD794012BB232') {
    throw 'The RetroArch source archive does not match the pinned release.'
}
Invoke-Checked 'tar.exe' @('-xf', $archive, '-C', $work)
$source = Join-Path $work 'RetroArch-1.22.2'

# Use a Git source directory here so git apply cannot discover the surrounding injector worktree.
Invoke-Checked 'git' @('-C', $source, 'init', '--quiet')
Invoke-Checked 'git' @('-C', $source, 'apply', $patch)
$cc = (Get-Command x86_64-w64-mingw32-clang -CommandType Application).Name
$cxx = (Get-Command x86_64-w64-mingw32-clang++ -CommandType Application).Name
$windres = (Get-Command x86_64-w64-mingw32-windres -CommandType Application).Name
$makePath = (Get-Command $Make -CommandType Application).Source
$bashPath = (Get-Command $Bash -CommandType Application).Source
Push-Location -LiteralPath $source
try {
    Invoke-Checked $bashPath @('-c', 'CC="$1" CXX="$2" WINDRES="$3" ./configure --host=x86_64-w64-mingw32 --disable-qt --disable-ffmpeg --disable-sdl2 --disable-freetype --enable-d3d11 --enable-opengl_core --enable-vulkan --enable-wasapi --enable-builtinzlib --enable-builtinglslang --enable-slang', 'configure', $cc, $cxx, $windres)
    Invoke-Checked $makePath @("-j$Jobs", 'SHELL=sh.exe', 'LDFLAGS=-static -mwindows -lwinmm -limm32')
} finally {
    Pop-Location
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$staging = Join-Path $work 'retroarch.zip'
Copy-Item -LiteralPath $runtime -Destination $staging
$zip = [IO.Compression.ZipFile]::Open($staging, [IO.Compression.ZipArchiveMode]::Update)
try {
    foreach ($entry in @($zip.Entries | Where-Object { $_.FullName -eq 'retroarch.exe' -or $_.FullName -match '^[^/]+\.dll$' })) {
        $entry.Delete()
    }
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $source 'retroarch.exe'), 'retroarch.exe') | Out-Null
} finally {
    $zip.Dispose()
}
Move-Item -LiteralPath $staging -Destination $runtime -Force

