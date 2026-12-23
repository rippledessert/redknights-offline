using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using ICSharpCode.SharpZipLib.GZip;

namespace RKOffline
{
// Loopback HTTP endpoint living inside the game process
public static class Boot
{
    public const int Port = 18610;
    public static string ListUrl = "http://127.0.0.1:18610/list";
    static readonly object gate = new object();
    static TcpListener listener;
    static Game game;
    static string logPath;

    public static void Start(string dir)
    {
        lock (gate)
        {
            if (listener != null)
                return;
            Directory.CreateDirectory(dir);
            logPath = Path.Combine(dir, "offline.log");
            string save = Path.Combine(dir, "offline-save.json");
            Stream test = typeof(Boot).Assembly.GetManifestResourceStream("test.json");
            if (test != null)
                using (StreamReader r = new StreamReader(
                           test, Encoding.UTF8)) // test build: a prepared save in its own file, the real one is not touched
                {
                    string z = r.ReadToEnd();
                    save = Path.Combine(dir, "test-save-" + (uint)z.GetHashCode() + ".json");
                    if (!File.Exists(save))
                        File.WriteAllText(save, z);
                    Log("TEST SAVE " + save);
                }
            using (StreamReader r = new StreamReader(typeof(Boot).Assembly.GetManifestResourceStream("data.tsv"), Encoding.UTF8))
                game = new Game(new Data(r), save, Environment.TickCount) { Log = Log };
            TcpListener l = new TcpListener(IPAddress.Loopback, Port);
            l.Start();
            listener = l;
            Thread t = new Thread(Loop);
            t.IsBackground = true;
            t.Start();
            Log("started");
        }
    }
    // Questions of the client patches to the running game
#if BOT
    public static void Cheat(string[] w) { lock (gate) game.Cheat(w); }
    public static string State() { lock (gate) return game.State(); }
    public static string NextStage() { lock (gate) return game.NextStage(); }
#endif
    public static bool Unlocked(string key) { lock (gate) return game != null && game.Unlocked(key); }
    public static string RaidPart(string seq) { lock (gate) return game == null ? "" : game.RaidPart(seq); }
    public static void Log(string s)
    {
        try
        {
            if (logPath != null)
                lock (gate) File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\n");
        }
        catch (IOException)
        {
        }
    }

    // Localization files keep the columns KEY,Korean,English,Japanese,ChineseTraditional,ChineseSimplified. About 11% of the
    // English cells are empty: fill them with our own text (en.tsv) or, failing that, with the Chinese one so that nothing is
    // blank.
    static Dictionary<string, string> own;
    public static byte[] Csv(byte[] raw)
    {
        try
        {
            if (raw == null || raw.Length == 0)
                return raw;
            if (own == null)
            {
                own = new Dictionary<string, string>();
                Stream e = typeof(Boot).Assembly.GetManifestResourceStream("en.tsv");
                if (e != null)
                    using (StreamReader r = new StreamReader(e, Encoding.UTF8))
                    {
                        string l;
                        while ((l = r.ReadLine()) != null)
                        {
                            int i = l.IndexOf('\t');
                            if (i > 0)
                                own[l.Substring(0, i)] = l.Substring(i + 1);
                        }
                    }
            }
            string t = Encoding.UTF8.GetString(raw);
            if (t.Length > 0 && t[0] == '\uFEFF')
                t = t.Substring(1);
            StringBuilder o = new StringBuilder(t.Length + 1024);
            List<string> row = new List<string>();
            StringBuilder c = new StringBuilder();
            bool q = false;
            for (int i = 0; i <= t.Length; i++)
            {
                char x = i < t.Length ? t[i] : '\n';
                if (q && i < t.Length)
                {
                    if (x != '"')
                        c.Append(x);
                    else if (i + 1 < t.Length && t[i + 1] == '"')
                    {
                        c.Append('"');
                        i++;
                    }
                    else
                        q = false;
                    continue;
                }
                if (x == '"' && c.Length == 0)
                {
                    q = true;
                    continue;
                }
                if (x == ',')
                {
                    row.Add(c.ToString());
                    c.Length = 0;
                    continue;
                }
                if (x == '\r')
                    continue;
                if (x != '\n')
                {
                    c.Append(x);
                    continue;
                }
                row.Add(c.ToString());
                c.Length = 0;
                if (row.Count > 1)
                    Fix(row, o);
                row.Clear();
            }
            return Encoding.UTF8.GetBytes(o.ToString());
        }
        catch (Exception e)
        {
            if (logPath != null)
                Log("csv: " + e);
            return raw;
        }
    }
    static void Fix(List<string> r, StringBuilder o)
    {
        string v;
        if (r.Count >= 6 && r[0] != "KEY")
        {
            if (own.TryGetValue(r[0], out v))
                r[2] = v;
            else if (r[0] == "FontName")
                r[2] = r[5];
            else if (r[2].Trim() == "" || r[2].Trim() == "\uC601\uC5B4")
                r[2] = r[5].Trim() != "" ? r[5] : r[4].Trim() != "" ? r[4] : r[1];
        }
        for (int i = 0; i < r.Count; i++)
        {
            if (i > 0)
                o.Append(',');
            if (r[i].IndexOf(',') >= 0 || r[i].IndexOf('"') >= 0 || r[i].IndexOf('\n') >= 0)
                o.Append('"').Append(r[i].Replace("\"", "\"\"")).Append('"');
            else
                o.Append(r[i]);
        }
        o.Append('\n');
    }

