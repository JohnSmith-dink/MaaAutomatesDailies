"""Sync official MAD, MAA, and MaaResource releases into Cloudflare R2 and sign public/manifest.json.

Usage:
  1. Generate an RSA-4096 signing keypair (requires `cryptography`):
       python scripts/sync_mirror.py --keygen
     Save the PEM private key as GitHub Actions Secret `MAD_MANIFEST_PRIVATE_KEY`,
     and copy the printed `TRUSTED_KEYS` entry into `mirror_manifest.py`.

  2. Sync latest releases to R2 and upload signed `public/manifest.json`:
       R2_ENDPOINT=... R2_BUCKET=mad-kalts-it R2_ACCESS_KEY_ID=... R2_SECRET_ACCESS_KEY=... \
       MAD_MANIFEST_PRIVATE_KEY="..." python scripts/sync_mirror.py
"""

import argparse
import base64
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import re
import sys
import tempfile
from urllib.request import Request, urlopen

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from mirror_manifest import canonical_payload_bytes  # noqa: E402

MIRROR_BASE = "https://mad.kalts.it"
KEY_ID = "mad-release-rsa4096-v1"
MAD_REPO = "JohnSmith-dink/MaaAutomatesDailies"
MAA_REPO = "MaaAssistantArknights/MaaAssistantArknights"
RES_REPO = "MaaAssistantArknights/MaaResource"


def http_get_bytes(url, headers=None):
    hdrs = {"User-Agent": "MAD-Mirror-Sync/1"}
    token = os.environ.get("GITHUB_TOKEN")
    if token and ("api.github.com" in url or "github.com" in url):
        hdrs["Authorization"] = f"Bearer {token}"
    if headers:
        hdrs.update(headers)
    with urlopen(Request(url, headers=hdrs), timeout=120) as resp:
        return resp.read()


def download_and_hash(url, dest):
    digest = hashlib.sha256()
    size = 0
    with urlopen(Request(url, headers={"User-Agent": "MAD-Mirror-Sync/1"}), timeout=300) as resp, dest.open("wb") as out:
        while True:
            chunk = resp.read(1024 * 1024)
            if not chunk:
                break
            out.write(chunk)
            digest.update(chunk)
            size += len(chunk)
    return size, digest.hexdigest()


def sign_payload_rsa4096(payload, private_key_pem):
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import padding

    key = serialization.load_pem_private_key(private_key_pem.encode("utf-8"), password=None)
    sig = key.sign(canonical_payload_bytes(payload), padding.PKCS1v15(), hashes.SHA256())
    return base64.b64encode(sig).decode("ascii")


def generate_keypair():
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa

    private_key = rsa.generate_private_key(public_exponent=65537, key_size=4096)
    pem = private_key.private_bytes(
        encoding=serialization.Encoding.PEM,
        format=serialization.PrivateFormat.PKCS8,
        encryption_algorithm=serialization.NoEncryption(),
    ).decode("utf-8")
    pub_numbers = private_key.public_key().public_numbers()
    n_hex = format(pub_numbers.n, "x")
    print("=== Paste into mirror_manifest.py TRUSTED_KEYS ===")
    print(f'TRUSTED_KEYS = {{"{KEY_ID}": {{"n": "{n_hex}", "e": {pub_numbers.e}}}}}')
    print("\n=== Save as GitHub Secret MAD_MANIFEST_PRIVATE_KEY ===")
    print(pem)


def r2_client():
    import boto3

    return boto3.client(
        "s3",
        endpoint_url=os.environ["R2_ENDPOINT"],
        aws_access_key_id=os.environ["R2_ACCESS_KEY_ID"],
        aws_secret_access_key=os.environ["R2_SECRET_ACCESS_KEY"],
        region_name="auto",
    )


def object_exists(s3, bucket, key, expected_size=None):
    try:
        head = s3.head_object(Bucket=bucket, Key=key)
        return expected_size is None or head.get("ContentLength") == expected_size
    except Exception:
        return False


