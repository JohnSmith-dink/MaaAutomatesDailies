#requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $PythonPath,
    [ValidatePattern('^[^\\/:*?"<>|]+$')]
    [string] $TaskName = 'MAA-Arknights-Daily'
)

$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $PSScriptRoot).FullName
$entry = (Get-Item -LiteralPath (Join-Path $root 'run_daily.py')).FullName
$arguments = '-B -X utf8 "' + $entry + '"'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$userSid = $identity.User.Value

function Find-Pythonw([string] $Command, [string[]] $LauncherArgs) {
    # Output ASCII JSON so paths survive Windows PowerShell's console encoding.
    $probe = @'
import json, pathlib, sys, sysconfig
valid = (3, 10) <= sys.version_info[:2] < (4, 0) and sys.implementation.name == "cpython"
if not valid or sysconfig.get_platform() != "win-amd64":
    sys.exit(1)
path = pathlib.Path(sys._base_executable).resolve().with_name("pythonw.exe")
if not path.is_file() or not path.with_name("python.exe").is_file():
    sys.exit(1)
print(json.dumps(str(path)))
'@
    # PowerShell 5.1 and 7 quote native -c arguments differently. Both pass
    # this ASCII probe unchanged over stdin.
    try {
        $encodedPath = $probe | & $Command @LauncherArgs -I -S - 2>$null
        if ($LASTEXITCODE -eq 0 -and $encodedPath) {
            return ($encodedPath | ConvertFrom-Json)
        }
    } catch {
        Write-Verbose "Could not use $Command $LauncherArgs"
    }
}

if ($PythonPath) {
    $python = (Get-Item -LiteralPath $PythonPath).FullName
    if ([IO.Path]::GetFileName($python) -ine 'python.exe') {
        throw '-PythonPath must point to python.exe.'
    }
    $pythonw = Find-Pythonw $python @()
} else {
    $py = Get-Command py.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($py) {
        $pythonw = Find-Pythonw $py.Source @('-3.13')
        if (-not $pythonw) { $pythonw = Find-Pythonw $py.Source @('-3') }
    }
    if (-not $pythonw) {
        $python = Get-Command python.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($python) { $pythonw = Find-Pythonw $python.Source @() }
    }
}
if (-not $pythonw) {
    throw 'Install 64-bit Windows CPython 3.10+ with pythonw.exe, or pass -PythonPath C:\path\to\python.exe.'
}

$existing = Get-ScheduledTask | Where-Object { $_.TaskPath -eq '\' -and $_.TaskName -eq $TaskName }
if ($existing) {
    $priorUser = $existing.Principal.UserId
    if ($priorUser -and $priorUser -notmatch '^S-\d-') {
        $priorUser = ([Security.Principal.NTAccount]::new($priorUser)).Translate(
            [Security.Principal.SecurityIdentifier]).Value
    }
    $priorActions = @($existing.Actions)
    if ($priorUser -ne $userSid -or $priorActions.Count -ne 1 -or
        $priorActions[0].WorkingDirectory -ne $root -or $priorActions[0].Arguments -ne $arguments -or
        [IO.Path]::GetFileName($priorActions[0].Execute) -ine 'pythonw.exe') {
        throw "Task '$TaskName' belongs to another user, action, or checkout. Choose a different -TaskName."
    }
}

$plan = @{
    TaskPath = '\'
    TaskName = $TaskName
    Action = New-ScheduledTaskAction -Execute $pythonw -Argument $arguments -WorkingDirectory $root
    Trigger = New-ScheduledTaskTrigger -Daily -At ([DateTime]::Today.AddHours(12).AddMinutes(30))
    Principal = New-ScheduledTaskPrincipal -UserId $userSid -LogonType Interactive -RunLevel Limited
    Settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 2 -RestartInterval (New-TimeSpan -Minutes 15) -ExecutionTimeLimit (New-TimeSpan -Hours 5) -MultipleInstances IgnoreNew
}

if ($PSCmdlet.ShouldProcess("\$TaskName", "Schedule $pythonw $arguments daily at 12:30 local time")) {
    if ($existing) {
        Set-ScheduledTask @plan | Out-Null
    } else {
        Register-ScheduledTask @plan -Description 'Update Arknights and MAA and run the daily routine.' | Out-Null
    }
    Write-Output "Scheduled '\$TaskName' for 12:30 local time when the current Windows user is logged in."
}
