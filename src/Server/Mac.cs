#if MAC
using System;
using System.IO;
using UnityEngine;

// Types that only the phone players have; the patcher redirects the game's references here
namespace UnityEngine
{
public enum FullScreenMovieControlMode
{
    Full,
    Minimal,
    CancelOnInput,
    Hidden
}
public enum FullScreenMovieScalingMode
{
    None,
    AspectFit,
    AspectFill,
    Fill
}
public static class Handheld
{
    public static bool PlayFullScreenMovie(string path, Color color, FullScreenMovieControlMode control,
                                           FullScreenMovieScalingMode scaling)
    {
        RKOffline.Boot.Log("movie skipped: " + path);
        return true;
    }
    public static void Vibrate() {}
}
}

namespace RKOffline
{
// Everything that differs between the phone and the desktop player
public static class Mac
{
    static string save;
    // Game resources live inside the application
    public static string Res
    {
        get {
            return Application.dataPath + "/Game";
        }
    }
    // Saves, logs and settings: next to the application when the folder "RedKnights-Data" exists there, otherwise in the user's
    // library
    public static string Save
    {
        get {
            if (save == null)
            {
                string near = Path.GetFullPath(Application.dataPath + "/../../RedKnights-Data");
                save = Directory.Exists(near) ? near : Application.persistentDataPath;
                Directory.CreateDirectory(save);
            }
            return save;
        }
    }
    public static string Streaming
    {
        get {
            return "file://" + Application.streamingAssetsPath;
        }
    }
    public static bool NeedExtract
    {
        get {
            return false;
        }
    }