def prune_old_versions(s3, bucket, prefix, current_version_dir, keep=2):
    """Keep the current version folder plus the most recent previous folder (max `keep`), delete older objects."""
    if not prefix.endswith("/"):
        prefix += "/"
    folders = {}
    token = None
    while True:
        params = {"Bucket": bucket, "Prefix": prefix}
        if token:
            params["ContinuationToken"] = token
        resp = s3.list_objects_v2(**params)
        for obj in resp.get("Contents", []):
            key = obj["Key"]
            rest = key[len(prefix):]
            if "/" not in rest:
                continue
            folder = rest.split("/", 1)[0]
            mtime = obj.get("LastModified")
            entry = folders.setdefault(folder, {"keys": [], "latest": mtime})
            entry["keys"].append(key)
            if mtime is not None and (entry["latest"] is None or mtime > entry["latest"]):
                entry["latest"] = mtime
        if not resp.get("IsTruncated"):
            break
        token = resp.get("NextContinuationToken")

    keep_set = {current_version_dir}
    others = [
        (f, info["latest"])
        for f, info in folders.items()
        if f != current_version_dir
    ]
    others.sort(key=lambda item: item[1] or datetime.min.replace(tzinfo=timezone.utc), reverse=True)
    for folder, _ in others[:max(0, keep - 1)]:
        keep_set.add(folder)

    to_delete = []
    for folder, info in folders.items():
        if folder not in keep_set:
            to_delete.extend(info["keys"])

    for i in range(0, len(to_delete), 1000):
        batch = [{"Key": k} for k in to_delete[i:i + 1000]]
        s3.delete_objects(Bucket=bucket, Delete={"Objects": batch, "Quiet": True})
    return to_delete


