# SPDX-License-Identifier: GPL-2.0-only
# Modified by the AirDows project on 2026-12-25 for the Windows release.
param([string]$Compiler)
$ErrorActionPreference='Stop'
if ($Compiler) { $Compiler=(Resolve-Path -LiteralPath $Compiler).Path }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    New-Item -ItemType Directory -Path '.work','Release' -Force | Out-Null
    python -B Build\distribution.py --snapshot
    if ($LASTEXITCODE) { throw 'Could not verify the source inputs' }
    & .\Build\native.ps1
    if (!$Compiler) {
        $zip='.work\inno-6.7.3.zip'
        if (!(Test-Path -LiteralPath $zip)) {
            Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -UseBasicParsing -OutFile $zip
        }
        if ((Get-FileHash -LiteralPath $zip).Hash -ne 'F780898E402FF80612CC8D9FCB8C6E02932BD1CB4C900FFDAA31F9341CFB49F4') { throw 'Inno Setup checksum mismatch' }
        # Windows can keep a previously used ISCC.exe locked. Reuse matching
        # files only after comparing them with the checksum-pinned package.
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $cache=[IO.Path]::GetFullPath((Join-Path $pwd '.work\compiler')) + '\'
        $archive=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $zip).Path)
        try {
            foreach ($entry in $archive.Entries) {
                if (!$entry.Name) { continue }
                $path=[IO.Path]::GetFullPath((Join-Path $cache $entry.FullName))
                if (!$path.StartsWith($cache,[StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid compiler path' }
                if (Test-Path -LiteralPath $path -PathType Leaf) {
                    $stream=$entry.Open()
                    try { $hash=(Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
                    if ((Get-FileHash -LiteralPath $path).Hash -eq $hash) { continue }
                }
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,$path,$true)
            }
        } finally { $archive.Dispose() }
        $Compiler='.work\compiler\tools\ISCC.exe'
    }
    $stage='.work\ReleaseStage'
    python -B Build\verify.py --prepare --stage
    if ($LASTEXITCODE) { throw 'Unexpected staging contents' }
    $engine="$stage\runtime\airdows-engine.exe"
    & .\Tests\adapters.ps1 -Engine $engine
    $ps="$env:windir\System32\WindowsPowerShell\v1.0\powershell.exe"
    & $ps -NoProfile -File "$stage\runtime\network.ps1" -Action Check -Tools "$stage\tools"
    if ($LASTEXITCODE) { throw 'Runtime preflight failed' }
    & .\Build\build.ps1 -TestEngine $engine
    & $Compiler /Q .\Installer\AirDows.iss
    if ($LASTEXITCODE) { throw 'Installer compilation failed' }
    python -B Build\verify.py
    if ($LASTEXITCODE) { throw 'Installer verification failed' }
    python -B Build\distribution.py
    if ($LASTEXITCODE) { throw 'Source archive or release checksum verification failed' }
    Write-Warning 'Local build only. Review Build\RELEASE-CHECKLIST.md before publishing.'
    Get-FileHash Release\AirDows-Setup-x64.exe | Format-List Hash,Path
} finally { Pop-Location }