    // Wwise event ids are FNV-1 hashes of the lower-case name
    public static uint Hash(string s)
    {
        uint h = 2166136261;
        foreach (char c in s.ToLowerInvariant())
            h = h * 16777619 ^ (byte)c;
        return h;
    }
    // Mouse of the game: the real one, or a scripted press from the command file
    static int f0 = -1, f1;
    static Vector3 a, b;
    public static void Press(Vector3 from, Vector3 to, int frames)
    {
        a = from;
        b = to;
        f0 = Time.frameCount + 3;
        f1 = f0 + frames;
    }
    public static bool Busy
    {
        get {
            return f0 >= 0 && Time.frameCount <= f1 + 3;
        }
    }
    public static Vector3 MousePos()
    {
        if (!Busy)
            return Input.mousePosition;
        return Vector3.Lerp(a, b, (Time.frameCount - f0 - 2f) / Math.Max(1, f1 - f0 - 4));
    }
    public static bool RawDown() { return Busy ? Time.frameCount == f0 : Input.GetMouseButtonDown(0); }
    public static bool MouseDown(int k)
    {
        return !Movie.On && (Busy ? k == 0 && Time.frameCount == f0 : Input.GetMouseButtonDown(k));
    }
    public static bool Mouse(int k)
    {
        return !Movie.On && (Busy ? k == 0 && Time.frameCount >= f0 && Time.frameCount < f1 : Input.GetMouseButton(k));
    }
    public static bool MouseUp(int k) { return Busy ? k == 0 && Time.frameCount == f1 : Input.GetMouseButtonUp(k); }
    // The bundles already lie on the disk: the engine's own cache would only keep a second (and possibly outdated) copy
    public static WWW Bundle(string url, Hash128 hash, uint crc) { return new WWW(url); }
    public static WWW Bundle(string url, Hash128 hash) { return new WWW(url); }
    public static WWW Bundle(string url, int version, uint crc) { return new WWW(url); }
    public static WWW Bundle(string url, int version) { return new WWW(url); }
    // The folder of the streaming files lies inside "Contents/Resources", which the game takes for its built-in resources
    public static string Text(string path)
    {
        path = Plain(path);
        if (path.IndexOf("/StreamingAssets/") < 0)
            return null;
        try
        {
            return File.ReadAllText(path, System.Text.Encoding.UTF8);
        }
        catch (IOException)
        {
            return "";
        }
    }
    public static void Begin(MonoBehaviour host, Component player, System.Collections.IEnumerator next)
    {
        if (player != null)
            player.gameObject.SetActive(false);
        host.StartCoroutine(Opening(next));
    }
    static System.Collections.IEnumerator Opening(System.Collections.IEnumerator next)
    {
        System.Collections.IEnumerator m = Movie.Play("Movies/NCSOFT_CI.mp4");
        while (m.MoveNext())
            yield return m.Current;
        while (next.MoveNext())
            yield return next.Current;
    }
    public static string Plain(string path) { return path.StartsWith("file://") ? path.Substring(7) : path; }
    // The game reads numbers in the format of the system language: "0.5" cannot be read when the language uses a comma
    public static void Neutral()
    {
        System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
    }
    static string log0;
    static bool hooked;
    static StreamWriter log;
    // The earliest script calls this: every engine message goes to our own log, and a helper object watches for commands
    public static void Hook()
    {
        if (hooked)
            return;
        hooked = true;
        log0 = System.Threading.Thread.CurrentThread.CurrentCulture.Name;
        Neutral();
        Caching.CleanCache();
        log = new StreamWriter(Save + "/game.log", false);
        log.AutoFlush = true;
        Application.logMessageReceivedThreaded += Write;
        log.WriteLine("screen " + Screen.width + "x" + Screen.height + " " + SystemInfo.graphicsDeviceVersion + " " + log0);
        GameObject g = new GameObject("RKMac");
        UnityEngine.Object.DontDestroyOnLoad(g);
        g.AddComponent<MacHelper>();
        Sound.Init(g);
    }
    public static void Write(string text, string stack, LogType type)
    {
        lock (log) log.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff ") + type + ": " + text +
                                 (type == LogType.Log ? "" : "\n" + stack));
    }
}
// Full-screen movies, converted to ogg. Any click or key skips
public class Movie : MonoBehaviour
{
    public static bool On;
    MovieTexture v;
    Texture black;
    public static System.Collections.IEnumerator Play(string path)
    {
        int k = path == null ? -1 : path.IndexOf("Movies/");
        string f = k < 0 ? "" : Application.streamingAssetsPath + "/" + path.Substring(k).Replace(".mp4", ".ogv");
        if (!File.Exists(f))
        {
            Mac.Write("no movie " + path, "", LogType.Log);
            yield break;
        }
        On = true;
        GameObject g = new GameObject("RKMovie");
        UnityEngine.Object.DontDestroyOnLoad(g);
        Movie m = g.AddComponent<Movie>();
        AudioSource a = g.AddComponent<AudioSource>();
        a.playOnAwake = false;
        a.spatialBlend = 0;
        WWW w = new WWW("file://" + f);
        m.v = WWWAudioExtensions.GetMovieTexture(w);
        float t = Time.realtimeSinceStartup;
        while (m.v != null && !m.v.isReadyToPlay && string.IsNullOrEmpty(w.error) && Time.realtimeSinceStartup - t < 10)
            yield return null;
        if (m.v != null && m.v.isReadyToPlay)
        {
            while (!w.isDone)
                yield return null;
            m.v.loop = false;
            a.clip = m.v.audioClip;
            a.volume = Sound.Loudness;
            m.v.Play();
            a.Play();
            t = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t < 200)
            {
                float n = Time.realtimeSinceStartup - t;
                if (n > 0.7f && (Mac.RawDown() || Input.anyKeyDown))
                    break;
                if (n > 2 && !m.v.isPlaying)
                    break;
                yield return null;
            }
            Mac.Write("movie " + path + " ended at " + (Time.realtimeSinceStartup - t), "", LogType.Log);
            m.v.Stop();
        }
        else
            Mac.Write("movie failed: " + f + " " + w.error, "", LogType.Log);
        UnityEngine.Object.Destroy(g);
        yield return null;
        On = false;
    }
    void OnGUI()
    {
        GUI.depth = -10000;
        if (black == null)
        {
            Texture2D b = new Texture2D(1, 1);
            b.SetPixel(0, 0, Color.black);
            b.Apply();
            black = b;
        }
        Rect r = new Rect(0, 0, Screen.width, Screen.height);
        GUI.DrawTexture(r, black);
        if (v != null && v.isPlaying)
            GUI.DrawTexture(r, v, ScaleMode.ScaleToFit, false);
    }
}
// Test helper: commands are read from "cmd.txt" in the save folder when the folder lies next to the application
public class MacHelper : MonoBehaviour
{
    float next;
    int shots;
    void Update()
    {
        if (Time.realtimeSinceStartup < next)
            return;
        next = Time.realtimeSinceStartup + 0.5f;
        string p = Mac.Save + "/cmd.txt";
        if (!File.Exists(p))
            return;
        string[] lines = File.ReadAllLines(p);
        File.Delete(p);
        StartCoroutine(Run(lines));
    }
    System.Collections.IEnumerator Run(string[] lines)
    {
        foreach (string l in lines)
        {
            string[] w = l.Trim().Split(' ');
            Mac.Write("cmd " + l, "", LogType.Log);
            if (w[0] == "quit")
                Application.Quit();
            else if (w[0] == "wait")
                yield return new WaitForSecondsRealtime(float.Parse(w[1]));
            else if (w[0] == "shot")
            {
                Application.CaptureScreenshot(Mac.Save + "/shot" + (shots++ % 10) + ".png");
                yield return null;
                yield return null;
            }
            else if (w[0] == "tap" || w[0] == "drag")
            {
                float x = Screen.width / 1280f, y = Screen.height / 720f;
                Vector3 p = new Vector3(float.Parse(w[1]) * x, Screen.height - float.Parse(w[2]) * y, 0),
                        q = w[0] == "tap" ? p : new Vector3(float.Parse(w[3]) * x, Screen.height - float.Parse(w[4]) * y, 0);
                Mac.Press(p, q, w[0] == "tap" ? 5 : 25);
                while (Mac.Busy)
                    yield return null;
            }
            else if (w[0] == "sound")
                Mac.Write(Sound.Report(), "", LogType.Log);
            else if (w[0] == "until")
            {
                float t = Time.realtimeSinceStartup + 60;
                while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != w[1] && Time.realtimeSinceStartup < t)
                    yield return null;
            }
            else if (w[0] == "speed")
                Time.timeScale = float.Parse(w[1]);
            else if (w[0] == "scene")
                Mac.Write("scene " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, "", LogType.Log);
        }
    }
}
}
#endif