def sync_all():
    required_env = ("R2_ENDPOINT", "R2_BUCKET", "R2_ACCESS_KEY_ID", "R2_SECRET_ACCESS_KEY", "MAD_MANIFEST_PRIVATE_KEY")
    missing = [name for name in required_env if not os.environ.get(name, "").strip()]
    if missing:
        print(f"Mirror sync skipped: missing environment variables {', '.join(missing)}.")
        return 0
    bucket = os.environ["R2_BUCKET"]
    priv_pem = os.environ["MAD_MANIFEST_PRIVATE_KEY"]
    s3 = r2_client()

    # 1. Latest MAD release
    mad_rel = json.loads(http_get_bytes(f"https://api.github.com/repos/{MAD_REPO}/releases/latest"))
    mad_tag = mad_rel["tag_name"]
    mad_ver = mad_tag.lstrip("v")
    exe_asset = next(a for a in mad_rel["assets"] if a["name"] == "MaaAutomatesDailies-windows-x64.exe")
    zip_name = f"MaaAutomatesDailies-{mad_tag}-windows-x64.zip"
    zip_asset = next(a for a in mad_rel["assets"] if a["name"] == zip_name)

    # 2. Latest MAA stable release
    maa_rel = json.loads(http_get_bytes(f"https://api.github.com/repos/{MAA_REPO}/releases/latest"))
    maa_tag = maa_rel["tag_name"]
    maa_name = f"MAA-{maa_tag}-win-x64.zip"
    maa_asset = next(a for a in maa_rel["assets"] if a["name"] == maa_name)

    # 3. Latest MaaResource commit
    res_commit = json.loads(http_get_bytes(f"https://api.github.com/repos/{RES_REPO}/commits/main"))["sha"]
    res_meta = json.loads(http_get_bytes(f"https://raw.githubusercontent.com/{RES_REPO}/{res_commit}/resource/version.json"))
    res_updated = res_meta["last_updated"]
    res_name = f"MaaResource-{res_commit}.zip"
    res_src_url = f"https://codeload.github.com/{RES_REPO}/zip/{res_commit}"

    with tempfile.TemporaryDirectory() as tmp:
        tmp_dir = Path(tmp)

        def ensure_uploaded(src_url, r2_key, content_type, expected_sha=None):
            local = tmp_dir / Path(r2_key).name
            size, sha = download_and_hash(src_url, local)
            if expected_sha and sha != expected_sha:
                raise RuntimeError(f"SHA-256 mismatch for {r2_key}: expected {expected_sha}, got {sha}")
            if not object_exists(s3, bucket, r2_key, size):
                s3.upload_file(str(local), bucket, r2_key, ExtraArgs={"ContentType": content_type})
            return size, sha

        def gh_sha(asset):
            d = asset.get("digest") or ""
            return d[7:] if re.fullmatch(r"sha256:[0-9a-f]{64}", d) else None

        exe_key = f"public/dl/mad/{mad_tag}/MaaAutomatesDailies-windows-x64.exe"
        exe_size, exe_sha = ensure_uploaded(
            exe_asset["browser_download_url"], exe_key, "application/vnd.microsoft.portable-executable", gh_sha(exe_asset)
        )
        zip_key = f"public/dl/mad/{mad_tag}/{zip_name}"
        zip_size, zip_sha = ensure_uploaded(
            zip_asset["browser_download_url"], zip_key, "application/zip", gh_sha(zip_asset)
        )
        maa_key = f"public/dl/maa/{maa_tag}/{maa_name}"
        maa_size, maa_sha = ensure_uploaded(
            maa_asset["browser_download_url"], maa_key, "application/zip", gh_sha(maa_asset)
        )
        res_key = f"public/dl/maa-resource/{res_commit}/{res_name}"
        res_size, res_sha = ensure_uploaded(res_src_url, res_key, "application/zip")

    payload = {
        "generated_at": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "launcher": {
            "version": mad_ver,
            "installer_url": f"{MIRROR_BASE}/{exe_key.removeprefix('public/')}",
            "installer_size": exe_size,
            "installer_sha256": exe_sha,
            "portable_url": f"{MIRROR_BASE}/{zip_key.removeprefix('public/')}",
            "portable_size": zip_size,
            "portable_sha256": zip_sha,
        },
        "maa": {
            "tag": maa_tag,
            "name": maa_name,
            "url": f"{MIRROR_BASE}/{maa_key.removeprefix('public/')}",
            "size": maa_size,
            "sha256": maa_sha,
            "source_url": f"https://github.com/{MAA_REPO}",
            "license": "AGPL-3.0",
        },
        "maa_resource": {
            "commit": res_commit,
            "last_updated": res_updated,
            "url": f"{MIRROR_BASE}/{res_key.removeprefix('public/')}",
            "size": res_size,
            "sha256": res_sha,
            "source_url": f"https://github.com/{RES_REPO}",
        },
    }

    signed = {
        "payload": payload,
        "key_id": KEY_ID,
        "signature": sign_payload_rsa4096(payload, priv_pem),
    }
    s3.put_object(
        Bucket=bucket,
        Key="public/manifest.json",
        Body=json.dumps(signed, ensure_ascii=False, indent=2).encode("utf-8"),
        ContentType="application/json; charset=utf-8",
    )
    pruned = []
    pruned.extend(prune_old_versions(s3, bucket, "public/dl/mad/", mad_tag, keep=2))
    pruned.extend(prune_old_versions(s3, bucket, "public/dl/maa/", maa_tag, keep=2))
    pruned.extend(prune_old_versions(s3, bucket, "public/dl/maa-resource/", res_commit, keep=2))
    print(f"Synced manifest for MAD v{mad_ver}, MAA {maa_tag}, MaaResource {res_commit[:8]}; pruned {len(pruned)} old objects.")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--keygen", action="store_true", help="Generate an RSA-4096 signing keypair")
    args = parser.parse_args()
    if args.keygen:
        generate_keypair()
    else:
        sync_all()


if __name__ == "__main__":
    main()
