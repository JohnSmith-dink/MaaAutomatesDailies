import ctypes
import json
import os
from pathlib import Path
import struct
import subprocess
import tempfile
import unittest
from unittest.mock import Mock, patch

import home_screen as home


class HomeScreenTests(unittest.TestCase):
    def test_missing_or_invalid_frame_is_inconclusive(self):
        detector = home.HomeScreenDetector.__new__(home.HomeScreenDetector)
        for raw in (b"", struct.pack("<III", 1920, 1080, 1),
                    struct.pack("<III", 360, 640, 1) + bytes(360 * 640 * 4)):
            with self.subTest(size=len(raw)):
                self.assertFalse(detector.matches_frame(raw))

    def test_only_capture_the_foreground_game_on_the_default_display(self):
        detector = home.HomeScreenDetector.__new__(home.HomeScreenDetector)
        detector.matches_frame = Mock(return_value=True)
        probe = ["adb", "-s", "device", "shell", "dumpsys", "window", "displays"]
        capture = ["adb", "-s", "device", "exec-out", "screencap"]
        game = home.PACKAGE.encode() + b"/com.u8.sdk.U8UnityContext"
        for default, expected in ((game, True), (b"com.example.other/.Activity", False)):
            with self.subTest(default=default):
                focus = (b"Display: mDisplayId=1\n  mCurrentFocus=Window{x u0 " + game +
                         b"}\nDisplay: mDisplayId=0\n  mCurrentFocus=Window{y u0 " + default + b"}")
                replies = [subprocess.CompletedProcess(probe, 0, focus), subprocess.CompletedProcess(capture, 0, b"frame")]
                with patch.object(subprocess, "CREATE_NO_WINDOW", 0, create=True), \
                        patch.object(subprocess, "run", side_effect=replies) as run:
                    self.assertEqual(detector.is_home("adb", "device"), expected)
                self.assertEqual([call.args[0] for call in run.call_args_list], [probe, capture] if expected else [probe])

    def test_hot_update_overrides_base_template_and_threshold(self):
        with tempfile.TemporaryDirectory() as directory:
            base, patch_dir = (Path(directory) / name for name in ("resource", "cache/resource"))
            for root in (base, patch_dir):
                (root / "template").mkdir(parents=True)
                (root / "template/icon.png").touch()
            (base / "tasks.json").write_text(json.dumps({"Home": {"roi": [1, 2, 20, 30], "template": "icon.png"}}))
            (patch_dir / "tasks.json").write_text(json.dumps({"Home": {"templThreshold": 0.92, "maskRange": [1, 255]}}))
            with patch.object(home, "load_templates", return_value=[(3, 2, bytes(range(6)))]) as loader:
                roi, _, mask, thresholds = home.read_rule([base, patch_dir], "Home", ["tasks.json"])
            loader.assert_called_once_with([patch_dir / "template/icon.png"])
            self.assertEqual((roi, mask, thresholds), ([1, 2, 20, 30], [1, 255], [0.92]))


@unittest.skipUnless(os.name == "nt" and os.environ.get("MAA_TEST_RESOURCE_DIR"),
                     "set MAA_TEST_RESOURCE_DIR to run with an installed Windows MAA")
class InstalledTemplateTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.detector = home.HomeScreenDetector(os.environ["MAA_TEST_RESOURCE_DIR"])

    def test_both_home_controls_must_be_present_and_unobscured(self):
        frame = bytearray(1280 * 720 * 4)
        header = struct.pack("<IIII", 1280, 720, 1, 0)
        for index, (roi, templates, _, _) in enumerate(self.detector.rules):
            width, height, pixels = templates[0]
            for y in range(height):
                for x in range(width):
                    at = 4 * ((roi[1] + y) * 1280 + roi[0] + x)
                    frame[at:at + 4] = bytes([pixels[y * width + x]] * 3 + [255])
            self.assertEqual(self.detector.matches_frame(header + frame), index == 1)
        for level in (0, 255):
            overlay = bytes((p + level) // 2 for p in frame)
            self.assertFalse(self.detector.matches_frame(header + overlay))

    def test_black_mask_ignores_excluded_pixels(self):
        size = 16
        pixels = bytes(0 if i % 2 else (45 + i * 17 % 200) for i in range(size * size))
        gray = (ctypes.c_ubyte * (1280 * 720))()
        for i, p in enumerate(pixels):
            gray[(10 + i // size) * 1280 + 10 + i % size] = p or 255
        template = [(size, size, pixels)]
        roi = [7, 7, 25, 25]
        self.assertTrue(self.detector.matches(gray, (roi, template, [1, 255], [0.9])))
        self.assertFalse(self.detector.matches(gray, (roi, template, [0, 255], [0.9])))
