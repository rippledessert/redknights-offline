#if MAC
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RKOffline
{
// Replacement of the Wwise engine: plays the sounds of the original banks (converted to ogg, with the bank structure in
// sound.tsv) through Unity
public class Sound : MonoBehaviour
{
    class Node
    {
        public char Kind;
        public float Db;
        public float Cents;
        public bool Music;
        public string[] P;
        public int Last = -1;
    }
    class Act
    {
        public string Kind;
        public uint Target, Arg;
        public int Fade, Delay;
    }
    class Voice
    {
        public AudioSource Src;
        public uint Play, Root;
        public GameObject Owner;
        public bool Owned, Loop, Music;
        public float Gain, Fade = 1, Step;
        public double Start;
    }
    static Sound me;
    static bool loaded;
    static uint nextPlay = 1;
    static readonly Dictionary<uint, Node> nodes = new Dictionary<uint, Node>();
    static readonly Dictionary<uint, uint[]> events = new Dictionary<uint, uint[]>();
    static readonly Dictionary<uint, Act> acts = new Dictionary<uint, Act>();
    static readonly Dictionary<uint, uint> states = new Dictionary<uint, uint>();
    static readonly Dictionary<string, uint> switches = new Dictionary<string, uint>();
    static readonly HashSet<uint> stopped = new HashSet<uint>();
    static readonly Dictionary<uint, uint> tunes =
        new Dictionary<uint, uint>(); // music switch containers that are playing: playing id -> current child
    static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    static readonly HashSet<string> loading = new HashSet<string>();
    static readonly List<Voice> voices = new List<Voice>();
    static readonly Stack<AudioSource> pool = new Stack<AudioSource>();
    static float music = 1, sfx = 1;
    static readonly System.Random rnd = new System.Random();
    static string Dir
    {
        get {
            return Mac.Res + "/Sound/";
        }
    }

    public static void Init(GameObject host)
    {
        me = host.AddComponent<Sound>();
        host.AddComponent<AudioListener>();
        if (loaded || !File.Exists(Dir + "sound.tsv"))
            return;
        loaded = true;
        foreach (string l in File.ReadAllLines(Dir + "sound.tsv"))
        {
            string[] p = l.Split('\t');
            if (p.Length < 3)
                continue;
            uint id = uint.Parse(p[1]);
            if (p[0] == "E")
            {
                List<uint> a = new List<uint>();
                foreach (string s in p[2].Split(' '))
                    if (s != "")
                        a.Add(uint.Parse(s));
                events[id] = a.ToArray();
            }
            else if (p[0] == "A")
            {
                if (p[2] == "SetState")
                    acts[id] = new Act { Kind = p[2], Target = uint.Parse(p[3]), Arg = uint.Parse(p[4]) };
                else
                    acts[id] =
                        new Act { Kind = p[2], Target = uint.Parse(p[3]), Fade = int.Parse(p[4]), Delay = int.Parse(p[5]) };
            }
            else
            {
                string[] r = new string[p.Length - 5];
                Array.Copy(p, 5, r, 0, r.Length);
                nodes[id] =
                    new Node { Kind = p[0][0], Db = float.Parse(p[2]), Cents = float.Parse(p[3]), Music = p[4] == "1", P = r };
            }
        }
        Mac.Write("sound: " + events.Count + " events, " + nodes.Count + " nodes, output " + AudioSettings.outputSampleRate +
                      " Hz",
                  "", LogType.Log);
    }

    // ---- calls of the game ----
    public static uint Post(uint ev, GameObject go)
    {
        uint id = nextPlay++;
        if (me != null)
            me.Run(ev, go, id);
        return id;
    }
    public static uint PostName(string ev, GameObject go) { return Post(Mac.Hash(ev), go); }
    public static void StopPlaying(uint id, int fade)
    {
        stopped.Add(id);
        tunes.Remove(id);
        foreach (Voice v in voices)
            if (v.Play == id)
                Fade(v, fade);
    }
    public static void StopObject(GameObject go)
    {
        foreach (Voice v in voices)
            if (v.Owned && v.Owner == go && !v.Music)
            {
                stopped.Add(v.Play);
                Fade(v, 100);
            }
    }
    public static void StopAll()
    {
        foreach (Voice v in voices)
        {
            stopped.Add(v.Play);
            Fade(v, 100);
        }
        tunes.Clear();
    }
    public static int SetState(uint group, uint state)
    {
        uint old;
        if (states.TryGetValue(group, out old) && old == state)
            return 1;
        states[group] = state;
        foreach (KeyValuePair<uint, uint> t in new List<KeyValuePair<uint, uint>>(tunes))
        {
            // a playing tune follows its state: the old variant fades out, the new one starts
            uint root = 0;
            foreach (Voice v in voices)
                if (v.Play == t.Key && v.Music)
                    root = v.Root;
            Node n;
            if (root == 0 || !nodes.TryGetValue(root, out n) || n.Kind != 'X' || n.P[0] != group.ToString())
                continue;
            uint c = Choose(n);
            if (c == t.Value)
                continue;
            foreach (Voice v in voices)
                if (v.Play == t.Key)
                    Fade(v, 2000);
            GameObject o = null;
            tunes.Remove(t.Key);
            me.StartCoroutine(me.Tune(c, root, t.Key, o, 0, ++tuneRun));
            runs[t.Key] = tuneRun;
            tunes[t.Key] = c;
        }
        return 1;
    }
    public static int SetStateName(string group, string state) { return SetState(Mac.Hash(group), Mac.Hash(state)); }
    public static int SetSwitch(uint group, uint state, GameObject go)
    {
        switches[group + ":" + (go == null ? 0 : go.GetInstanceID())] = state;
        return 1;
    }
    public static int SetSwitchName(string group, string state, GameObject go)
    {
        return SetSwitch(Mac.Hash(group), Mac.Hash(state), go);
    }
    public static int Param(string name, float value)
    {
        if (name == "Music_Volume")
            music = Mathf.Clamp01(value);
        else if (name == "SFX_Volume")
            sfx = Mathf.Clamp01(value);
        return 1;
    }
    public static int EventAction(uint ev, GameObject go, int fade)
    {
        uint[] a;
        if (!events.TryGetValue(ev, out a))
            return 1;
        foreach (uint i in a)
        {
            Act x;
            if (acts.TryGetValue(i, out x) && x.Kind == "Play")
                foreach (Voice v in voices)
                    if (v.Root == x.Target && (go == null || v.Owner == go))
                    {
                        stopped.Add(v.Play);
                        Fade(v, fade);
                    }
        }
        return 1;
    }

    // ---- engine ----
    static int tuneRun;
    static readonly Dictionary<uint, int> runs = new Dictionary<uint, int>();
    static void Fade(Voice v, int ms) { v.Step = -1f / Mathf.Max(0.02f, ms / 1000f); }
    void Run(uint ev, GameObject go, uint play)
    {
        uint[] a;
        if (!events.TryGetValue(ev, out a))
            return;
        foreach (uint i in a)
        {
            Act x;
            if (!acts.TryGetValue(i, out x))
                continue;
            if (x.Kind == "Play")
                Play(x.Target, x.Target, go, play, x.Fade, x.Delay);
            else if (x.Kind == "PlayEvent")
                Run(x.Target, go, play);
            else if (x.Kind == "SetState")
                SetState(x.Target, x.Arg);
            else if (x.Kind == "StopAll")
                StopAll();
            else if (x.Kind == "Stop")
                foreach (Voice v in voices)
                    if (v.Root == x.Target)
                    {
                        stopped.Add(v.Play);
                        tunes.Remove(v.Play);
                        Fade(v, x.Fade);
                    }
        }
    }
    static uint Choose(Node n)
    {
        uint s;
        states.TryGetValue(uint.Parse(n.P[0]), out s);
        uint other = 0;
        foreach (string k in n.P[1].Split(' '))
        {
            string[] q = k.Split('=');
            if (q.Length < 2)
                continue;
            if (q[0] == s.ToString())
                return uint.Parse(q[1]);
            if (q[0] == "0")
                other = uint.Parse(q[1]);
        }
        return other;
    }
    static uint U(string s)
    {
        uint r;
        uint.TryParse(s, out r);
        return r;
    }
    float Play(uint id, uint root, GameObject go, uint play, int fade, int delay)
    {
        Node n;
        if (!nodes.TryGetValue(id, out n))
            return 0;
        switch (n.Kind)
        {
        case 'S':
            StartCoroutine(One(n, root, go, play, fade, delay + int.Parse(n.P[2])));
            return 0;
        case 'L':
            foreach (string c in n.P[0].Split(' '))
                Play(U(c), root, go, play, fade, delay);
            return 0;
        case 'R':
            string[] l = n.P[3].Split(' ');
            if (n.P[1] == "1")
            {
                StartCoroutine(Chain(l, n.P[0] == "0", n.P[2] == "0", root, go, play, fade));
                return 0;
            }
            int k;
            if (n.P[0] == "1")
                k = (n.Last + 1) % l.Length;
            else
            {
                k = rnd.Next(l.Length);
                if (k == n.Last && l.Length > 1)
                    k = (k + 1) % l.Length;
            }
            n.Last = k;
            return Play(U(l[k]), root, go, play, fade, delay);
        case 'W':
            uint s;
            string g = n.P[0];
            if (!switches.TryGetValue(g + ":" + (go == null ? 0 : go.GetInstanceID()), out s) &&
                !switches.TryGetValue(g + ":0", out s) && !states.TryGetValue(U(g), out s))
                s = U(n.P[1]);
            string pick = null, def = null;
            foreach (string c in n.P[2].Split(' '))
            {
                string[] q = c.Split('=');
                if (q[0] == s.ToString())
                    pick = q[1];
                if (q[0] == n.P[1])
                    def = q[1];
            }
            pick = pick ?? def;
            if (!string.IsNullOrEmpty(pick))
                foreach (string c in pick.Split(','))
                    Play(U(c), root, go, play, fade, delay);
            return 0;
        case 'X':
            uint t = Choose(n);
            if (t != 0)
            {
                tunes[play] = t;
                runs[play] = ++tuneRun;
                StartCoroutine(Tune(t, root, play, go, fade, tuneRun));
            }
            return 0;
        case 'M':
        case 'G':
            runs[play] = ++tuneRun;
            StartCoroutine(Tune(id, root, play, go, fade, tuneRun));
            return 0;
        }
        return 0;
    }
    IEnumerator Clip(string id, bool packed)
    {
        if (clips.ContainsKey(id))
            yield break;
        while (loading.Contains(id))
        {
            yield return null;
        }
        if (clips.ContainsKey(id))
            yield break;
        loading.Add(id);
        if (File.Exists(Dir + id + ".ogg"))
        {
            WWW w = new WWW("file://" + Dir + id + ".ogg");
            yield return w;
            AudioClip c = null;
            try
            {
                c = packed ? w.GetAudioClipCompressed(false, AudioType.OGGVORBIS)
                           : w.GetAudioClip(false, false, AudioType.OGGVORBIS);
            }
            catch (Exception e)
            {
                Mac.Write("sound " + id + ": " + e.Message, "", LogType.Log);
            }
            float until = Time.realtimeSinceStartup + 5;
            while (c != null && c.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartup < until)
                yield return null;
            if (c != null)
            {
                c.name = id;
                clips[id] = c;
            }
        }
        loading.Remove(id);
    }
    static AudioSource Source()
    {
        while (pool.Count > 0)
        {
            AudioSource s = pool.Pop();
            if (s != null)
            {
                s.enabled = true;
                return s;
            }
        }
        AudioSource n = me.gameObject.AddComponent<AudioSource>();
        n.playOnAwake = false;
        n.spatialBlend = 0;
        n.bypassReverbZones = true;
        n.dopplerLevel = 0;
        return n;
    }
    static Voice Start(AudioClip c, Node n, uint root, uint play, GameObject go, int fade, bool loop, float db)
    {
        Voice v = new Voice { Src = Source(),     Play = play, Root = root,     Owner = go,
                              Owned = go != null, Loop = loop, Music = n.Music, Gain = 0.8f * Mathf.Pow(10, db / 20) };
        if (fade > 0)
        {
            v.Fade = 0;
            v.Step = 1000f / fade;
        }
        v.Src.clip = c;
        v.Src.loop = loop;
        v.Src.pitch = Mathf.Pow(2, n.Cents / 1200);
        v.Src.time = 0;
        Level(v);
        voices.Add(v);
        return v;
    }
    public static float Loudness
    {
        get {
            return Mathf.Max(music, sfx);
        }
    }
    static void Level(Voice v) { v.Src.volume = Movie.On ? 0 : Mathf.Clamp01(v.Gain * v.Fade * (v.Music ? music : sfx)); }
    IEnumerator One(Node n, uint root, GameObject go, uint play, int fade, int delay)
    {
        string id = n.P[0];
        bool owned = go != null;
        if (!clips.ContainsKey(id))
            yield return StartCoroutine(Clip(id, false));
        AudioClip c;
        if (stopped.Contains(play) || !clips.TryGetValue(id, out c))
            yield break;
        bool loop = n.P[1] == "0";
        if (loop && owned && go == null)
            yield break;
        int same = 0;
        foreach (Voice o in voices)
            if (o.Src != null && o.Src.clip == c)
                same++;
        if (same >= 4)
            yield break;
        Voice v = Start(c, n, root, play, go, fade, loop, n.Db);
        v.Start = AudioSettings.dspTime + delay / 1000.0;
        if (delay > 0)
            v.Src.PlayDelayed(delay / 1000f);
        else
            v.Src.Play();
    }
    IEnumerator Chain(string[] l, bool random, bool endless, uint root, GameObject go, uint play, int fade)
    {
        bool owned = go != null;
        do
            foreach (string c in l)
            {
                if (stopped.Contains(play) || owned && go == null)
                    yield break;
                string x = random ? l[rnd.Next(l.Length)] : c;
                Play(U(x), root, go, play, fade, 0);
                float until = Time.realtimeSinceStartup + 6;
                yield return null;
                Node n;
                float len = 0.2f;
                AudioClip a;
                if (nodes.TryGetValue(U(x), out n) && n.Kind == 'S')
                {
                    while (!clips.TryGetValue(n.P[0], out a) && Time.realtimeSinceStartup < until)
                        yield return null;
                    if (a != null)
                        len = a.length;
                }
                yield return new WaitForSecondsRealtime(len);
            }
        while (endless);
    }
    // Music: segments follow one another at their exit and entry marks, the tail of one sounds over the beginning of the next
    IEnumerator Tune(uint id, uint root, uint play, GameObject go, int fade, int run)
    {
        Node n;
        if (!nodes.TryGetValue(id, out n))
            yield break;
        string[] segs;
        bool endless = false;
        if (n.Kind == 'G')
            segs = new string[] { id.ToString() };
        else if (n.Kind == 'M')
        {
            segs = n.P[2].Split(' ');
            endless = n.P[0] == "0";
        }
        else
        {
            Play(id, root, go, play, fade, 0);
            yield break;
        }
        double at = -1;
        bool first = true;
        do
            for (int i = 0; i < segs.Length; i++)
            {
                Node s;
                if (!nodes.TryGetValue(U(segs[i]), out s) || s.Kind != 'G')
                    continue;
                float dur = float.Parse(s.P[0]) / 1000, entry = float.Parse(s.P[1]) / 1000, exit = float.Parse(s.P[2]) / 1000;
                if (exit <= entry)
                    exit = dur;
                string[] cl = s.P[3].Split(' ');
                foreach (string c in cl)
                    if (c != "")
                        yield return StartCoroutine(Clip(c.Split(',')[0], true));
                if (at < 0)
                    at = AudioSettings.dspTime + 0.1 + entry;
                double zero = at - entry;
                if (zero < AudioSettings.dspTime)
                {
                    at += AudioSettings.dspTime + 0.05 - zero;
                    zero = at - entry;
                }
                int now;
                if (stopped.Contains(play) || !runs.TryGetValue(play, out now) || now != run)
                    yield break;
                foreach (string c in cl)
                {
                    if (c == "")
                        continue;
                    string[] q = c.Split(',');
                    AudioClip a;
                    if (!clips.TryGetValue(q[0], out a))
                        continue;
                    float pa = float.Parse(q[1]) / 1000, b = float.Parse(q[2]) / 1000, e = float.Parse(q[3]) / 1000,
                          d = float.Parse(q[4]) / 1000;
                    Voice v = Start(a, s, root, play, go, first ? fade : 0, false, float.Parse(q[5]));
                    v.Music = true;
                    v.Start = zero + pa + b;
                    v.Src.time = Mathf.Clamp(b, 0, a.length - 0.01f);
                    v.Src.PlayScheduled(v.Start);
                    v.Src.SetScheduledEndTime(v.Start + d - b + e);
                }
                first = false;
                at = zero + exit;
                while (AudioSettings.dspTime < at - 1.5)
                {
                    if (stopped.Contains(play) || !runs.TryGetValue(play, out now) || now != run)
                        yield break;
                    yield return null;
                }
            }
        while (endless);
    }
    float check;
    void Update()
    {
        for (int i = voices.Count - 1; i >= 0; i--)
        {
            Voice v = voices[i];
            if (v.Step != 0)
            {
                v.Fade = Mathf.Clamp01(v.Fade + v.Step * Time.unscaledDeltaTime);
                if (v.Step > 0 && v.Fade >= 1)
                    v.Step = 0;
            }
            if (v.Loop && v.Owned && v.Owner == null && v.Step >= 0)
                Fade(v, 200);
            bool end = v.Step < 0 && v.Fade <= 0 || !v.Src.isPlaying && AudioSettings.dspTime > v.Start + 0.3;
            if (end)
            {
                v.Src.Stop();
                v.Src.clip = null;
                v.Src.enabled = false;
                pool.Push(v.Src);
                voices.RemoveAt(i);
            }
            else
                Level(v);
        }
        if (Time.realtimeSinceStartup < check)
            return;
        check = Time.realtimeSinceStartup + 1;
        AudioListener mine = GetComponent<AudioListener>();
        foreach (AudioListener l in FindObjectsOfType<AudioListener>())
            if (l != mine && l.enabled)
                l.enabled = false;
    }
    public static string Report()
    {
        string r = "";
        foreach (Voice v in voices)
            r +=
                (v.Src.clip == null ? "?" : v.Src.clip.name) + (v.Music ? "(music " : "(") + v.Src.volume.ToString("0.00") + ") ";
        return voices.Count + " voices: " + r;
    }
}
}
#endif
