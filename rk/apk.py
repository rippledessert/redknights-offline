"""Writes the new APK: the original one with a few entries replaced, everything else copied without recompression, signed (v1).

The original is signed by its publisher, so any change needs a new signature. The key is created on the first build and is yours alone:
Android only updates an installed game (and keeps its save) when the new APK is signed with the same key.
"""

import base64
import datetime
import hashlib
import struct
import zipfile
import zlib

from .common import KEYS, BuildError, say

DOS_DATE = (2018 - 1980) << 9 | 9 << 5 | 16


def key():
    from cryptography import x509
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    from cryptography.x509.oid import NameOID

    k, c = KEYS / "key.pem", KEYS / "certificate.pem"
    if k.exists() and c.exists():
        return serialization.load_pem_private_key(k.read_bytes(), None), x509.load_pem_x509_certificate(c.read_bytes())
    if k.exists() or c.exists():
        raise BuildError(f"only one of the two key files exists in {KEYS}")
    say("Creating your signing key in", KEYS, "- keep a copy, without it the installed game cannot be updated")
    KEYS.mkdir(parents=True, exist_ok=True)
    priv = rsa.generate_private_key(65537, 2048)
    name = x509.Name([x509.NameAttribute(NameOID.COMMON_NAME, "Personal offline build")])
    now = datetime.datetime.now(datetime.timezone.utc)
    b = x509.CertificateBuilder().subject_name(name).issuer_name(name).public_key(priv.public_key())
    b = b.serial_number(x509.random_serial_number()).not_valid_before(now - datetime.timedelta(days=1))
    cert = b.not_valid_after(now + datetime.timedelta(days=10000)).sign(priv, hashes.SHA256())
    pem = serialization.Encoding.PEM
    k.write_bytes(priv.private_bytes(pem, serialization.PrivateFormat.PKCS8, serialization.NoEncryption()))
    k.chmod(0o600)
    c.write_bytes(cert.public_bytes(pem))
    return priv, cert


def digest(data):
    return base64.b64encode(hashlib.sha256(data).digest()).decode()


def line(text):
    """Manifest lines are at most 70 bytes long; the rest goes to continuation lines that start with a space."""
    b = text.encode()
    out, b = [b[:70]], b[70:]
    while b:
        out.append(b" " + b[:69])
        b = b[69:]
    return b"\r\n".join(out) + b"\r\n"


def signature(digests):
    """MANIFEST.MF, OFFLINE.SF and OFFLINE.RSA for {entry name: SHA-256 in base64}."""
    from cryptography.hazmat.primitives import hashes, serialization
    from cryptography.hazmat.primitives.serialization import pkcs7

    priv, cert = key()
    parts = {n: line("Name: " + n) + line("SHA-256-Digest: " + d) + b"\r\n" for n, d in digests.items()}
    man = b"Manifest-Version: 1.0\r\nCreated-By: RK Offline builder\r\n\r\n" + b"".join(parts.values())
    sf = (
        b"Signature-Version: 1.0\r\nCreated-By: RK Offline builder\r\n"
        + line("SHA-256-Digest-Manifest: " + digest(man))
        + b"\r\n"
    )
    sf += b"".join(line("Name: " + n) + line("SHA-256-Digest: " + digest(p)) + b"\r\n" for n, p in parts.items())
    o = pkcs7.PKCS7Options
    rsa = pkcs7.PKCS7SignatureBuilder().set_data(sf).add_signer(cert, priv, hashes.SHA256())
    rsa = rsa.sign(serialization.Encoding.DER, [o.DetachedSignature, o.Binary, o.NoAttributes])
    return {"META-INF/MANIFEST.MF": man, "META-INF/OFFLINE.SF": sf, "META-INF/OFFLINE.RSA": rsa}


