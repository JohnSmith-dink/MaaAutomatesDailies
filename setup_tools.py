"""Find local components and prepare official Windows downloads for the setup UI."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile
import time
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener
import winreg

from maa_config import CONFIG_FILE, STATE_DIR
from maa_update import core_version, extract, release_info, release_zip


# mumu.163.com/download/ → ADL channel gw_win → Windows, mainland China.
MUMU_DOWNLOAD = "https://mumu.nie.netease.com/api/dl/win?channel=gw-win"
MUMU_PUBLISHER = "NetEase (Hangzhou) Network Co., Ltd"
MAA_FILES = ("MAA.exe", "MaaCore.dll", "Python/asst/asst.py", "resource/version.json")
MUMU_FILES = ("mumu-cli.exe", "adb.exe")


def progress(message):
    print(message, file=sys.stderr, flush=True)


def powershell(script, *, env=None, timeout=30):
    script = "[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); " + script
    system_shell = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0"
    # PowerShell 7 parents can export incompatible modules into Windows PowerShell 5.
    # Use the system cmdlets when resolving shortcuts and checking signatures.
    child_env = dict(os.environ if env is None else env, PSModulePath=str(system_shell / "Modules"))
    result = subprocess.run(
        [system_shell / "powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
        capture_output=True, encoding="utf-8", errors="replace", timeout=timeout,
        creationflags=subprocess.CREATE_NO_WINDOW, env=child_env,
    )
    if result.returncode:
        raise RuntimeError(result.stderr.strip() or "Windows 系统查询失败")
    return result.stdout.strip()


def discovery_paths(script):
    try:
        return powershell(script).splitlines()
    except (OSError, subprocess.TimeoutExpired, RuntimeError):
        return []


def saved_paths(path):
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
    except (ValueError, OSError):
        return []
    if not isinstance(data, dict):
        return []
    return [value for key in ("maa_dir", "mumu_dir")
            if isinstance(value := data.get(key), str) and value.strip()]


def registry_paths():
    uninstall = r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"
    for hive in (winreg.HKEY_CURRENT_USER, winreg.HKEY_LOCAL_MACHINE):
        for view in (winreg.KEY_WOW64_64KEY, winreg.KEY_WOW64_32KEY):
            try:
                parent = winreg.OpenKey(hive, uninstall, 0, winreg.KEY_READ | view)
            except OSError:
                continue
            with parent:
                for i in range(winreg.QueryInfoKey(parent)[0]):
                    try:
                        key = winreg.OpenKey(parent, winreg.EnumKey(parent, i))
                        with key:
                            name = winreg.QueryValueEx(key, "DisplayName")[0]
                            if not re.search(r"MuMu|MaaAssistantArknights|\bMAA\b", str(name), re.I):
                                continue
                            for field in ("InstallLocation", "DisplayIcon", "UninstallString"):
                                try:
                                    value = winreg.QueryValueEx(key, field)[0]
                                except OSError:
                                    continue
                                if not isinstance(value, str):
                                    continue
                                match = re.match(r'^\s*(?:"([^"]+)"|(.+?\.(?:exe|ico))(?=[,\s]|$))', value, re.I)
                                yield (match[1] or match[2]) if match else value.strip()
                    except OSError:
                        continue


def common_paths():
    # Probe exact product directories on mounted fixed drives; never walk their contents.
    import ctypes
    drive_type = ctypes.windll.kernel32.GetDriveTypeW
    drive_type.argtypes = [ctypes.c_wchar_p]
    volumes = [Path(f"{letter}:/") for letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
               if drive_type(f"{letter}:\\") == 3]
    programs = [Path(v) for key in ("ProgramFiles", "ProgramFiles(x86)", "LOCALAPPDATA")
                if (v := os.environ.get(key))]
    if "LOCALAPPDATA" in os.environ:
        programs.append(Path(os.environ["LOCALAPPDATA"]) / "Programs")
    for drive in volumes:
        programs.extend((drive, drive / "Program Files", drive / "Program Files (x86)", drive / "Tools"))
    for root in dict.fromkeys(programs):
        for name in ("MAA", "MaaArknightsAssistant", "MaaAssistantArknights", "Netease/MuMu",
                     "Netease/MuMuPlayer", "MuMu", "MuMuPlayer"):
            yield root / name
    for root in (Path.home() / "Desktop", Path.home() / "Downloads"):
        if root.is_dir():
            yield from root.glob("MAA*")


def install_folder(path, kind):
    if not path:
        return None
    folder = Path(os.path.expandvars(str(path))).expanduser()
    if not folder.is_absolute():
        return None
    try:
        if folder.is_file():
            folder = folder.parent
        if kind == "maa":
            candidates, required = (folder,), MAA_FILES
        else:
            candidates, required = (folder, folder / "nx_main"), MUMU_FILES
        return next((entry.resolve() for entry in candidates
                     if all((entry / file).is_file() for file in required)), None)
    except (OSError, ValueError):
        return None


def list_instances(directory):
    result = subprocess.run([directory / "mumu-cli.exe", "info", "-v", "all"],
                            capture_output=True, encoding="utf-8", errors="replace",
                            timeout=60, creationflags=subprocess.CREATE_NO_WINDOW)
    if result.returncode:
        raise RuntimeError("已找到 MuMu，但查询实例失败：" + (result.stderr or result.stdout).strip()[-400:])
    try:
        data = json.loads(result.stdout.lstrip("\ufeff"))
        if not isinstance(data, dict) or any(not isinstance(v, dict) for v in data.values()):
            raise ValueError("无效的实例列表")
        instances = []
        for key, device in data.items():
            if device.get("error_code") or device.get("errcode"):
                raise ValueError(f"读取实例 {key} 失败")
            index = int(device.get("index", key))
            instances.append({"index": index, "name": str(device.get("name") or f"MuMu {index}")})
        return sorted(instances, key=lambda row: row["index"])
    except (ValueError, TypeError) as exc:
        raise RuntimeError(f"MuMu 实例列表格式异常：{exc}") from exc


def detect(maa=None, mumu=None):
    found = {}
    for kind, path in (("maa", maa), ("mumu", mumu)):
        if path is not None:
            folder = install_folder(path, kind)
            if not folder:
                files = MAA_FILES if kind == "maa" else MUMU_FILES
                raise ValueError(f"请选择含有 {'、'.join(files)} 的 {kind.upper()} 安装目录。")
            found[kind] = folder

    def consider(paths):
        for path in paths:
            for kind in ("maa", "mumu"):
                if kind not in found and (folder := install_folder(path, kind)):
                    found[kind] = folder
            if len(found) == 2:
                break

    consider(saved_paths(CONFIG_FILE) + saved_paths(STATE_DIR / "config.local.json"))
    if len(found) < 2:
        # A new portable release can live beside a previously scheduled checkout.
        workdirs = discovery_paths(r"""
            try {
                $service = New-Object -ComObject Schedule.Service
                $service.Connect()
                $task = $service.GetFolder('\').GetTask('MAA-Arknights-Daily')
                foreach ($action in $task.Definition.Actions) {
                    if ($action.Path -and [IO.Path]::GetFileName($action.Path) -match '^pythonw?\.exe$' -and
                        $action.Arguments -match '(?i)[\\/]run_daily\.py(?:"|\s|$)') { $action.WorkingDirectory }
                }
            } catch { }
            exit 0
        """)
        for workdir in workdirs:
            consider(saved_paths(Path(workdir) / "config.local.json"))
    if len(found) < 2:
        consider(discovery_paths("(Get-Process -Name MAA,MuMuNxMain,MuMuNxService,MuMuManager "
                                 "-ErrorAction SilentlyContinue).Path; exit 0"))
    if len(found) < 2:
        consider(registry_paths())
    if len(found) < 2:
        consider(discovery_paths("""
            $ws = New-Object -ComObject WScript.Shell
            foreach ($name in 'Programs','CommonPrograms','DesktopDirectory','CommonDesktopDirectory') {
                $dir = [Environment]::GetFolderPath($name)
                if (!$dir) { continue }
                $recursive = $name -in 'Programs','CommonPrograms'
                Get-ChildItem -LiteralPath $dir -Filter *.lnk -File -Recurse:$recursive -ErrorAction SilentlyContinue |
                    Where-Object BaseName -Match 'MAA|MuMu|明日方舟助手' |
                    ForEach-Object { $ws.CreateShortcut($_.FullName).TargetPath }
            }
            exit 0
        """))
    if len(found) < 2:
        consider(common_paths())
    return {"maa_dir": str(found.get("maa", "")), "mumu_dir": str(found.get("mumu", "")),
            "instances": list_instances(found["mumu"]) if "mumu" in found else []}


def check_destination(dest):
    if not dest.is_absolute() or dest == dest.parent:
        raise ValueError("请选择绝对路径下的专用 MAA 文件夹。")
    try:
        info = dest.lstat()
    except FileNotFoundError:
        return False
    if (info.st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT
            or not dest.is_dir() or next(dest.iterdir(), None) is not None):
        raise ValueError("安装目标必须是空目录或尚未创建的目录，已有文件将保留。")
    return True


def download_maa(destination):
    dest = Path(destination).expanduser()
    check_destination(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    progress("正在查询 MAA 官方稳定版…")
    tag, asset = release_info()
    progress(f"正在准备并校验 {tag} 安装包（{asset['size'] // (1024 * 1024)} MiB）…")
    archive = release_zip(asset)
    with tempfile.TemporaryDirectory(prefix=".maa-setup-", dir=dest.parent) as workspace:
        staged = Path(workspace) / "MAA"
        progress("正在解压并验证 MaaCore 和 Python 接口…")
        extract(archive, staged)
        if not install_folder(staged, "maa") or core_version(staged) != tag:
            raise RuntimeError("MAA 安装包未通过目录结构或 MaaCore 版本验证。")
        was_empty = check_destination(dest)
        if was_empty:
            dest.rmdir()  # Only succeeds if still empty.
        try:
            staged.rename(dest)  # Windows rejects an existing destination, including a racing install.
        except OSError:
            if was_empty and not dest.exists():
                dest.mkdir(exist_ok=True)
            raise
    return {"maa_dir": str(dest.resolve())}


def check_netease_url(url):
    parts = urlsplit(url)
    host = parts.hostname or ""
    if (parts.scheme != "https" or parts.username or parts.password or parts.port not in (None, 443)
            or not (host == "mumu.nie.netease.com" or host.endswith(".gdl.netease.com"))):
        raise ValueError("MuMu 下载跳转到了未经确认的地址，已停止下载。")


class NeteaseRedirects(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        check_netease_url(newurl)
        return super().redirect_request(req, fp, code, msg, headers, newurl)


def verify_mumu_signature(exe):
    result = json.loads(powershell("""
        $ErrorActionPreference = 'Stop'
        $sig = Get-AuthenticodeSignature -LiteralPath $env:MAA_SETUP_SIGNED_FILE
        $publisher = if ($sig.SignerCertificate) { $sig.SignerCertificate.GetNameInfo('SimpleName',$false) }
        @{ status = $sig.Status.ToString(); publisher = $publisher } | ConvertTo-Json -Compress
    """, env=dict(os.environ, MAA_SETUP_SIGNED_FILE=str(exe)), timeout=90))
    if result["status"] != "Valid" or result["publisher"] != MUMU_PUBLISHER:
        raise RuntimeError(f"MuMu 安装器签名未通过验证（{result['status']} / {result['publisher']}）。")


def download_mumu(cache=None):
    cache = Path(cache or STATE_DIR / "downloads" / "mumu")
    cache.mkdir(parents=True, exist_ok=True)
    progress("正在下载网易 MuMu 简体中文 Windows 安装器…")
    request = Request(MUMU_DOWNLOAD, headers={"User-Agent": "MaaAutomatesDailies/1 (Windows x64)"})
    opener = build_opener(NeteaseRedirects())
    with tempfile.TemporaryDirectory(prefix=".mumu-setup-", dir=cache) as temp:
        exe = Path(temp) / "MuMu-setup.exe"
        digest = hashlib.sha256()
        with opener.open(request, timeout=60) as response, exe.open("wb") as dest:
            check_netease_url(response.geturl())
            size = int(response.headers.get("Content-Length") or 0)
            first = response.read(2)
            if first != b"MZ":
                raise ValueError("网易返回的文件不是 Windows 安装器。")
            digest.update(first)
            dest.write(first)
            last_report = time.monotonic()
            while chunk := response.read(1024 * 1024):
                digest.update(chunk)
                dest.write(chunk)
                if time.monotonic() - last_report > 3:
                    progress(f"已下载 {dest.tell() // (1024 * 1024)} MiB…")
                    last_report = time.monotonic()
        if size and exe.stat().st_size != size:
            raise RuntimeError("MuMu 安装器下载不完整，请重试。")
        progress("正在验证 Windows 数字签名和网易发布者…")
        verify_mumu_signature(exe)
        final = cache / f"MuMu-Setup-{digest.hexdigest()[:16]}.exe"
        if final.exists():
            # An open installer cannot be replaced on Windows. Reuse an identical copy.
            existing_hash = hashlib.sha256()
            with final.open("rb") as existing:
                for block in iter(lambda: existing.read(1024 * 1024), b""):
                    existing_hash.update(block)
            if existing_hash.digest() == digest.digest():
                return {"installer": str(final.resolve())}
        os.replace(exe, final)
    return {"installer": str(final.resolve())}


def main():
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    locate = commands.add_parser("detect")
    locate.add_argument("--maa")
    locate.add_argument("--mumu")
    maa = commands.add_parser("download-maa")
    maa.add_argument("--dest", required=True)
    commands.add_parser("download-mumu")
    args = parser.parse_args()
    try:
        if args.command == "detect":
            result = detect(args.maa, args.mumu)
        elif args.command == "download-maa":
            result = download_maa(args.dest)
        else:
            result = download_mumu()
    except Exception as exc:
        print(json.dumps({"error": str(exc) or type(exc).__name__}, ensure_ascii=False), flush=True)
        return 1
    print(json.dumps(result, ensure_ascii=False), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
