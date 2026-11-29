#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Gui','Scheduled','OpenWhenReady','ResumeLogin')][string] $Mode,
    [Parameter(Mandatory)][ValidateRange(1,2147483647)][int] $ParentId,
    [string] $GameDay,
    [string] $Instance,
    [string] $Ticket
)

$ErrorActionPreference = 'Stop'
$installDir = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$marker = Join-Path $installDir '.installed'
$launcher = Join-Path $installDir 'MaaAutomatesDailies.exe'
$bin = Join-Path $installDir 'runtime'
$state = Join-Path $env:LOCALAPPDATA 'MAA-Daily\launcher-updates'

if ($Mode -eq 'ResumeLogin') {
    $day = [datetime]::MinValue
    if ($GameDay -cnotmatch '\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z' -or
        ![datetime]::TryParseExact($GameDay, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture,
                                  [Globalization.DateTimeStyles]::None, [ref]$day) -or
        $Instance -cnotmatch '\A(?:0|[1-9][0-9]{0,8})\z' -or $Ticket -cnotmatch '\A[0-9a-f]{32}\z') {
        throw 'Invalid login notification arguments.'
    }
}

function Get-ProductVersion([string] $Path) {
    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($Path)
    if ($info.ProductName.Trim() -cne 'MaaAutomatesDailies') { throw 'Unexpected product name.' }
    return [version]::new($info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart)
}

