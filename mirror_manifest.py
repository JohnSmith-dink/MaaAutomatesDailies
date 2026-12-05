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
# Maintainer populates "mad-release-rsa4096-v1" after running `python scripts/sync_mirror.py --keygen`.
# Until a valid key is configured, fetch_verified_manifest() returns None and callers fall back to GitHub.
TRUSTED_KEYS = {}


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
