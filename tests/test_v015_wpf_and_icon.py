"""Verify v0.15.0 multi-size mad.ico, DPI manifest, and WPF off-screen rendering of all states."""

import os
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
WIN_DIR = ROOT / "windows"


class IconAndManifestTests(unittest.TestCase):
    def test_mad_ico_contains_all_seven_png_frames(self):
        ico_path = WIN_DIR / "mad.ico"
        self.assertTrue(ico_path.is_file(), "windows/mad.ico is missing")
        data = ico_path.read_bytes()
        reserved, kind, count = struct.unpack_from("<HHH", data, 0)
        self.assertEqual((reserved, kind, count), (0, 1, 7))
        expected_sizes = [16, 24, 32, 48, 64, 128, 256]
        found_sizes = []
        for i in range(count):
            w, h, _colors, _res, _planes, bpp, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + i * 16)
            width = 256 if w == 0 else w
            height = 256 if h == 0 else h
            self.assertEqual(width, height)
            self.assertEqual(bpp, 32)
            frame = data[offset:offset + size]
            self.assertTrue(frame.startswith(b"\x89PNG\r\n\x1a\n"), f"Frame {width}px is not PNG")
            found_sizes.append(width)
        self.assertEqual(found_sizes, expected_sizes)

    def test_app_manifest_declares_per_monitor_v2(self):
        manifest = (WIN_DIR / "app.manifest").read_text(encoding="utf-8")
        self.assertIn("true/pm", manifest)
        self.assertIn("PerMonitorV2", manifest)

    def test_installer_sets_setup_icon(self):
        iss = (WIN_DIR / "installer.iss").read_text(encoding="utf-8")
        self.assertIn("SetupIconFile=mad.ico", iss)

    def test_wpf_sources_exclude_removed_ai_sticker_elements_and_jargon(self):
        forbidden = [
            "ChamferPlate", "CN-OFFICIAL", "RHODES.AUTO", "SCHEDULE PROTOCOL",
            "PRTS //", "AUTHENTICATION REQUIRED", "执勤终端", "执勤策略",
            "清剿完成", "执勤矩阵", "轮休", "跳战",
        ]
        for cs in sorted(WIN_DIR.glob("*.cs")):
            text = cs.read_text(encoding="utf-8")
            for token in forbidden:
                self.assertNotIn(token, text, f"Forbidden token {token!r} found in {cs.name}")


@unittest.skipUnless(os.name == "nt", "WPF offscreen smoke test requires Windows")
class WpfOffscreenSmokeTests(unittest.TestCase):
    def test_wpf_launcher_compiles_and_renders_all_states_offscreen(self):
        fx = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
        compiler = fx / "csc.exe"
        wpf = fx / "WPF"
        sources = sorted(WIN_DIR.glob("*.cs"))
        self.assertGreaterEqual(len(sources), 4)
        with tempfile.TemporaryDirectory(prefix="mad_wpf_smoke_") as tmp:
            exe = Path(tmp) / "MaaAutomatesDailies.exe"
            build = subprocess.run(
                [compiler, "/nologo", "/target:winexe", "/platform:x64", "/codepage:65001", f"/out:{exe}",
                 f"/win32icon:{WIN_DIR / 'mad.ico'}", f"/win32manifest:{WIN_DIR / 'app.manifest'}",
                 "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Xaml.dll",
                 "/reference:System.Web.Extensions.dll",
                 f"/reference:{wpf / 'PresentationFramework.dll'}",
                 f"/reference:{wpf / 'PresentationCore.dll'}",
                 f"/reference:{wpf / 'WindowsBase.dll'}", *sources],
                capture_output=True, text=True, timeout=30,
            )
            self.assertEqual(build.returncode, 0, msg=f"csc failed:\n{build.stdout}\n{build.stderr}")
            smoke = subprocess.run([exe, "--smoke-test"], capture_output=True, text=True, timeout=20)
            self.assertEqual(smoke.returncode, 0, msg=f"WPF smoke test failed:\n{smoke.stdout}\n{smoke.stderr}")


if __name__ == "__main__":
    unittest.main()