    static void Loop()
    {
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        while (true)
        {
            try
            {
                TcpClient c = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(delegate { Serve(c); });
            }
            catch (Exception e)
            {
                Log("accept: " + e.Message);
                Thread.Sleep(100);
            }
        }
    }

    static void Serve(TcpClient c)
    {
        try
        {
            using (c)
            {
                c.ReceiveTimeout = 15000;
                NetworkStream s = c.GetStream();
                MemoryStream head = new MemoryStream();
                int m = 0;
                while (m < 4)
                {
                    int b = s.ReadByte();
                    if (b < 0)
                        return;
                    head.WriteByte((byte)b);
                    m = b == "\r\n\r\n"[m] ? m + 1 : b == '\r' ? 1 : 0;
                    if (head.Length > 65536)
                        return;
                }
                string h = Encoding.ASCII.GetString(head.ToArray());
                int len = 0;
                foreach (string line in h.Split('\n'))
                {
                    string t = line.Trim();
                    if (t.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        len = int.Parse(t.Substring(15).Trim());
                    if (t.StartsWith("Expect:", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] k = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                        s.Write(k, 0, k.Length);
                    }
                }
                byte[] body = new byte[len];
                int got = 0;
                while (got < len)
                {
                    int n = s.Read(body, got, len - got);
                    if (n <= 0)
                        return;
                    got += n;
                }
                byte[] reply;
                string type = "text/plain";
                if (h.StartsWith("GET /list"))
                    reply = Encoding.UTF8.GetBytes("android,,,Offline,127.0.0.1," + Port + ",0,,127.0.0.1,1\n");
                else if (h.StartsWith("POST /watermelon"))
                {
                    reply = Zip(game.Handle(Unzip(body)));
                    type = "application/octet-stream";
                }
                else
                    reply = new byte[0];
                byte[] o = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: " + type +
                                                   "\r\nContent-Length: " + reply.Length + "\r\nConnection: close\r\n\r\n");
                s.Write(o, 0, o.Length);
                s.Write(reply, 0, reply.Length);
                s.Flush();
            }
        }
        catch (Exception e)
        {
            Log("serve: " + e);
        }
    }
    public static byte[] Zip(string t)
    {
        byte[] b = Encoding.UTF8.GetBytes(t);
        MemoryStream m = new MemoryStream();
        using (GZipOutputStream z = new GZipOutputStream(m)) z.Write(b, 0, b.Length);
        return m.ToArray();
    }
    public static string Unzip(byte[] b)
    {
        using (GZipInputStream z = new GZipInputStream(new MemoryStream(b))) using (
            StreamReader r = new StreamReader(z, Encoding.UTF8)) return r.ReadToEnd();
    }
}
}
