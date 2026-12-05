from datetime import datetime, timedelta, timezone
from pathlib import Path
import subprocess
import unittest

import run_history

ROOT = Path(__file__).resolve().parent.parent
CST = timezone(timedelta(hours=8))


class LogonScheduleTests(unittest.TestCase):
    def test_schedule_info_parses_logon_trigger_with_1230_fallback(self):
        app = Path(r"C:\Tools\MAD\app")
        xml = f"""<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT5M</Delay>
    </LogonTrigger>
    <CalendarTrigger>
      <StartBoundary>2026-06-01T12:30:00</StartBoundary>
      <Enabled>true</Enabled>
      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
    </CalendarTrigger>
  </Triggers>
  <Settings>
    <Enabled>true</Enabled>
    <WakeToRun>false</WakeToRun>
  </Settings>
  <Actions>
    <Exec>
      <Command>C:\\Tools\\MAD\\runtime\\pythonw.exe</Command>
      <WorkingDirectory>{app}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>"""
        now = datetime(2026, 6, 1, 10, 0, 0, tzinfo=CST)
        info = run_history.schedule_info(xml, app, now)
        self.assertTrue(info["registered"])
        self.assertTrue(info["enabled"])
        self.assertEqual(info["mode"], "logon")
        self.assertEqual(info["time"], "12:30")
        self.assertEqual(info["due"], "logon")
        self.assertFalse(info["wake_to_run"])
        self.assertIn("开机后自动运行", info["status"])
        self.assertIn("12:30", info["status"])

    def test_schedule_info_parses_daily_trigger_with_wake_to_run(self):
        app = Path(r"C:\Tools\MAD\app")
        xml = f"""<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <Triggers>
    <CalendarTrigger>
      <StartBoundary>2026-06-01T12:30:00</StartBoundary>
      <Enabled>true</Enabled>
      <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
    </CalendarTrigger>
  </Triggers>
  <Settings>
    <Enabled>true</Enabled>
    <WakeToRun>true</WakeToRun>
  </Settings>
  <Actions>
    <Exec>
      <Command>C:\\Tools\\MAD\\runtime\\pythonw.exe</Command>
      <WorkingDirectory>{app}</WorkingDirectory>
    </Exec>
  </Actions>
</Task>"""
        now = datetime(2026, 6, 1, 10, 0, 0, tzinfo=CST)
        info = run_history.schedule_info(xml, app, now)
        self.assertTrue(info["registered"])
        self.assertTrue(info["enabled"])
        self.assertEqual(info["mode"], "daily")
        self.assertEqual(info["time"], "12:30")
        self.assertTrue(info["wake_to_run"])

    def test_register_task_script_syntax_and_safety_checks_preserved(self):
        script = ROOT / "register-task.ps1"
        text = script.read_text(encoding="utf-8")
        # Owner/SID & command verification must remain intact
        self.assertIn("Get-TaskUserSid", text)
        self.assertIn("UnregisterThisInstallation", text)
        self.assertIn("PT5M", text)
        self.assertIn("AddHours(12).AddMinutes(30)", text)
        # Validate PowerShell 5.1 syntax using PS parser
        ps = Path(r"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")
        if ps.is_file():
            cmd = [
                str(ps), "-NoProfile", "-NonInteractive", "-Command",
                "$err = $null; [void][System.Management.Automation.Language.Parser]::ParseFile("
                f"'{script}', [ref]$null, [ref]$err); if ($err.Count -gt 0) {{ $err | Write-Error; exit 1 }}"
            ]
            res = subprocess.run(cmd, capture_output=True, text=True, timeout=15)
            self.assertEqual(res.returncode, 0, msg=res.stderr)


if __name__ == "__main__":
    unittest.main()
