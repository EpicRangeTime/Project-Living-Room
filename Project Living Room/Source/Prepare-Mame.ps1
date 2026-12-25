param(
    [string]$ArchiveDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$cores = @(
    @{ Revision = '289'; Version = '0.289'; File = 'mame_libretro.dll'; Sha256 = 'AAF45B2CE634467B513672D87CCDB89904C90BEEF6AD813A7B9C95603DB495E6' }
    @{ Revision = '174'; Version = '0.174'; File = 'mame2016_libretro.dll'; Sha256 = '2BB34B32BD5C9C62DDEFA6D2DC115EC6E2B53ECE24CB4F28A249B66F6EDF975B' }
    @{ Revision = '2003-plus'; Version = '2003-Plus b713018'; File = 'mame2003_plus_libretro.dll'; Sha256 = 'A85F185E55778DECC0ABDEF98396CB07DE59468E03A567C2B380BF16016C1F0D' }
)
$destination = Join-Path (Split-Path $PSScriptRoot) 'Build Resources\Mame'
$buildbot = 'https://buildbot.libretro.com/nightly/windows/x86_64/latest'
$localArchives = Join-Path $destination 'Archives'
New-Item -ItemType Directory -Path $destination -Force | Out-Null

foreach ($core in $cores) {
    $archiveName = $core.File + '.zip'
    $download = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString() + '.zip')
    $output = Join-Path $destination ('mame-' + $core.Revision + '.dll')
    $staging = $output + '.' + [Guid]::NewGuid().ToString() + '.tmp'
    try {
        if ($ArchiveDirectory) {
            $archive = Join-Path $ArchiveDirectory $archiveName
        } else {
            $archive = Join-Path $localArchives $archiveName
            if (!(Test-Path -LiteralPath $archive)) {
                $archive = $download
                Invoke-WebRequest -Uri "$buildbot/$archiveName" -OutFile $archive -UseBasicParsing
            }
        }

        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $core.Sha256) {
            throw "$archiveName does not match the pinned MAME $($core.Version) build. Use -ArchiveDirectory with the matching core ZIPs."
        }

        $zip = [IO.Compression.ZipFile]::OpenRead($archive)
        try {
            $entry = $zip.GetEntry($core.File)
            if ($null -eq $entry) {
                throw "$archiveName is missing $($core.File)."
            }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $staging)
        } finally {
            $zip.Dispose()
        }
        Move-Item -LiteralPath $staging -Destination $output -Force
        Write-Host "Installed MAME $($core.Version)."
    } finally {
        foreach ($temporary in $download, $staging) {
            if (Test-Path -LiteralPath $temporary) {
                Remove-Item -LiteralPath $temporary -Force
            }
        }
    }
}

