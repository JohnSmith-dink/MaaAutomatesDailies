"""Recognize the foreground Arknights home screen without interacting with the game."""
import argparse
import ctypes as c
import json
import math
import os
from pathlib import Path
import re
import struct
import subprocess
import sys

from game_update import PACKAGE


class UnsupportedResources(ValueError):
    pass


class CvMat(c.Structure):
    # Public CvMat header, from OpenCV's core/types_c.h.
    _fields_ = [("type", c.c_int), ("step", c.c_int), ("refcount", c.c_void_p),
                ("hdr_refcount", c.c_int), ("data", c.c_void_p), ("rows", c.c_int), ("cols", c.c_int)]


class GdiplusInput(c.Structure):
    _fields_ = [("version", c.c_uint32), ("callback", c.c_void_p),
                ("no_thread", c.c_int), ("no_codecs", c.c_int)]


def load_templates(paths):
    # Windows' PNG decoder is also available in Python's embeddable distribution.
    gdip = c.WinDLL("gdiplus")
    token = c.c_size_t()
    if gdip.GdiplusStartup(c.byref(token), c.byref(GdiplusInput(1)), None):
        raise UnsupportedResources("无法初始化 Windows 图像解码器。")
    try:
        images = []
        for path in paths:
            image = c.c_void_p()
            if gdip.GdipCreateBitmapFromFile(c.c_wchar_p(str(path)), c.byref(image)):
                raise UnsupportedResources("无法打开 MAA 首页模板。")
            try:
                w, h = c.c_uint(), c.c_uint()
                if (gdip.GdipGetImageWidth(image, c.byref(w)) or gdip.GdipGetImageHeight(image, c.byref(h))
                        or not (2 <= w.value <= 512 and 2 <= h.value <= 512)):
                    raise UnsupportedResources("MAA 首页模板尺寸不受支持。")
                pixels = bytearray()
                pixel = c.c_uint32()
                for y in range(h.value):
                    for x in range(w.value):
                        if gdip.GdipBitmapGetPixel(image, x, y, c.byref(pixel)):
                            raise UnsupportedResources("无法读取 MAA 首页模板。")
                        argb = pixel.value
                        if argb >> 24 != 255:
                            raise UnsupportedResources("MAA 首页模板包含不受支持的透明遮罩。")
                        pixels.append((299 * ((argb >> 16) & 255) + 587 * ((argb >> 8) & 255)
                                       + 114 * (argb & 255) + 500) // 1000)
                if max(pixels) - min(pixels) < 40:
                    raise UnsupportedResources("MAA 首页模板缺少可辨别的明暗特征。")
                images.append((w.value, h.value, bytes(pixels)))
            finally:
                gdip.GdipDisposeImage(image)
        return images
    finally:
        gdip.GdiplusShutdown(token)


def read_rule(roots, task, files):
    rule = {}
    for root in roots:
        for file in files:
            path = root / file
            if path.is_file():
                rule.update(json.loads(path.read_text(encoding="utf-8-sig")).get(task, {}))
    roi = rule.get("roi")
    names = rule.get("template")
    if isinstance(names, str):
        names = [names]
    if (rule.get("algorithm", "MatchTemplate") != "MatchTemplate" or not isinstance(roi, list)
            or len(roi) != 4 or not all(type(n) is int for n in roi)
            or min(roi[:2]) < 0 or min(roi[2:]) <= 0 or roi[0] + roi[2] > 1280 or roi[1] + roi[3] > 720
            or not isinstance(names, list) or not 1 <= len(names) <= 12):
        raise UnsupportedResources(f"MAA 资源未提供受支持的 {task} 首页规则。")
    paths = []
    for name in names:
        if not isinstance(name, str) or Path(name).is_absolute() or ".." in Path(name).parts:
            raise UnsupportedResources("MAA 首页模板路径无效。")
        for root in reversed(roots):
            base = root / "template"
            choices = [base / name, base / "UiTheme" / name, base / "UiTheme/SwitchTheme" / name]
            path = next((p for p in choices if p.is_file()), None)
            if not path:
                path = next((p for p in base.rglob(Path(name).name) if p.relative_to(base).match(name)), None)
            if path:
                paths.append(path)
                break
        else:
            raise UnsupportedResources(f"MAA 缺少 {task} 首页模板。")
    images = load_templates(paths)
    if any(w > roi[2] or h > roi[3] for w, h, _ in images):
        raise UnsupportedResources("首页模板超出 MAA 识别区域。")
    mask = rule.get("maskRange", [0, 255])
    if (not isinstance(mask, list) or len(mask) != 2 or not all(type(v) is int for v in mask)
            or not 0 <= mask[0] <= mask[1] <= 255):
        raise UnsupportedResources("MAA 首页模板遮罩不受支持。")
    thresholds = rule.get("templThreshold", 0.8)
    if not isinstance(thresholds, list):
        thresholds = [thresholds] * len(images)
    if (len(thresholds) != len(images) or
            any(not isinstance(v, (int, float)) or not 0 <= v <= 1 for v in thresholds)):
        raise UnsupportedResources("MAA 首页模板阈值不受支持。")
    return roi, images, mask, thresholds


class HomeScreenDetector:
    def __init__(self, maa_dir):
        maa_dir = Path(maa_dir).resolve()
        roots = [maa_dir / "resource", maa_dir / "cache/resource"]
        self.rules = [
            read_rule(roots, "Home", ["tasks.json", "tasks/tasks.json"]),
            read_rule(roots, "TerminalDefault", ["tasks.json", "tasks/UiTheme/Terminal.json"]),
        ]
        with os.add_dll_directory(str(maa_dir)):
            self.cv = c.CDLL(str(maa_dir / "opencv_world4_maa.dll"))
        ptr = c.c_void_p
        self.cv.cvInitMatHeader.argtypes = [ptr, c.c_int, c.c_int, c.c_int, ptr, c.c_int]
        self.cv.cvInitMatHeader.restype = ptr
        for name, types in (("cvResize", [ptr, ptr, c.c_int]), ("cvCvtColor", [ptr, ptr, c.c_int]),
                            ("cvConvertScale", [ptr, ptr, c.c_double, c.c_double]),
                            ("cvMul", [ptr, ptr, ptr, c.c_double]),
                            ("cvMatchTemplate", [ptr, ptr, ptr, c.c_int]), ("cvMinMaxLoc", [ptr] * 6)):
            fn = getattr(self.cv, name)
            fn.argtypes, fn.restype = types, None

    def mat(self, width, height, kind, data, stride=0):
        header = CvMat()
        self.cv.cvInitMatHeader(c.byref(header), height, width, kind, data, stride)
        return header

    def masked_scores(self, roi, w, h, pixels, mask, result, scores):
        # The OpenCV C API has no mask argument. Three native correlations give
        # normalized covariance over precisely the template pixels MAA includes.
        keep = [mask[0] <= p <= mask[1] for p in pixels]
        count = sum(keep)
        if count < 2:
            return
        mean = sum(p for p, included in zip(pixels, keep) if included) / count
        centered = [(p - mean) if included else 0 for p, included in zip(pixels, keep)]
        energy = sum(v * v for v in centered)
        if not energy:
            return
        image = (c.c_float * (roi.cols * roi.rows))()
        source = self.mat(roi.cols, roi.rows, 5, image)
        self.cv.cvConvertScale(c.byref(roi), c.byref(source), 1.0, 0.0)
        weights = (c.c_float * len(pixels))(*centered)
        kernel = self.mat(w, h, 5, weights)
        self.cv.cvMatchTemplate(c.byref(source), c.byref(kernel), c.byref(result), 2)  # TM_CCORR
        weights[:] = keep
        sums, squares = type(scores)(), type(scores)()
        for output in (sums, squares):
            if output is squares:
                self.cv.cvMul(c.byref(source), c.byref(source), c.byref(source), 1.0)
            target = self.mat(result.cols, result.rows, 5, output)
            self.cv.cvMatchTemplate(c.byref(source), c.byref(kernel), c.byref(target), 2)
        for i, dot in enumerate(scores):
            variance = squares[i] - sums[i] ** 2 / count
            scores[i] = dot / math.sqrt(variance * energy) if variance > 1 else 0.0

    def matches(self, gray, rule):
        (x, y, width, height), templates, mask, thresholds = rule
        roi = self.mat(width, height, 0, c.byref(gray, 1280 * y + x), 1280)
        for (w, h, pixels), threshold in zip(templates, thresholds):
            rw, rh = width - w + 1, height - h + 1
            scores = (c.c_float * (rw * rh))()
            result = self.mat(rw, rh, 5, scores)  # CV_32FC1
            if min(pixels) < mask[0] or max(pixels) > mask[1]:
                self.masked_scores(roi, w, h, pixels, mask, result, scores)
            else:
                template = self.mat(w, h, 0, c.c_char_p(pixels))
                self.cv.cvMatchTemplate(c.byref(roi), c.byref(template), c.byref(result), 5)  # TM_CCOEFF_NORMED
            score, point = c.c_double(), (c.c_int * 2)()
            self.cv.cvMinMaxLoc(c.byref(result), None, c.byref(score), None, point, None)
            if not score.value >= max(0.85, threshold):
                continue
            # Correlation alone accepts a dimmed or faded home behind a modal.
            # Verify absolute luminance at sample points across the matched icon.
            at = (y + point[1]) * 1280 + x + point[0]
            included = [i for i, p in enumerate(pixels) if mask[0] <= p <= mask[1]]
            sample = included[::max(1, len(included) // 128)]
            error = sum(abs(gray[at + (i // w) * 1280 + i % w] - pixels[i]) for i in sample)
            if error / len(sample) <= 20:
                return True
        return False

    def matches_frame(self, raw):
        # Android screencap (without -p) sends packed RGBA/RGBX after a
        # 12-byte header, or a 16-byte header including the newer dataspace field.
        if len(raw) < 12:
            return False
        w, h, fmt = struct.unpack_from("<III", raw)
        offset = len(raw) - w * h * 4
        if (fmt not in (1, 2) or offset not in (12, 16) or not (320 <= h <= 4320 and w <= 7680)
                or abs(w * 9 - h * 16) > 16):
            return False
        base = c.cast(c.c_char_p(raw), c.c_void_p).value
        source = self.mat(w, h, 24, base + offset)  # CV_8UC4
        resized = (c.c_ubyte * (1280 * 720 * 4))()
        scaled = self.mat(1280, 720, 24, resized)
        self.cv.cvResize(c.byref(source), c.byref(scaled), 3)  # INTER_AREA, as in MaaCore
        gray = (c.c_ubyte * (1280 * 720))()
        target = self.mat(1280, 720, 0, gray)
        self.cv.cvCvtColor(c.byref(scaled), c.byref(target), 11)  # RGBA2GRAY
        return all(self.matches(gray, rule) for rule in self.rules)

    def is_home(self, adb, serial):
        cmd = [str(adb), "-s", serial]
        options = dict(stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=6,
                       creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            focus = subprocess.run(cmd + ["shell", "dumpsys", "window", "displays"], **options)
            displays = re.split(rb"(?m)^\s*Display: mDisplayId=", focus.stdout)
            default = next((part for part in displays[1:] if re.match(rb"0\b", part)), b"")
            if focus.returncode or not re.search(rb"(?m)^\s*mCurrentFocus=Window\{[^}\r\n]*\s" +
                                                 re.escape(PACKAGE.encode()) + rb"/", default):
                return False
            frame = subprocess.run(cmd + ["exec-out", "screencap"], **options)
        except (OSError, subprocess.TimeoutExpired):
            return False
        return frame.returncode == 0 and self.matches_frame(frame.stdout)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--maa-dir", type=Path, required=True)
    parser.add_argument("--adb", type=Path, required=True)
    parser.add_argument("--serial", required=True)
    args = parser.parse_args()
    if not args.adb.is_file() or not args.serial.strip():
        parser.error("请提供有效的 ADB 路径和设备序列号。")
    try:
        detector = HomeScreenDetector(args.maa_dir)
    except (OSError, ValueError, AttributeError, TypeError) as exc:
        print(str(exc) if isinstance(exc, UnsupportedResources) else "无法加载 MAA 首页识别资源或图像库。",
              file=sys.stderr)
        return 2
    return 0 if detector.is_home(args.adb, args.serial) else 1


if __name__ == "__main__":
    sys.exit(main())
