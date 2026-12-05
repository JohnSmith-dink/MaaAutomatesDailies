"""Exercise the native Windows protocol entry point without opening a window or playing."""

import json
import os
from pathlib import Path
import subprocess
import tempfile
import time
import unittest


@unittest.skipUnless(os.name == "nt", "Windows protocol handler")
class LoginActivationTests(unittest.TestCase):
    def test_only_an_exact_ticket_is_forwarded_without_opening_the_launcher(self):
        win_dir = Path(__file__).resolve().parents[1] / "windows"
        sources = sorted(win_dir.glob("*.cs"))
        fx = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
        compiler = fx / "csc.exe"
        wpf = fx / "WPF"
        with tempfile.TemporaryDirectory(prefix="maa login protocol ") as directory:
            root = Path(directory)
            app = root / "app"
            app.mkdir()
            exe = root / "MaaAutomatesDailies.exe"
            subprocess.run(
                [compiler, "/nologo", "/target:winexe", "/platform:x64", "/codepage:65001", f"/out:{exe}",
                 f"/win32icon:{win_dir / 'mad.ico'}", f"/win32manifest:{win_dir / 'app.manifest'}",
                 "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Xaml.dll",
                 "/reference:System.Web.Extensions.dll",
                 f"/reference:{wpf / 'PresentationFramework.dll'}",
                 f"/reference:{wpf / 'PresentationCore.dll'}",
                 f"/reference:{wpf / 'WindowsBase.dll'}", *sources],
                check=True, capture_output=True, timeout=30,
            )
            (app / "launcher-update.ps1").write_text("""
param($Mode, $ParentId, $GameDay, $Instance, $Ticket)
$values = @($Mode, $GameDay, $Instance, $Ticket)
[IO.File]::AppendAllText((Join-Path $PSScriptRoot 'received'), (ConvertTo-Json -Compress $values) + [Environment]::NewLine)
""", encoding="ascii")
            ticket = "0123456789abcdef" * 2
            base = "maaautomatesdailies-login:resume/"
            valid = base + "2028-02-29/0/" + ticket

            def activate(*arguments):
                subprocess.run([exe, "--resume-notification", *arguments], check=True, timeout=5)

            activate(valid)  # A portable copy has no installation identity.
            (root / ".installed").touch()
            for uri in [
                valid.replace("2028-02-29", "2027-02-29"), valid.replace("/0/", "/08/"),
                valid.replace("/0/", "/1000000000/"), valid.replace("/0/", "/-1/"),
                valid.replace(ticket, ticket.upper()), valid.replace(ticket, ticket[:-1]),
                valid + "?extra=1", valid + "\n", valid.replace("/0/", "/%30/"),
                valid.replace(":resume/", "://resume/"), valid.replace("maaautomatesdailies-login", "file"),
            ]:
                activate(uri)
            activate(valid, "extra-argument")
            activate()
            activate(valid)
            received = app / "received"
            deadline = time.monotonic() + 8
            while not (received.exists() and received.stat().st_size) and time.monotonic() < deadline:
                time.sleep(0.05)
            self.assertEqual([json.loads(line) for line in received.read_text().splitlines()],
                             [["ResumeLogin", "2028-02-29", "0", ticket]])
