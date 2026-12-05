#requires -Version 5.1
[CmdletBinding(SupportsShouldProcess)]
param(
    [string] $PythonPath,
    [ValidatePattern('^[^\\/:*?"<>|]+$')]
    [string] $TaskName = 'MAA-Arknights-Daily',
    [string] $DailyTime,
    [ValidateSet('Logon','Daily')]
    [string] $ScheduleMode,
    [switch] $WakeToRun,
    [switch] $UnregisterThisInstallation
)

$ErrorActionPreference = 'Stop'
$root = (Get-Item -LiteralPath $PSScriptRoot).FullName
$entry = Join-Path $root 'run_daily.py'
$arguments = '-B -X utf8 "' + $entry + '"'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$userSid = $identity.User.Value

function Get-TaskUserSid($Task) {
    $id = $Task.Principal.UserId
    if ($id -and $id -notmatch '^S-\d-') {
        return ([Security.Principal.NTAccount]::new($id)).Translate(
            [Security.Principal.SecurityIdentifier]).Value
    }
    return $id
}

if ($UnregisterThisInstallation) {
    # A different checkout may have taken over the schedule since this app was installed.
    $task = Get-ScheduledTask -TaskPath '\' -TaskName $TaskName -ErrorAction SilentlyContinue |
        Where-Object { $_.TaskName -eq $TaskName }
    if (!$task) { return }
    $actions = @($task.Actions)
    $bundledPython = Join-Path (Split-Path -Parent $root) 'runtime\pythonw.exe'
    if ($actions.Count -eq 1 -and $actions[0].WorkingDirectory -ieq $root -and
        $actions[0].Execute -ieq $bundledPython -and $actions[0].Arguments -ceq $arguments -and
        (Get-TaskUserSid $task) -eq $userSid -and $PSCmdlet.ShouldProcess("\$TaskName", 'Unregister this installation')) {
        Unregister-ScheduledTask -InputObject $task -Confirm:$false
    }
    return
}

if (!(Test-Path -LiteralPath $entry -PathType Leaf)) { throw "Daily runner missing: $entry" }
$timeError = 'Daily time must be a 24-hour HH:mm string between 00:00 and 23:59, for example 08:05.'
$configObj = $null
$configPath = Join-Path $root 'config.local.json'
if (Test-Path -LiteralPath $configPath -PathType Leaf) {
    try {
        $configText = Get-Content -Raw -Encoding UTF8 -LiteralPath $configPath
        $configObj = ConvertFrom-Json -InputObject $configText -ErrorAction Stop
    } catch {
        if (-not $PSBoundParameters.ContainsKey('DailyTime') -or -not $PSBoundParameters.ContainsKey('ScheduleMode')) {
            throw 'Could not read config.local.json. Use a valid UTF-8 JSON object.'
        }
    }
    if ($null -ne $configObj -and ($configObj -isnot [pscustomobject] -or !$configText.TrimStart().StartsWith('{'))) {
        throw 'config.local.json must contain a JSON object.'
    }
}
if (-not $PSBoundParameters.ContainsKey('ScheduleMode')) {
    $ScheduleMode = 'Daily'
    if ($null -ne $configObj) {
        $modeProp = $configObj.PSObject.Properties['schedule_mode']
        if ($null -ne $modeProp -and $modeProp.Value -is [string] -and $modeProp.Value.Trim().ToLowerInvariant() -eq 'logon') {
            $ScheduleMode = 'Logon'
        }
    }
}
if (-not $PSBoundParameters.ContainsKey('DailyTime')) {
    $DailyTime = '12:30'
    if ($null -ne $configObj) {
        $setting = $configObj.PSObject.Properties['daily_time']
        if ($null -ne $setting) {
            if ($setting.Value -isnot [string]) { throw $timeError }
            $DailyTime = $setting.Value
        }
    }
}
if ($DailyTime -notmatch '\A(?:[01][0-9]|2[0-3]):[0-5][0-9]\z') { throw $timeError }
$triggerAt = [DateTime]::Today.AddHours([int]$DailyTime.Substring(0, 2)).AddMinutes([int]$DailyTime.Substring(3, 2))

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

