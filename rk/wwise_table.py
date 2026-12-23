"""Turns the Wwise banks (dumped to XML by wwiser) into a flat table for our own player: Game/Sound/sound.tsv

E  event   | actions
A  action  | kind, target, fade, delay
S  sound   | source, loop, delay
R  random or sequence container | mode, continuous, loop, children
W  switch  | group, default, switch=node,... pairs
L  layers  | children
M  music   | loop, mode, segments
G  music segment | duration, entry, exit, clips
X  music switch  | group, key=node pairs
Nodes from S on also have three common fields after the id: volume in dB (with all parents), pitch and the music flag.
"""

import xml.etree.ElementTree as ET


def table(xml):
    # wwiser writes one root element per bank into the same file
    with open(xml, encoding="utf-8") as f:
        r = ET.fromstring("<banks>" + f.read() + "</banks>")
    N = {}
    out = []

    def F(o, n, d=None):
        for f in o.iter("field"):
            if f.get("name") == n:
                return f.get("value")
        return d

    def All(o, n):
        return [f.get("value") for f in o.iter("field") if f.get("name") == n]

    def Obj(o, n):
        return [x for x in o.iter("object") if x.get("name") == n]

    def props(o):
        p = {}
        for b in Obj(o, "AkPropBundle"):
            k = F(b, "pID")
            v = F(b, "pValue")
            if v is None:  # a random range on top of the value, not reproduced
                continue
            for f in b.iter("field"):
                if f.get("name") == "pID":
                    k = (f.get("valuefmt") or "").split("[")[-1].rstrip("]")
            p.setdefault(k, float(v))
        return p

    for o in r.iter("object"):
        n = o.get("name") or ""
        if n.startswith("CAk") and any(f.get("name") == "ulID" for f in o):
            N.setdefault(next(f.get("value") for f in o if f.get("name") == "ulID"), (n[3:], o))

    def bus_of(i):
        while i in N:
            o = N[i][1]
            b = F(o, "OverrideBusId", "0")
            if N[i][0] == "Bus":
                return i
            i = b if b != "0" else F(o, "DirectParentID", "0")
        return "0"

    def buses(b):
        l = []
        while b in N and N[b][0] == "Bus":
            l.append(b)
            b = F(N[b][1], "OverrideBusId", "0")
        return l

    def vol(i):
        v = p = 0.0
        b = bus_of(i)
        for u in buses(b):
            q = props(N[u][1])
            v += q.get("BusVolume", 0) + q.get("Volume", 0)
        while i in N and N[i][0] != "Bus":
            q = props(N[i][1])
            v += q.get("Volume", 0) + q.get("MakeUpGain", 0)
            p += q.get("Pitch", 0)
            i = F(N[i][1], "DirectParentID", "0")
        return v, p

    RT = {i: {F(x, "RTPCID") for x in Obj(o, "RTPC")} | set(All(o, "RTPCID")) for i, (k, o) in N.items() if k == "Bus"}

    def fnv(s):
        h = 2166136261
        for c in s.lower().encode():
            h = h * 16777619 % 2**32 ^ c
        return str(h)

    MUS, SFX = fnv("Music_Volume"), fnv("SFX_Volume")

    def items(o):
        # playlist of a music container: nested items become a flat list, the outer endless loop is kept
        top = [x for x in o.iter("object") if x.get("name") == "AkMusicRanSeqPlaylistItem"]
        l = []
        for x in top:
            d = {f.get("name"): f.get("value") for f in x if f.tag == "field"}
            if d["SegmentID"] != "0":
                l.append((d["SegmentID"], d["Loop"]))
        d = {f.get("name"): f.get("value") for f in top[0] if f.tag == "field"}
        return ("0" if d["Loop"] == "0" or any(x[1] == "0" for x in l) else "1"), d["eRSType"], [x[0] for x in l]

    def row(*a):
        out.append("\t".join(str(x) for x in a))

    for i, (k, o) in N.items():
        if k == "Event":
            row("E", i, " ".join(All(o, "ulActionID")))
            continue
        if k.startswith("Action"):
            q = props(o)
            a = k[6:]
            t = F(o, "idExt", "0")
            if a == "SetState":
                row("A", i, a, F(o, "ulStateGroupID"), F(o, "ulTargetStateID"), 0)
            elif a in ("Play", "Stop", "PlayEvent"):
                row(
                    "A",
                    i,
                    a if F(o, "ulActionType") != str(0x104) else "StopAll",
                    t,
                    int(q.get("TransitionTime", 0)),
                    int(q.get("DelayTime", 0)),
                )
            continue
        if k in ("Bus", "Attenuation", "FxCustom", "FxShareSet", "ActorMixer", "MusicTrack"):
            continue
        v, p = vol(i)
        m = 1 if any(MUS in RT.get(b, ()) for b in buses(bus_of(i))) else 0
        q = props(o)
        c = [round(v, 2), round(p), m]
        ch = [x for y in Obj(o, "Children") for x in All(y, "ulChildID")]
        if k == "Sound":
            row("S", i, *c, F(o, "sourceID"), int(q.get("Loop", 1)), int(float(q.get("InitialDelay", 0)) * 1000))
        elif k == "RanSeqCntr":
            row("R", i, *c, F(o, "eMode"), F(o, "bIsContinuous"), F(o, "sLoopCount"), " ".join(All(o, "ulPlayID") or ch))
        elif k == "SwitchCntr":
            row(
                "W",
                i,
                *c,
                F(o, "ulGroupID"),
                F(o, "ulDefaultSwitch"),
                " ".join(F(x, "ulSwitchID") + "=" + ",".join(All(x, "NodeID")) for x in Obj(o, "CAkSwitchPackage"))
            )
        elif k == "LayerCntr":
            row("L", i, *c, " ".join(ch))
        elif k == "MusicRanSeqCntr":
            l, t, s = items(o)
            row("M", i, *c, l, t, " ".join(s))
        elif k == "MusicSwitchCntr":
            nodes = [x for x in Obj(o, "Node") if any(f.get("name") == "audioNodeId" for f in x)]
            row("X", i, *c, F(o, "ulGroup"), " ".join("%s=%s" % (F(x, "key"), F(x, "audioNodeId")) for x in nodes))
        elif k == "MusicSegment":
            pos = [float(x) for x in All(o, "fPosition")]
            cl = []
            for t in ch:
                if t not in N:
                    continue
                tv, _ = vol(t)
                for s in Obj(N[t][1], "AkTrackSrcInfo"):
                    cl.append(
                        "%s,%s,%s,%s,%s,%.2f"
                        % (
                            F(s, "sourceID"),
                            F(s, "fPlayAt"),
                            F(s, "fBeginTrimOffset"),
                            F(s, "fEndTrimOffset"),
                            F(s, "fSrcDuration"),
                            tv,
                        )
                    )
            row("G", i, *c, F(o, "fDuration"), min(pos or [0]), max(pos or [0]), " ".join(cl))
    return out
