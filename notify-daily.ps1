#requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Login','Failure','Clear')][string] $Kind,
    [Parameter(Mandatory)][ValidatePattern('\A[0-9]{4}-[0-9]{2}-[0-9]{2}\z')][string] $GameDay,
    [Parameter(Mandatory)][ValidatePattern('\A(?:[0-9]+|unconfigured)\z')][string] $Instance,
    [string] $Ticket,
    [switch] $FallbackShown,
    [ValidateSet('Config','Maa','Emulator','Game','Home','StartUp','Tasks','Resources','Shutdown','Device',
                 'Fight','Recruit','Infrast','Mall','Award','Visit')][string] $Stage = 'Tasks'
)

$ErrorActionPreference = 'Stop'
$appId = 'MaaAutomatesDailies.Launcher'
$launcher = Join-Path (Split-Path -Parent $PSScriptRoot) 'MaaAutomatesDailies.exe'
$route = Get-Item -LiteralPath 'HKCU:\Software\Classes\maaautomatesdailies\shell\open\command' -ErrorAction SilentlyContinue
if (!$route -or $route.GetValue('') -ine ('"{0}" --from-notification' -f $launcher)) {
    [Console]::Error.WriteLine('This installation has no registered notification identity.')
    exit 3
}
[void][Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType=WindowsRuntime]
# A short opaque group fits the Windows notification history and isolates instances.
$hash = [Security.Cryptography.SHA256]::Create()
try {
    $bytes = [Text.Encoding]::UTF8.GetBytes($GameDay + '/' + $Instance.TrimStart('0'))
    $group = [BitConverter]::ToString($hash.ComputeHash($bytes), 0, 8).Replace('-', '')
} finally { $hash.Dispose() }
if ($Kind -eq 'Clear') {
    [Windows.UI.Notifications.ToastNotificationManager]::History.RemoveGroup($group, $appId)
    return
}
$launch = 'maaautomatesdailies:open'
$expires = [DateTimeOffset]::Now.AddDays(1)
$manualFallback = $false
if ($Kind -eq 'Login') {
    $title = '明日方舟日常需要登录'
    $body = '请在 MuMu 中登录明日方舟并进入游戏首页，然后在启动器中点击「运行日常」。'
    if ($Ticket) {
        $day = [datetime]::MinValue
        if ($Ticket -cnotmatch '\A[0-9a-f]{32}\z' -or $Instance -cnotmatch '\A(?:0|[1-9][0-9]{0,8})\z' -or
            ![datetime]::TryParseExact($GameDay, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture,
                                      [Globalization.DateTimeStyles]::None, [ref]$day)) {
            throw 'Invalid login notification ticket or target.'
        }
        # The game day labelled by GameDay ends the following day at 04:00 UTC+8.
        $expires = [DateTimeOffset]::new($day.AddDays(1).AddHours(4), [TimeSpan]::FromHours(8))
        $loginRoute = Get-Item -LiteralPath 'HKCU:\Software\Classes\maaautomatesdailies-login\shell\open\command' -ErrorAction SilentlyContinue
        if ($loginRoute -and $loginRoute.GetValue('') -ieq ('"{0}" --resume-notification "%1"' -f $launcher)) {
            $launch = "maaautomatesdailies-login:resume/$GameDay/$Instance/$Ticket"
            if ($Stage -eq 'Home') {
                $title = '仍在等待明日方舟首页'
                $body = "点击可再次打开 MuMu 实例 $Instance，继续等候 30 分钟。已登录时请收起公告，或切换到日间主题。"
            } else {
                $body = "点击打开 MuMu 实例 $Instance。在游戏里完成登录或验证，收起公告并停在首页，日常会自动继续。"
            }
        } else {
            if ($FallbackShown) { exit 4 }
            $manualFallback = $true
        }
    }
} else {
    $title = if ($Stage -eq 'Shutdown') { '模拟器未能正常关闭' } else { '明日方舟日常未完成' }
    $body = switch ($Stage) {
        Config    { '无法读取运行配置。请打开启动器，在高级设置中确认安装目录和 MuMu 实例。' }
        Maa       { 'MAA 更新或准备失败。请检查网络连接，并确认 MAA 已结束其他任务。' }
        Emulator  { '无法启动或连接 MuMu。请确认所选实例能正常开机。' }
        Device    { '已重试目标实例，截图或连接仍不可用。请检查 MuMu，在启动器的「近七天记录」中查看进度。' }
        Game      { '无法安装或更新明日方舟。请检查模拟器的网络和存储空间。' }
        Home      { '无法识别游戏首页。请检查 MAA 资源，切换到游戏的日间主题后，可从启动器继续日常。' }
        StartUp   { '未进入游戏首页。请在 MuMu 中检查登录、维护公告和资源下载进度。' }
        Tasks     { 'MAA 未能跑完任务。请在 MuMu 中确认游戏画面，再从启动器重试。' }
        Resources { '未能确认游戏资源版本。请在 MuMu 中完成资源下载，再回到游戏首页。' }
        Shutdown  { '日常已完成。请检查对应的 MuMu 实例，必要时手动关闭。' }
        Fight     { '作战未完成。请确认关卡已解锁并支持代理指挥。' }
        Recruit   { '公开招募未完成。请在招募界面查看可用栏位和招募许可。' }
        Infrast   { '基建任务未完成。请查看基建界面，确认设施可正常进入。' }
        Mall      { '信用商店任务未完成。请查看商店界面，再从启动器重试。' }
        Award     { '奖励领取未完成。请查看任务奖励页面，再从启动器重试。' }
        Visit     { '好友访问未完成。请查看好友界面，再从启动器重试。' }
    }
}

[void][Windows.UI.Notifications.ToastNotification, Windows.UI.Notifications, ContentType=WindowsRuntime]
[void][Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType=WindowsRuntime]
$notifier = [Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($appId)
try { $setting = $notifier.get_Setting() }
catch {
    # Windows creates the user notification record on this app's first Show.
    if ($_.Exception.GetBaseException().HResult -ne -2147023728) { throw } # ERROR_NOT_FOUND
    $setting = $null
}
if ($null -ne $setting -and $setting -ne 'Enabled') {
    [Console]::Error.WriteLine("Windows notification setting: $setting")
    exit 2
}
$xml = [Windows.Data.Xml.Dom.XmlDocument]::new()
$xml.LoadXml('<toast activationType="protocol"><visual><binding template="ToastGeneric"><text/><text/></binding></visual></toast>')
$xml.DocumentElement.SetAttribute('launch', $launch)
$lines = $xml.GetElementsByTagName('text')
[void]$lines.Item(0).AppendChild($xml.CreateTextNode($title))
[void]$lines.Item(1).AppendChild($xml.CreateTextNode($body))
$toast = [Windows.UI.Notifications.ToastNotification]::new($xml)
$toast.Group = $group
$toast.Tag = if ($Kind -eq 'Login') { 'Login' } else { 'Fail-' + $Stage }
$toast.ExpirationTime = $expires
$notifier.Show($toast)
if ($null -eq $setting -and $notifier.get_Setting() -ne 'Enabled') { exit 2 }
if ($manualFallback) { exit 4 }
