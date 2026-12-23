#if BOT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RKOffline
{
// Test builds only: runs the game faster and plays it by itself. Real touch events are sent to the activity, so a button counts
// as working only if a finger would really reach it. The script is the embedded bot.txt, one step per line.
public static class Bot
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                             BindingFlags.FlattenHierarchy;
    static string[] script;
    static int at, wins, losses, taps;
    static float speed = 1, set = 1, normal = 1, next, since, pausedAt;
    static string last = "";
    static Assembly game;
    static bool broken;
    static readonly Dictionary<string, int> stuck = new Dictionary<string, int>();
    static float Real
    {
        get {
            return Time.realtimeSinceStartup;
        }
    }

    public static void Tick(Assembly a)
    {
        if (broken)
            return;
        game = a;
        try
        {
            if (script == null)
            {
                Stream s = typeof(Bot).Assembly.GetManifestResourceStream("bot.txt");
                if (s == null)
                {
                    broken = true;
                    return;
                }
                using (StreamReader r = new StreamReader(s)) script = r.ReadToEnd().Replace("\r", "").Split('\n');
                Say("script of " + script.Length + " lines");
                since = Real;
            }
            // The game sets its own speeds (1, 1.7, pause): multiply whatever it has just set
            if (Time.timeScale != set)
                normal = Time.timeScale;
            float want = normal > 0 ? Math.Min(100, normal * speed) : 0;
            if (Time.timeScale != want)
            {
                Time.timeScale = want;
            }
            set = Time.timeScale;
            Time.maximumDeltaTime = 0.34f * Math.Max(1, speed);
            if (Input.touchCount > 0 || Input.GetMouseButton(0))
                seenTouch = true;
            if (!direct && lastTap > 0 && !seenTouch && Real - lastTap > 1.5f)
            {
                direct = true;
                Say("touches are not delivered, pressing objects directly");
                Push();
                lastTap = 0;
            }
            if (Real < next)
                return;
            next = Real + 0.35f;
            Step();
        }
        catch (Exception e)
        {
            Say("error " + e);
            next = Real + 2;
        }
    }
    static void Say(string s) { Boot.Log("bot: " + s); }
    static Type Ty(string n) { return game.GetType(n) ?? game.GetType("AofeiZhuoyou." + n); }
    static object Get(object o, string f)
    {
        if (o == null)
            return null;
        Type t = o is Type ? (Type)o : o.GetType();
        object x = o is Type ? null : o;
        for (; t != null; t = t.BaseType)
        {
            FieldInfo i = t.GetField(f, All);
            if (i != null)
                return i.GetValue(x);
            PropertyInfo p = t.GetProperty(f, All);
            if (p != null)
                return p.GetValue(x, null);
        }
        return null;
    }
    static Component Find(string type)
    {
        Type t = Ty(type);
        return t == null ? null : UnityEngine.Object.FindObjectOfType(t) as Component;
    }

    // ---- touching
    static Vector3 Point(GameObject g)
    {
        Camera c = null;
        foreach (Camera x in Camera.allCameras)
            if ((x.cullingMask & (1 << g.layer)) != 0 && x.GetComponent(Ty("UICamera")) != null)
                c = x;
        if (c == null)
            return new Vector3(-1, -1);
        Collider b = g.GetComponent<Collider>();
        return c.WorldToScreenPoint(b != null ? b.bounds.center : g.transform.position);
    }
    static bool Inside(Vector3 p) { return p.x > 2 && p.y > 2 && p.x < Screen.width - 2 && p.y < Screen.height - 2; }
    static GameObject Under(Vector3 p)
    {
        Type t = Ty("UICamera");
        MethodInfo m = t.GetMethod("Raycast", All, null, new Type[] { typeof(Vector3) }, null);
        if (!(bool)m.Invoke(null, new object[] { p }))
            return null;
        return Get(t, "hoveredObject") as GameObject;
    }
    // If the system does not deliver our touches, press the object under the finger the way the interface library does
    static bool direct, seenTouch;
    static float lastTap;
    static GameObject under;
    static void Push()
    {
        next = Real + 0.6f;
        if (under == null)
            return;
        under.SendMessage("OnPress", true, SendMessageOptions.DontRequireReceiver);
        under.SendMessage("OnPress", false, SendMessageOptions.DontRequireReceiver);
        under.SendMessage("OnClick", SendMessageOptions.DontRequireReceiver);
    }
    static Vector3 finger = new Vector3(-1, -1);
    public static Vector3 Mouse() { return finger.x >= 0 ? finger : Input.mousePosition; }
    static void Tap(Vector3 p, string why)
    {
        finger = p;
        taps++;
        last = why;
        seenTouch = false;
        lastTap = Real;
        under = Under(p);
        if (direct)
        {
            Boot.Log("bot: push " + (int)p.x + " " + (int)(Screen.height - p.y) + " " + why);
            Push();
            return;
        }
        float w = Screen.width, h = Screen.height;
        AndroidJavaObject act;
        using (AndroidJavaClass u = new AndroidJavaClass("com.unity3d.player.UnityPlayer")) act =
            u.GetStatic<AndroidJavaObject>("currentActivity");
        float vw, vh;
        using (AndroidJavaObject win = act.Call<AndroidJavaObject>("getWindow")) using (
            AndroidJavaObject v = win.Call<AndroidJavaObject>("getDecorView"))
        {
            vw = v.Call<int>("getWidth");
            vh = v.Call<int>("getHeight");
        }
        float x = p.x / w * vw, y = (1 - p.y / h) * vh;
        Boot.Log("bot: tap " + (int)x + " " + (int)y + " " + why);
        act.Call("runOnUiThread", new AndroidJavaRunnable(delegate {
                     try
                     {
                         using (AndroidJavaClass me = new AndroidJavaClass("android.view.MotionEvent")) using (
                             AndroidJavaClass clk = new AndroidJavaClass("android.os.SystemClock"))
                         {
                             long t = clk.CallStatic<long>("uptimeMillis");
                             AndroidJavaObject d = me.CallStatic<AndroidJavaObject>("obtain", t, t, 0, x, y, 0);
                             d.Call("setSource", 0x1002);
                             act.Call<bool>("dispatchTouchEvent", d);
                             System.Threading.Thread.Sleep(90);
                             AndroidJavaObject e = me.CallStatic<AndroidJavaObject>("obtain", t, t + 90, 1, x, y, 0);
                             e.Call("setSource", 0x1002);
                             act.Call<bool>("dispatchTouchEvent", e);
                         }
                     }
                     catch (Exception e)
                     {
                         Boot.Log("bot: touch " + e);
                     }
                 }));
        next = Real + 0.6f;
    }
    // Buttons that call a method and can be reached by a finger
    static List<Component> Buttons(string call, bool reach)
    {
        List<Component> l = new List<Component>();
        Type bt = Ty("UIButton");
        FieldInfo click = bt.GetField("onClick", All);
        Type et = Ty("EventDelegate");
        FieldInfo target = et.GetField("mTarget", All), method = et.GetField("mMethodName", All);
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(bt))
        {
            IList d = click.GetValue(o) as IList;
            if (d == null)
                continue;
            bool hit = false;
            foreach (object e in d)
            {
                Component t = target.GetValue(e) as Component;
                if (t != null && (call == t.GetType().Name + "." + method.GetValue(e)))
                    hit = true;
            }
            if (!hit)
                continue;
            Component c = (Component)o;
            if (!reach)
            {
                l.Add(c);
                continue;
            }
            Vector3 p = Point(c.gameObject);
            if (!Inside(p))
                continue;
            GameObject u = Under(p);
            if (u != null && (u == c.gameObject || u.transform.IsChildOf(c.transform) || c.transform.IsChildOf(u.transform)))
                l.Add(c);
        }
        l.Sort(delegate(Component a, Component b) { return Name(a.transform).CompareTo(Name(b.transform)); });
        return l;
    }
    static string Name(Transform t)
    {
        string s = t.name;
        for (int i = 0; i < 4 && t.parent != null; i++)
        {
            t = t.parent;
            s = t.name + "/" + s;
        }
        return s;
    }
    static bool Press(string call, int n)
    {
        List<Component> l = Buttons(call, true);
        if (l.Count == 0)
            return false;
        if (n < 0)
            n += l.Count;
        if (n < 0 || n >= l.Count)
            return false;
        Tap(Point(l[n].gameObject), call);
        return true;
    }
    static bool Press(string call) { return Press(call, 0); }

    // ---- things that may cover the screen at any moment
    static string seenText = "", holeId = "";
    static bool Tutorial()
    {
        Type t = Ty("LuaScriptMgr");
        object mgr = Get(t, "instance");
        if (mgr == null || !(bool)(Get(mgr, "isRuning") ?? false))
            return false;
        object ctl = Find("TutorialController");
        string key = Get(ctl, "_currentRuningKey") as string ?? "?";
        Component root = Find("TutorialRoot");
        Component box = Get(root, "msgBox") as Component;
        string text = "";
        if (box != null && box.gameObject.activeInHierarchy)
            foreach (Component l in box.GetComponentsInChildren(Ty("UILabel")))
                text += Get(l, "text");
        if (key + text != seenText)
        {
            seenText = key + text;
            since = Real;
            Say("tutorial " + key + ": " + text.Replace("\n", " "));
        }
        if (Real - since > 15 && Real - escaped > 30)
        {
            escaped = Real;
            string f = "";
            foreach (string w in new string[] { "_waitForClick", "_waitForLoading", "_waitForCharacterLoading", "_waitForHole",
                                                "_waitForObjectAppear", "_waitForTime", "_waitTime", "_waitTotalSeconds",
                                                "shieldClickType" })
                f += " " + w + "=" + Get(mgr, w);
            IList q = Get(mgr, "_scriptQueue") as IList;
            for (int i = 0; q != null && i < q.Count && i < 4; i++)
                f += " || " + Get(q[i], "content");
            foreach (string n in new string[] { "TutorialClickEvent", "TutorialHole" })
                foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(Ty(n)))
                {
                    Component c = (Component)o;
                    Vector3 p = Point(c.gameObject);
                    GameObject u = Inside(p) ? Under(p) : null;
                    f += " || " + n + " " + Name(c.transform) + "@" + (int)p.x + "," + (int)p.y + " under " +
                         (u == null ? "-" : Name(u.transform));
                }
            Say("lesson frozen:" + f);
        }
        foreach (string n in new string[] { "TutorialClickEvent", "TutorialHole" })
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(Ty(n)))
            {
                Component c = (Component)o;
                Vector3 p = Point(c.gameObject);
                if (c.GetComponent<Collider>() == null || !Inside(p))
                    continue;
                GameObject u = Under(p);
                if (u != c.gameObject)
                    continue;
                string id = key + " hole " + (int)p.x + "," + (int)p.y;
                if (holeId != id)
                {
                    holeId = id;
                    since = Real;
                    next = Real + 1.1f;
                    return true;
                }
                Tap(p, id);
                return true;
            }
        holeId = "";
        BoxCollider bg = Get(root, "_bgCollider") as BoxCollider;
        if (bg != null && bg.enabled)
        {
            Vector3 p = new Vector3(Screen.width * 0.5f, Screen.height * 0.5f);
            Tap(p, key + " bg");
            return true;
        }
        if (Real - since > 40)
        {
            Dead("tutorial " + key);
            since = Real;
        }
        return true;
    }
    static readonly string[] cover = { "PopupLevelup.OnClickTouch",       "PopupUnlock.OnClickTouch",
                                       "ProductionPopupUnlock.OnClickOK", "PopupVictory.OnClickClose",
                                       "PopupProductionResult.OnClickOK", "PopupNormalResult.OnClickAny",
                                       "PopupStoryDialogue.AllSkip",      "PopupStoryDialogue.TalkSkip",
                                       "PopupMsgBox.OnClickOK",           "BossRaidCombatUI.OnClickSkipIntro",
                                       "DailyCombatUI.OnClickSkipIntro",  "QuickTimeUI.OnTouchQTE",
                                       "QuickTimeNote.OnTouchNote" };
    static bool Covered()
    {
        foreach (string c in cover)
            if (Press(c))
            {
                if (c == "PopupMsgBox.OnClickOK")
                    Say("message: " + Texts("PopupMsgBox"));
                return true;
            }
        return false;
    }
    static string Texts(string type)
    {
        Component c = Find(type);
        string s = "";
        if (c != null)
            foreach (Component l in c.GetComponentsInChildren(Ty("UILabel")))
                s += Get(l, "text") + " | ";
        return s.Replace("\n", " ");
    }
    // Writes down everything a person would see when nothing happens any more
    static void Dead(string why)
    {
        string s = "";
        int n = 0;
        stuck.TryGetValue(why, out n);
        stuck[why] = n + 1;
        next = Real + 9;
        if (n > 2 && n % 10 != 0)
            return;
        Type bt = Ty("UIButton");
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(bt))
        {
            Component c = (Component)o;
            Vector3 p = Point(c.gameObject);
            if (!Inside(p))
                continue;
            GameObject u = Under(p);
            if (u == c.gameObject)
                s += " " + Name(c.transform) + "@" + (int)p.x + "," + (int)p.y;
        }
        Say("STUCK " + why + " scene " + Scene() + " line " + at + " reachable:" + (s.Length > 1800 ? s.Substring(0, 1800) : s));
        next = Real + 9;
    }
    // The way out of a window the autopilot does not know
    static bool Escape()
    {
        foreach (string want in new string[] { "OK", "Exit", "Close", "Confirm", "Cancel", "\u786e\u8ba4", "\u786e\u5b9a" })
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(Ty("UILabel")))
            {
                Component c = (Component)o;
                if ((Get(c, "text") as string ?? "").Trim() != want)
                    continue;
                Vector3 p = Point(c.gameObject);
                if (!Inside(p))
                    continue;
                GameObject u = Under(p);
                if (u == null)
                    continue;
                Tap(p, "label " + want + " on " + Name(u.transform));
                return true;
            }
        Type bt = Ty("UIButton"), et = Ty("EventDelegate");
        FieldInfo method = et.GetField("mMethodName", All);
        foreach (string part in new string[] { "Close", "Cancel", "Exit", "Hide", "Touch", "OK" })
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(bt))
            {
                IList d = bt.GetField("onClick", All).GetValue(o) as IList ?? new ArrayList();
                string n = "";
                foreach (object e in d)
                    n = method.GetValue(e) as string ?? "";
                if (!n.Contains(part) && !((Component)o).name.Contains(part))
                    continue;
                Component c = (Component)o;
                Vector3 p = Point(c.gameObject);
                if (!Inside(p) || Under(p) != c.gameObject)
                    continue;
                Tap(p, "way out " + n + " " + Name(c.transform));
                return true;
            }
        foreach (string b in new string[] { "UIHeader.OnClickHome", "UIHeader.OnClickBack",
                                            "PopupSelectModeAdventure.OnClickCancel" })
            if (Press(b))
                return true;
        // The side menu of the lobby covers the way to the adventure
        GameObject menu = GameObject.Find("SceneMain/UI Layer/Grp side Menu/Grp Buttons on");
        if (Scene() == "scLobby" && menu != null)
        {
            Tap(new Vector3(1230, 58, 0), "side menu");
            return true;
        }
        return false;
    }
    static string Scene()
    {
        return Get(Get(Ty("SceneLoader"), "instance"), "sCurrName") as string ?? SceneManager.GetActiveScene().name;
    }

    // ---- script
    static void Step()
    {
        if (Tutorial())
            return;
        if (Covered())
        {
            since = Real;
            return;
        }
        string sc = Scene();
        if (sc.EndsWith("Combat") || sc.Contains("Combat_"))
        {
            if (Combat(sc))
            {
                since = Real;
                return;
            }
        }
        if (!sc.Contains("Combat"))
            combatScene = "";
        if (Real < pausedAt)
            return;
        if (at >= script.Length)
        {
            if (at == script.Length)
            {
                Say("finished, wins " + wins + " losses " + losses);
                at++;
            }
            return;
        }
        string line = script[at].Trim();
        if (line == "" || line[0] == '#')
        {
            at++;
            since = Real;
            return;
        }
        string[] w = line.Split(' ');
        bool done = false;
        float limit = 45;
        switch (w[0])
        {
        case "speed":
            speed = float.Parse(w[1]);
            done = true;
            break;
        case "wait":
            pausedAt = Real + float.Parse(w[1]);
            done = true;
            break;
        case "shot":
            Say("shot " + line.Substring(5) + " " + DateTime.Now.ToString("HH:mm:ss"));
            pausedAt = Real + 14;
            done = true;
            break;
        case "scene":
            done = sc == w[1];
            limit = 90;
            break;
        case "click": {
            int k = w.Length > 2 ? int.Parse(w[2]) : 0;
            if (clicked > 0 && (sc != clickScene || Buttons(w[1], true).Count == 0))
                done = true;
            else if (clicked > 0 && Real - clicked < 3)
                break;
            else if (Press(w[1], k))
            {
                clicked = Real;
                clickScene = sc;
                if (++clicks > 2)
                    done = true;
            }
            break;
        }
        case "tap":
            Tap(new Vector3(int.Parse(w[1]) / 1280f * Screen.width, (1 - int.Parse(w[2]) / 720f) * Screen.height), line);
            next = Real + 1.2f;
            done = true;
            break;
        case "look":
            Dead("looking");
            done = true;
            break;
        case "battle":
            done = Press(w[1]);
            limit = 60;
            break;
        case "escape":
            done = Escape() || Real - since > 5;
            break;
        case "try":
            done = Press(w[1], w.Length > 2 ? int.Parse(w[2]) : 0) || Real - since > 4;
            break;
        case "server":
            Boot.Cheat(w);
            done = true;
            break;
        case "send":
            Send(w);
            done = true;
            break;
        case "state":
            Say("state " + Boot.State());
            done = true;
            break;
        case "text":
            Say("text " + w[1] + " " + Texts(w[1]));
            done = true;
            break;
        case "campaign":
            limit = 1e9f;
            done = Campaign(int.Parse(w[1]), sc);
            break;
        default:
            Say("unknown step " + line);
            done = true;
            break;
        }
        if (done)
        {
            at++;
            since = Real;
            clicked = 0;
            clicks = 0;
            if (w[0] != "wait")
                Say("done " + line);
        }
        else if (Real - since > limit)
        {
            Dead(line);
            at++;
            since = Real;
            clicked = 0;
            clicks = 0;
        }
    }
    static float clicked;
    static int clicks;
    static string clickScene = "";
    static float combatStart;
    static string combatScene = "";
    static bool result;
    static bool Combat(string sc)
    {
        if (combatScene != sc)
        {
            combatScene = sc;
            combatStart = Real;
            result = false;
        }
        Component win = Find("PopupResultWin") ?? Find("PopupResultLose") ?? Find("PopupResultBossRaid");
        if (win != null)
        {
            if (!result)
            {
                result = true;
                Say("battle over in " + (int)(Real - combatStart) + "s real, " + win.GetType().Name + ": " +
                    Texts(win.GetType().Name));
            }
            return false;
        }
        if (result)
        {
            combatStart = Real;
            result = false;
        }
        Component ui = Find("CombatUI");
        if (ui == null)
            foreach (string n in new string[] { "StoryCombatUI", "TowerCombatUI", "DailyCombatUI", "BossRaidCombatUI" })
                if ((ui = Find(n)) != null)
                    break;
        if (ui != null && !(bool)(Get(ui, "bAutoPlay") ?? true))
        {
            if (Press(ui.GetType().Name + ".OnClickAutoButton"))
                return true;
        }
        if (Real - combatStart > 240)
        {
            Dead("battle");
            combatStart = Real;
        }
        return true;
    }
    // Wins story stages one after another and returns to the lobby each time, as the lessons start only there
    static int state;
    static float escaped;
    static bool Campaign(int n, string sc)
    {
        if (wins + losses >= n)
            return true;
        string before = last;
        if (sc.EndsWith("Combat"))
        {
            Component r = Find("PopupResultWin");
            bool lost = r == null && Find("PopupResultLose") != null;
            if (r == null && !lost)
                return false;
            if (state == 0)
            {
                state = 1;
                if (lost)
                    losses++;
                else
                    wins++;
                Say((lost ? "lost " : "won ") + (wins + losses) + " " + Boot.State());
            }
            if (Press("PopupResultWin.OnClickLobby") || Press("PopupResultLose.OnClickLobby") ||
                Press("PopupResultWin.OnClickExit") || Press("PopupResultLose.OnClickExit"))
                since = Real;
            else if (Real - since > 40)
            {
                Dead("result");
                since = Real;
            }
            return false;
        }
        if (state == 1)
        {
            state = 0;
            since = Real;
        }
        bool ok = Deck() || Press("PopupStageInfo.OnClickReady") || sc == "scStage" && Stage() ||
                  Press("ModeSelectSlot.OnClick") || sc == "scLobby" && (Press("Lobby.OnClickStart"));
        if (ok)
        {
            if (before != last)
                since = Real;
        }
        if (Real - since > 9 && Real - escaped > 9)
        {
            escaped = Real;
            if (!Escape())
                Dead("campaign");
        }
        if (Real - since > 60)
        {
            Dead("campaign");
            since = Real;
        }
        return false;
    }
    static bool decked;
    static bool Deck()
    {
        if (Buttons("PopupDeck.OnClickStory", true).Count == 0)
            return false;
        if (!decked && Press("PopupDeck.OnClickAutoDeck"))
        {
            decked = true;
            next = Real + 1.5f;
            return true;
        }
        decked = false;
        return Press("PopupDeck.OnClickStory");
    }
    static bool Stage()
    {
        List<Component> l = Buttons("RenewalSubStage.OnClick", true);
        if (l.Count == 0)
            return false;
        int best = -1;
        Component pick = null;
        foreach (Component c in l)
        {
            Component s = c.GetComponentInParent(Ty("RenewalSubStage"));
            object info = Get(s, "StageInfo");
            if (info == null)
                continue;
            if (Boot.NextStage() == Get(info, "sKey") as string)
            {
                best = (int)Get(info, "nNo");
                pick = c;
            }
        }
        if (pick == null)
            return Press("Stage.OnClickNext");
        Tap(Point(pick.gameObject), "stage " + best);
        return true;
    }
    // Sends a command the way the game does, so its answer also updates the client
    static void Send(string[] w)
    {
        MethodInfo g = null;
        foreach (MethodInfo m in Ty("LRK").GetMethods(All))
            if (m.Name == "GetRequestCommand" && !m.IsGenericMethod)
                g = m;
        object cmd = g.Invoke(null, new object[] { w[1], false });
        for (int i = 2; i < w.Length; i++)
        {
            string[] kv = w[i].Split('=');
            FieldInfo f = cmd.GetType().GetField(kv[0], All);
            if (f == null)
            {
                Say("no field " + kv[0]);
                continue;
            }
            Type t = f.FieldType;
            object v = f.GetValue(cmd);
            if (t == typeof(string))
                f.SetValue(cmd, kv[1]);
            else if (t == typeof(int))
                f.SetValue(cmd, int.Parse(kv[1]));
            else if (t == typeof(long))
                f.SetValue(cmd, long.Parse(kv[1]));
            else if (t == typeof(bool))
                f.SetValue(cmd, kv[1] == "1");
            else if (v is IList)
                foreach (string x in kv[1].Split(','))
                    ((IList)v).Add(x);
            else if (v is IDictionary)
                foreach (string x in kv[1].Split(','))
                {
                    string[] p = x.Split(':');
                    ((IDictionary)v)[p[0]] = int.Parse(p[1]);
                }
        }
        Array arr = Array.CreateInstance(Ty("RequestCommand"), 1);
        arr.SetValue(cmd, 0);
        foreach (MethodInfo m in game.GetType("LRK").GetNestedType("Network", All).GetMethods(All))
            if (m.Name == "RequestAsync" && m.GetParameters().Length == 1)
            {
                m.Invoke(null, new object[] { arr });
                break;
            }
    }
}
}
#endif
