"""Converts Unity 5.6 player files and asset bundles built for Android into files for the macOS OpenGL player.

The build target is changed, the GLES3 variants of all shaders become OpenGL Core ones and ETC textures become DXT.
"""

import os
import re
import struct

import etcpak
import lz4.block
import texture2ddecoder as T2
import UnityPy

ANDROID, MAC = 13, 2  # build targets
HEAD = "#version 150\n#extension GL_ARB_explicit_attrib_location : require\n#extension GL_ARB_shader_bit_encoding : enable\n"


def glsl(src):
    s = src.replace("#version 300 es", HEAD).replace("#version 310 es", HEAD.replace("150", "410"))
    s = re.sub(r"^\s*precision\s+\w+\s+\w+;\s*$", "", s, flags=re.M)
    s = re.sub(r"\b(highp|mediump|lowp)\b ?", "", s)
    if "samplerExternalOES" in s:
        s = s.replace("samplerExternalOES", "sampler2D")
    s = re.sub(r"^#extension GL_(EXT|OES|NV|ARM)_\w+.*$", "", s, flags=re.M)
    return s


def shader(t):
    # t: type tree of the shader; returns False when there is nothing to convert
    P = t["platforms"]
    if 15 in P:
        return False
    if 9 not in P:
        raise ValueError("no GLES3 variant: %s %s" % (t["m_ParsedForm"]["m_Name"], P))
    i = P.index(9)
    o, c, n = t["offsets"][i], t["compressedLengths"][i], t["decompressedLengths"][i]
    raw = bytes(t["compressedBlob"])
    b = lz4.block.decompress(raw[o : o + c], uncompressed_size=n)
    cnt = struct.unpack_from("<i", b)[0]
    ent = [struct.unpack_from("<ii", b, 4 + 8 * k) for k in range(cnt)]
    out = bytearray(4 + 8 * cnt)
    struct.pack_into("<i", out, 0, cnt)
    done = {}
    for k, (a, l) in enumerate(ent):
        if (a, l) not in done:
            x = b[a : a + l]
            ver, typ = struct.unpack_from("<ii", x)
            if typ not in (2, 3, 4):
                raise ValueError("unexpected program type %d" % typ)
            p = 24
            kw = struct.unpack_from("<i", x, p)[0]
            p += 4
            for _ in range(kw):
                z = struct.unpack_from("<i", x, p)[0]
                p += 4 + (z + 3 & ~3)
            z = struct.unpack_from("<i", x, p)[0]
            code = x[p + 4 : p + 4 + z]
            tail = x[p + 4 + (z + 3 & ~3) :]
            new = glsl(code.decode("utf-8", "surrogateescape")).encode("utf-8", "surrogateescape")
            y = (
                struct.pack("<ii", ver, 6 if typ == 4 else 7)
                + x[8:p]
                + struct.pack("<i", len(new))
                + new
                + b"\0" * (-len(new) % 4)
                + tail
            )
            done[a, l] = (len(out), len(y))
            out += y
            out += b"\0" * (-len(out) % 4)
        struct.pack_into("<ii", out, 4 + 8 * k, *done[a, l])
    z = lz4.block.compress(bytes(out), mode="high_compression", store_size=False)
    t["platforms"], t["offsets"], t["compressedLengths"], t["decompressedLengths"], t["compressedBlob"] = (
        [15],
        [0],
        [len(z)],
        [len(out)],
        type(t["compressedBlob"])(z),
    )
    for ss in t["m_ParsedForm"]["m_SubShaders"]:
        for q in ss["m_Passes"]:
            for g in ("progVertex", "progFragment", "progGeometry", "progHull", "progDomain"):
                v = q[g]["m_SubPrograms"] = [u for u in q[g]["m_SubPrograms"] if u["m_GpuProgramType"] in (2, 3, 4)]
                for u in v:
                    u["m_GpuProgramType"] = 6 if u["m_GpuProgramType"] == 4 else 7
    return True


# The Mac player unpacks the phones' ETC textures incorrectly and slowly: store them as DXT. The decoder gives BGRA pixels, the encoder wants RGBA
ETC = {34: (T2.decode_etc1, 8, 0), 45: (T2.decode_etc2, 8, 0), 46: (T2.decode_etc2a1, 8, 1), 47: (T2.decode_etc2a8, 16, 1)}


def texture(t):
    if t["m_TextureFormat"] not in ETC:
        return False
    dec, bs, alpha = ETC[t["m_TextureFormat"]]
    d = bytes(t["image data"])
    q = 0
    out = bytearray()
    if (t.get("m_StreamData") or {}).get("path"):
        raise ValueError("streamed texture " + t["m_Name"])
    for _ in range(t.get("m_ImageCount", 1)):
        for k in range(t.get("m_MipCount", 1)):
            w, h = max(1, t["m_Width"] >> k) + 3 & ~3, max(1, t["m_Height"] >> k) + 3 & ~3
            n = w * h // 16 * bs
            x = bytearray(dec(d[q : q + n], w, h))
            x[0::4], x[2::4] = x[2::4], x[0::4]
            x = bytes(x)
            q += n
            out += etcpak.compress_bc3(x, w, h) if alpha else etcpak.compress_bc1(x, w, h)
    if q != len(d):
        raise ValueError("texture size %d of %d: %s" % (q, len(d), t["m_Name"]))
    t["image data"] = bytes(out)
    t["m_TextureFormat"] = 12 if alpha else 10
    t["m_CompleteImageSize"] = len(out) // t.get("m_ImageCount", 1)
    return True


def serialized(f):
    f._m_target_platform = MAC
    n = 0
    for o in f.objects.values():
        if o.type.name == "Shader":
            t = o.read_typetree()
            if shader(t):
                o.save_typetree(t)
                n += 1
        elif o.type.name in ("Texture2D", "Cubemap"):
            t = o.read_typetree()
            if texture(t):
                o.save_typetree(t)
    f.mark_changed() if hasattr(f, "mark_changed") else None
    return n


def convert(src, dst):
    e = UnityPy.load(src)
    n = 0
    top = e.file
    fs = [top] if type(top).__name__ == "SerializedFile" else list(top.files.values())
    for f in fs:
        if type(f).__name__ == "SerializedFile":
            n += serialized(f)
    os.makedirs(os.path.dirname(dst) or ".", exist_ok=True)
    data = top.save(packer="lz4") if type(top).__name__ == "BundleFile" else top.save()
    open(dst, "wb").write(data)
    return n