$description = 'Update Arknights and MAA and run the daily routine.'
$legacyDescription = '启动 MuMu，核对并更新明日方舟和 MAA，再完成当日任务。'
$existing = Get-ScheduledTask | Where-Object { $_.TaskPath -eq '\' -and $_.TaskName -eq $TaskName }
if ($existing) {
    $priorUser = Get-TaskUserSid $existing
    $priorActions = @($existing.Actions)
    $conflict = "Task '$TaskName' could not be identified as this user's MaaAutomatesDailies task. Choose a different -TaskName."
    if ($priorUser -ne $userSid -or $priorActions.Count -ne 1) {
        throw $conflict
    }
    $priorAction = $priorActions[0]
    $priorRoot = $priorAction.WorkingDirectory
    if (!$priorRoot -or ![IO.Path]::IsPathRooted($priorRoot) -or
        ![IO.Path]::IsPathRooted($priorAction.Execute) -or
        [IO.Path]::GetFileName($priorAction.Execute) -ine 'pythonw.exe' -or
        $priorAction.Arguments -cne ('-B -X utf8 "' + (Join-Path $priorRoot 'run_daily.py') + '"')) {
        throw $conflict
    }
    if ($priorRoot -ine $root) {
        if (@($description, $legacyDescription) -cnotcontains $existing.Description) { throw $conflict }
        foreach ($marker in @('run_daily.py', 'maa_run.py', 'maa_update.py', 'register-task.ps1')) {
            if (!(Test-Path -LiteralPath (Join-Path $priorRoot $marker) -PathType Leaf)) { throw $conflict }
        }
    }
}

if ($ScheduleMode -eq 'Logon') {
    $logonTrigger = New-ScheduledTaskTrigger -AtLogOn -User $userSid
    $logonTrigger.Delay = 'PT5M'
    $fallbackAt = [DateTime]::Today.AddHours(12).AddMinutes(30)
    $fallbackTrigger = New-ScheduledTaskTrigger -Daily -At $fallbackAt
    $fallbackTrigger.StartBoundary = $fallbackAt.ToString("yyyy-MM-dd'T'HH:mm:ss", [Globalization.CultureInfo]::InvariantCulture)
    $triggers = @($logonTrigger, $fallbackTrigger)
    $summaryText = "at logon (5 min delay) with 12:30 daily fallback"
} else {
    $dailyTrigger = New-ScheduledTaskTrigger -Daily -At $triggerAt
    # A timezone-free task boundary follows the Windows local clock after timezone changes.
    $dailyTrigger.StartBoundary = $triggerAt.ToString("yyyy-MM-dd'T'HH:mm:ss", [Globalization.CultureInfo]::InvariantCulture)
    $triggers = @($dailyTrigger)
    $summaryText = "daily at $DailyTime local time"
}
if ($PSBoundParameters.ContainsKey('WakeToRun')) {
    $wake = [bool]$WakeToRun
} elseif ($null -ne $configObj -and $null -ne $configObj.PSObject.Properties['wake_to_run']) {
    $wake = [bool]$configObj.PSObject.Properties['wake_to_run'].Value
} else {
    $wake = [bool]($existing -and $existing.Settings.WakeToRun)
}
$plan = @{
    TaskPath = '\'
    TaskName = $TaskName
    Action = New-ScheduledTaskAction -Execute $pythonw -Argument $arguments -WorkingDirectory $root
    Trigger = $triggers
    Principal = New-ScheduledTaskPrincipal -UserId $userSid -LogonType Interactive -RunLevel Limited
    Settings = New-ScheduledTaskSettingsSet -WakeToRun:$wake -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -RestartCount 2 -RestartInterval (New-TimeSpan -Minutes 15) -ExecutionTimeLimit (New-TimeSpan -Hours 5) -MultipleInstances IgnoreNew
}

if ($PSCmdlet.ShouldProcess("\$TaskName", "Schedule $pythonw $arguments $summaryText")) {
    Register-ScheduledTask @plan -Description $description -Force:([bool]$existing) | Out-Null
    Write-Output "Scheduled '\$TaskName' $summaryText when the current Windows user is logged in."
}