def build(src, new, dst):
    """new: {entry name: bytes} to replace or add."""
    say("Writing", dst)
    dst.parent.mkdir(parents=True, exist_ok=True)
    tmp = dst.with_suffix(".tmp")
    directory, digests = [], {}
    with zipfile.ZipFile(src) as z, open(src, "rb") as raw, open(tmp, "wb") as out:

        def entry(name, method, crc, csize, usize, data):
            n, at = name.encode(), out.tell()
            pad = -(at + 30 + len(n)) % 4 if method == 0 else 0  # Android maps stored entries: align them to 4 bytes
            out.write(
                struct.pack("<I5H3I2H", 0x04034B50, 20, 0x800, method, 0, DOS_DATE, crc, csize, usize, len(n), pad)
                + n
                + b"\0" * pad
            )
            for block in data:
                out.write(block)
            directory.append((n, method, crc, csize, usize, at))

        def packed(name, data, method=8):
            c = zlib.compressobj(9, zlib.DEFLATED, -15)
            b = c.compress(data) + c.flush() if method else data
            entry(name, method, zlib.crc32(data), len(b), len(data), [b])

        def blocks(i):
            raw.seek(i.header_offset + 26)
            n, x = struct.unpack("<2H", raw.read(4))
            raw.seek(i.header_offset + 30 + n + x)
            left = i.compress_size
            while left:
                b = raw.read(min(left, 1 << 22))
                if not b:
                    raise BuildError("the APK is cut off")
                left -= len(b)
                yield b

        left = dict(new)
        for i in z.infolist():
            if i.filename.startswith("META-INF/") or i.is_dir():
                continue
            if i.filename in left:
                data = left.pop(i.filename)
                digests[i.filename] = digest(data)
                packed(i.filename, data, i.compress_type)
                continue
            h = hashlib.sha256()
            with z.open(i) as f:  # also checks the CRC
                while b := f.read(1 << 22):
                    h.update(b)
            digests[i.filename] = base64.b64encode(h.digest()).decode()
            entry(i.filename, i.compress_type, i.CRC, i.compress_size, i.file_size, blocks(i))
        for name, data in left.items():
            digests[name] = digest(data)
            packed(name, data)
        for name, data in signature(digests).items():
            packed(name, data)
        start = out.tell()
        for n, method, crc, csize, usize, at in directory:
            out.write(
                struct.pack(
                    "<I6H3I5H2I",
                    0x02014B50,
                    0x314,
                    20,
                    0x800,
                    method,
                    0,
                    DOS_DATE,
                    crc,
                    csize,
                    usize,
                    len(n),
                    0,
                    0,
                    0,
                    0,
                    0o100644 << 16,
                    at,
                )
                + n
            )
        out.write(struct.pack("<I4H2IH", 0x06054B50, 0, 0, len(directory), len(directory), out.tell() - start, start, 0))
    tmp.replace(dst)
    say(f"{len(directory)} entries, {dst.stat().st_size:,} bytes")


def verify(src, dst, new):
    """Reads the result back: only the intended entries differ and every digest is right."""
    with zipfile.ZipFile(src) as a, zipfile.ZipFile(dst) as b:
        A = {i.filename: i for i in a.infolist() if not i.filename.startswith("META-INF/") and not i.is_dir()}
        B = {i.filename: i for i in b.infolist() if not i.filename.startswith("META-INF/")}
        if set(B) != set(A) | set(new):
            raise BuildError("the new APK has missing or extra entries")
        for n, i in B.items():
            if n in new:
                if b.read(n) != new[n]:
                    raise BuildError("wrong contents: " + n)
            elif (i.CRC, i.file_size) != (A[n].CRC, A[n].file_size):
                raise BuildError("changed by mistake: " + n)
        man = b.read("META-INF/MANIFEST.MF").replace(b"\r\n ", b"").split(b"\r\n\r\n")[1:]
        dig = dict(tuple(l.split(b": ", 1)[1].decode() for l in s.split(b"\r\n")[:2]) for s in man if s.strip())
        if set(dig) != set(B) or any(digest(b.read(n)) != d for n, d in dig.items()):
            raise BuildError("wrong digests in the manifest")