function Get-RegisteredVersion {
    $entry = Get-ItemProperty -LiteralPath $uninstall -ErrorAction Stop
    if (!$entry.InstallLocation -or [IO.Path]::GetFullPath($entry.InstallLocation).TrimEnd('\') -ine $installDir) {
        throw 'The registered installation directory changed.'
    }
    return [version]$entry.DisplayVersion
}

function Write-UpdateLog([string] $Message) {
    try {
        $file = Join-Path $state 'update.log'
        if ((Test-Path -LiteralPath $file) -and (Get-Item -LiteralPath $file).Length -gt 262144) {
            [IO.File]::WriteAllText($file, '')
        }
        [IO.File]::AppendAllText($file, ('{0:u} {1}: {2}' -f [DateTime]::UtcNow, $Mode, $Message) + [Environment]::NewLine)
    } catch { }
}

function Open-Launcher {
    # Multiple clicks during a silent installation should open a single window.
    try { $opening = [IO.File]::Open((Join-Path $state 'open.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] { return }
    try {
        foreach ($p in [Diagnostics.Process]::GetProcessesByName('MaaAutomatesDailies')) {
            try {
                if (!$p.HasExited -and $p.MainModule.FileName -ieq $launcher) {
                    if ($Mode -eq 'OpenWhenReady') { [void](New-Object -ComObject WScript.Shell).AppActivate($p.Id) }
                    return
                }
            }
            catch [ComponentModel.Win32Exception] { }
            catch [InvalidOperationException] { }
            finally { $p.Dispose() }
        }
        $env:MAA_LAUNCHER_UPDATED_REOPEN = '1'
        $window = Start-Process -FilePath $launcher -WorkingDirectory $installDir -WindowStyle Normal -PassThru
        try { [void]$window.WaitForInputIdle(4000) }
        catch [InvalidOperationException] { }
        finally { $window.Dispose() }
    } finally { $opening.Dispose() }
}

# Portable packages never get the marker. Also match the current user's
# registered install directory so a copied installation cannot redirect an upgrade.
if (!(Test-Path -LiteralPath $marker -PathType Leaf)) { return }
$uninstall = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{36F9E40B-13D5-4DAC-A7DE-11A34A7311B7}_is1'
$registration = Get-ItemProperty -LiteralPath $uninstall -ErrorAction SilentlyContinue
if (!$registration.InstallLocation -or [IO.Path]::GetFullPath($registration.InstallLocation).TrimEnd('\') -ine $installDir) { return }

$parent = $null
$coordinator = $null
$lease = $null
$image = $null
$reopen = $false
try {
    # Keep the original process handle. A recycled PID must not delay installation.
    try {
        $parent = [Diagnostics.Process]::GetProcessById($ParentId)
        $null = $parent.Handle
        $expected = if ($Mode -eq 'Scheduled') { Join-Path $bin 'pythonw.exe' } else { $launcher }
        if ($parent.StartTime -gt [Diagnostics.Process]::GetCurrentProcess().StartTime -or $parent.MainModule.FileName -ine $expected) {
            $parent.Dispose()
            $parent = $null
        }
    } catch { if ($parent) { $parent.Dispose(); $parent = $null } }

    [void][IO.Directory]::CreateDirectory($state)
    if ($Mode -in 'OpenWhenReady','ResumeLogin') {
        if ($parent -and !$parent.WaitForExit(15000)) { return }
        $wait = [Diagnostics.Stopwatch]::StartNew()
        while ($wait.Elapsed.TotalMinutes -lt 5) {
            try { $lease = [IO.File]::Open($marker, 'Open', 'Read', 'Read') }
            catch [IO.IOException] { Start-Sleep -Milliseconds 500; continue }
            if ($Mode -eq 'ResumeLogin') {
                # The URI never reaches a shell or the worker. Hold the shared
                # install marker until this worker exits, including its startup.
                $start = [Diagnostics.ProcessStartInfo]::new()
                $start.FileName = Join-Path $bin 'pythonw.exe'
                $start.WorkingDirectory = $PSScriptRoot
                $start.Arguments = '-B -X utf8 "run_daily.py" --resume-login ' + $GameDay + ' ' + $Instance + ' ' + $Ticket
                $start.UseShellExecute = $false
                $start.CreateNoWindow = $true
                $start.EnvironmentVariables.Remove('MAA_LAUNCHER_GUI')
                $child = [Diagnostics.Process]::Start($start)
                try { $child.WaitForExit() } finally { $child.Dispose() }
            } else {
                Open-Launcher
            }
            return
        }
        Write-UpdateLog 'Timed out waiting for the installation to reopen.'
        return
    }
    try { $coordinator = [IO.File]::Open((Join-Path $state 'check.lock'), 'OpenOrCreate', 'ReadWrite', 'None') }
    catch [IO.IOException] { return }
    # Inno writes DisplayVersion after copying the payload. An interrupted
    # upgrade can leave the executable at the new version and registration
    # at the old version, or vice versa. Ask for a repair of that release.
    $registered = Get-RegisteredVersion
    $binaryVersion = Get-ProductVersion $launcher
    $current = if ($registered -lt $binaryVersion) { $registered } else { $binaryVersion }
    $env:PYTHONIOENCODING = 'utf-8'
    [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
    $python = Join-Path $bin 'python.exe'
    $checker = Join-Path $PSScriptRoot 'launcher_update.py'
    $result = & $python -B -X utf8 $checker --current $current.ToString()
    if ($LASTEXITCODE -ne 0) { throw 'The stable release could not be checked or verified.' }
    $offer = ConvertFrom-Json -InputObject ($result -join "`n") -ErrorAction Stop
    if (!$offer.version) { return }
    if ($offer.version -cnotmatch '\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\z' -or
        $offer.sha256 -cnotmatch '\A[0-9a-f]{64}\z') { throw 'Invalid release metadata.' }
    $target = [version]$offer.version
    if ($target -le $current -or $target -lt $binaryVersion -or $target -lt $registered) { return }
    # Build the path locally. Windows can report the same cache directory
    # using either its long name or its 8.3 alias.
    $package = Join-Path (Join-Path $state ('v' + $offer.version)) 'MaaAutomatesDailies-windows-x64.exe'

    if ($Mode -eq 'Gui' -and $parent -and !$parent.HasExited) {
        # The UI replies only when it can close without losing work. If the
        # user closes the window normally the pipe reaches EOF and stays closed.
        try {
            [Console]::Out.WriteLine('MAA_UPDATE_READY')
            [Console]::Out.Flush()
            $reopen = [Console]::In.ReadLine() -ceq 'REOPEN'
        } catch [IO.IOException] { }
    }
    if ($parent -and !$parent.WaitForExit(15000)) { return }

    # All installed GUI and daily processes hold a shared handle to the
    # marker. Take the exclusive lease before changing any installed files.
    try { $lease = [IO.File]::Open($marker, 'Open', 'Read', 'None') }
    catch [IO.IOException] { Write-UpdateLog 'Installation busy. Update deferred.'; return }
    $registered = Get-RegisteredVersion
    $binaryVersion = Get-ProductVersion $launcher
    if ($registered -gt $target -or $binaryVersion -gt $target -or
        ($registered -eq $target -and $binaryVersion -eq $target)) { return }
    # Keep the installer read-locked from verification through execution.
    $image = [IO.File]::Open($package, 'Open', 'Read', 'Read')
    $hash = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($hash.ComputeHash($image)).Replace('-', '').ToLowerInvariant() }
    finally { $hash.Dispose() }
    if ($digest -cne $offer.sha256 -or (Get-ProductVersion $package) -ne $target) {
        throw 'The installer hash or version does not match the release.'
    }
    $arguments = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /SP- /CURRENTUSER /DIR="' + $installDir + '"'
    Write-UpdateLog ("Installing {0} over {1}." -f $target, $current)
    $setup = Start-Process -FilePath $package -ArgumentList $arguments -WorkingDirectory $state -WindowStyle Hidden -Wait -PassThru
    try {
        if ($setup.ExitCode -ne 0) { throw ("Installer exited with {0}." -f $setup.ExitCode) }
    } finally { $setup.Dispose() }
    if ((Get-ProductVersion $launcher) -ne $target -or (Get-RegisteredVersion) -ne $target) {
        throw 'Installed version did not match the release.'
    }
    Write-UpdateLog ("Updated to {0}." -f $target)
    $image.Dispose()
    $image = $null
    try { [IO.File]::Delete($package) } catch [IO.IOException] { }
} catch {
    Write-UpdateLog $_.Exception.Message
} finally {
    if ($image) { $image.Dispose() }
    if ($lease) { $lease.Dispose() }
    if ($coordinator) { $coordinator.Dispose() }
    if ($parent) { $parent.Dispose() }
    if ($reopen -and (Test-Path -LiteralPath $launcher -PathType Leaf)) {
        Open-Launcher
    }
}
