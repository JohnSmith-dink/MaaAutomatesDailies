#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')]
    [string] $Version = 'v0.1.0'
)

$ErrorActionPreference = 'Stop'
$project = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '..')).FullName
$dist = [IO.Directory]::CreateDirectory((Join-Path $project 'dist')).FullName
$downloads = [IO.Directory]::CreateDirectory((Join-Path $dist 'downloads')).FullName
$stage = [IO.Directory]::CreateDirectory((Join-Path $dist ('stage-' + [guid]::NewGuid().ToString('N')))).FullName
$product = 'MaaAutomatesDailies'
$package = Join-Path $stage $product
$app = Join-Path $package 'app'
$runtime = Join-Path $package 'runtime'
$releaseName = "$product-$Version-windows-x64.zip"
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

# https://www.python.org/downloads/release/python-31317/
# The Windows builder's detached OpenPGP signature was independently verified
# against PSF-listed fingerprint 7ED10B6531D7C8E1BC296021FC624643487034E5.
$pythonArchive = 'python-3.13.17-embed-amd64.zip'
$pythonUrl = "https://www.python.org/ftp/python/3.13.17/$pythonArchive"
$pythonSha256 = '9e35319bffedab8b36ad44d8f377cb4f1733bcec257a0b6d04d94f01486ddb38'
$cachedRuntime = Join-Path $downloads $pythonArchive
$publicFiles = @(
    'run_daily.py', 'maa_run.py', 'maa_update.py', 'maa_config.py', 'game_update.py',
    'setup_tools.py', 'register-task.ps1', 'daily_tasks.json', 'config.example.json'
)

try {
    [void][IO.Directory]::CreateDirectory($app)
    foreach ($file in $publicFiles) {
        Copy-Item -LiteralPath (Join-Path $project $file) -Destination $app
    }
    Copy-Item -LiteralPath (Join-Path $project 'README.md') -Destination $package
    $exe = Join-Path $package "$product.exe"
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /debug- /codepage:65001 "/out:$exe" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
        /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'Launcher.cs')
    if ($LASTEXITCODE -ne 0) { throw 'The Windows launcher did not compile.' }

    if (!(Test-Path -LiteralPath $cachedRuntime -PathType Leaf) -or
        (Get-FileHash -LiteralPath $cachedRuntime -Algorithm SHA256).Hash -ne $pythonSha256) {
        $download = Join-Path $stage $pythonArchive
        & curl.exe --fail --silent --show-error --location --proto '=https' --proto-redir '=https' `
            --retry 2 --connect-timeout 20 --max-time 180 --output $download $pythonUrl
        if ($LASTEXITCODE -ne 0) { throw "Could not download $pythonUrl" }
        if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $pythonSha256) {
            throw "Official Python SHA-256 did not match $pythonArchive"
        }
        Copy-Item -LiteralPath $download -Destination $cachedRuntime -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($cachedRuntime, $runtime)
    [IO.File]::WriteAllText((Join-Path $runtime 'python313._pth'),
        "python313.zip`r`n.`r`n..\app`r`n", [Text.Encoding]::ASCII)
    $python = Join-Path $runtime 'python.exe'

    $makeZip = @'
import pathlib, sys, sysconfig, zipfile

root, archive = map(pathlib.Path, sys.argv[1:3])
if sysconfig.get_platform() != "win-amd64" or sys.version_info[:3] != (3, 13, 17):
    raise SystemExit("Unexpected Python runtime version or architecture")
if not (root / "runtime/LICENSE.txt").is_file():
    raise SystemExit("Python runtime license is missing")

with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as output:
    for file in sorted(p for p in root.rglob("*") if p.is_file()):
        name = file.relative_to(root.parent).as_posix()
        header = zipfile.ZipInfo(name, date_time=(2020, 1, 1, 0, 0, 0))
        header.create_system = 0
        header.external_attr = 0x20
        output.writestr(header, file.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
'@
    $builtZip = Join-Path $stage $releaseName
    $makeZip | & $python -I -B - $package $builtZip
    if ($LASTEXITCODE -ne 0) { throw 'Release archive creation failed.' }
    $digest = (Get-FileHash -LiteralPath $builtZip -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText("$builtZip.sha256", "$digest  $releaseName`n", [Text.Encoding]::ASCII)
    foreach ($file in @($releaseName, "$releaseName.sha256")) {
        Copy-Item -LiteralPath (Join-Path $stage $file) -Destination (Join-Path $dist $file) -Force
    }
    Write-Output "$(Join-Path $dist $releaseName)  SHA-256 $digest"
} finally {
    $work = Get-Item -LiteralPath $stage
    if ($work.Parent.FullName -eq $dist -and $work.Name -match '^stage-[0-9a-f]{32}$' -and
        !($work.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $work.FullName -Recurse -Force
    }
}
