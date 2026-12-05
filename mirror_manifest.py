"""Fetch and verify the RSA-4096 signed mirror manifest from https://mad.kalts.it/manifest.json.

Uses only Python's standard library (pure-Python PKCS#1 v1.5 SHA-256 verification via pow(sig, e, n))
so the embeddable Windows runtime stays zero-dependency.
"""

import base64
import hashlib
import hmac
import json
import os
import re
from urllib.parse import urlsplit
from urllib.request import Request, urlopen

MIRROR_HOST = "mad.kalts.it"
MANIFEST_URL = f"https://{MIRROR_HOST}/manifest.json"
MAX_MANIFEST_BYTES = 512 * 1024

# ASN.1 DER DigestInfo prefix for SHA-256 (RFC 8017 Section 9.2)
SHA256_DIGEST_INFO_PREFIX = bytes.fromhex("3031300d060960864801650304020105000420")

# Trusted RSA-4096 public keys (hex modulus n, public exponent e).
TRUSTED_KEYS = {
    "mad-release-rsa4096-v1": {
        "n": (
            "967e68aed0bd861950cb162191e99da1082fe94f22018731088a1e2c8c3c25d3"
            "5071a880dd79a610eaa1a58e6f4ca2289ccf8b9c5192fa54e1459c1d24e75478"
            "7ccf09c95a38c67756293f82ca89187355a3e3f9a4f93e66d9fbde934512a36a"
            "b53ff11d8ce2bb635f806337ad88e6113766a5a9e033f73955bf132db060f01f"
            "c0c91b1a424b47409c1092e138b67d0eb03dbfc63e98e43a7a85b04abaf28878"
            "e8c17529993e18caeaf4290aaf9db645427bfcc68bc34797ae7c9a4d0b600824"
            "8b9e868406a55b6e1c37caa016d611a933881f770561332fbc3f5ff7237b8f8e"
            "36a3a6576f8d22824f37531724d6cb05c14ae777e5cf5e9c5dcc8999847c6e8a"
            "e68566e675e600944137b90e3f19c12cfa2698574db7da3779d7cd9c43ed5c9c"
            "c5f118bbd17878b964438634167f6ee90e9fd9d397b0e196258cd04244c9e2f5"
            "998b0f78c316e53f9c1f0685bcfe900b3d80f0247b74046b1cc72f287c22df3b"
            "74b63e1fa18c4ba6194d5f615e7b7cd7ae1b98cbf8cfe811a039820f38e69915"
            "cf2a2b23c8f296e6de80ed81ebff540a002511fc4071953dcb76187198e9202c"
            "bf14b74688f7c74482a97dd1b481114fe0aed3811427017d82c5fa57240c1f96"
            "35dbe7bb528e29240f77e828a8a69081147967fd0c63819d4d29dc41bdf87e5e"
            "cdad715e075fd3b843938f3e2c2816a96146be6049f679e07a5136f86bebfe13"
        ),
        "e": 65537,
    }
}


def canonical_payload_bytes(payload):
    return json.dumps(payload, sort_keys=True, separators=(",", ":"), ensure_ascii=False).encode("utf-8")


def verify_rsa_pkcs1v15_sha256(message_bytes, signature_b64, n_hex, e=65537):
    if not isinstance(signature_b64, str) or not signature_b64.strip():
        return False
    if not isinstance(n_hex, str) or not re.fullmatch(r"[0-9a-fA-F]+", n_hex):
        return False
    try:
        n = int(n_hex, 16)
        k = (n.bit_length() + 7) // 8
        if k < 256:  # Require at least 2048-bit (4096-bit = 512 bytes in production)
            return False
        sig_bytes = base64.b64decode(signature_b64, validate=True)
        if len(sig_bytes) != k:
            return False
        sig_int = int.from_bytes(sig_bytes, "big")
        if sig_int >= n:
            return False
        em = pow(sig_int, int(e), n).to_bytes(k, "big")
    except (ValueError, TypeError, OverflowError):
        return False

    digest_info = SHA256_DIGEST_INFO_PREFIX + hashlib.sha256(message_bytes).digest()
    ps_len = k - len(digest_info) - 3
    if ps_len < 8:
        return False
    expected = b"\x00\x01" + (b"\xff" * ps_len) + b"\x00" + digest_info
    return hmac.compare_digest(em, expected)


def is_trusted_mirror_url(url):
    if not isinstance(url, str) or not url:
        return False
    parts = urlsplit(url)
    return (
        parts.scheme == "https"
        and parts.netloc.lower() == MIRROR_HOST
        and parts.path.startswith("/dl/")
        and not parts.query
        and not parts.fragment
        and ".." not in parts.path
    )


def verify_manifest_document(doc, *, keys=None):
    """Verify signature and return validated payload dict, or None if invalid/untrusted."""
    if not isinstance(doc, dict):
        return None
    payload = doc.get("payload")
    key_id = doc.get("key_id")
    signature = doc.get("signature")
    if not isinstance(payload, dict) or not isinstance(key_id, str) or not isinstance(signature, str):
        return None
    key_map = TRUSTED_KEYS if keys is None else keys
    key = key_map.get(key_id)
    if not isinstance(key, dict) or not key.get("n"):
        return None
    canonical = canonical_payload_bytes(payload)
    if not verify_rsa_pkcs1v15_sha256(canonical, signature, key["n"], key.get("e", 65537)):
        return None
    return payload


def fetch_verified_manifest(*, timeout=10, url=MANIFEST_URL, keys=None):
    """Fetch https://mad.kalts.it/manifest.json and return verified payload, or None on any error."""
    if os.environ.get("MAD_DISABLE_MIRROR") == "1":
        return None
    key_map = TRUSTED_KEYS if keys is None else keys
    if not key_map:
        return None
    try:
        req = Request(url, headers={"User-Agent": "MaaAutomatesDailies-MirrorClient/1"})
        with urlopen(req, timeout=timeout) as resp:
            if resp.status != 200:
                return None
            raw = resp.read(MAX_MANIFEST_BYTES + 1)
            if len(raw) > MAX_MANIFEST_BYTES:
                return None
        doc = json.loads(raw.decode("utf-8"))
    except (OSError, ValueError, UnicodeDecodeError):
        return None
    return verify_manifest_document(doc, keys=key_map)
