using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace RKOffline
{
// Hides buttons of removed modes. A button is recognised by the method it calls, so scene layout does not matter.
// Game classes are reached through reflection because Assembly-CSharp references this library, not the other way round.
public static class Tidy
{
    static readonly HashSet<string> gone =
        new HashSet<string> { "Lobby.OnClickClan", "Lobby.OnClickEnterClan", "Lobby.OnClickClanCoin", "Lobby.OnClickTeamPVP",
                              "Lobby.OnClickTeamPVPAntharasForce", "Lobby.OnClickTeam", "Lobby.OnClickFriend",
                              "Lobby.OnClickFriendDefaultTab", "Lobby.OnClickChatButton", "Lobby.OnClickAuctionCN",
                              "Lobby.OnClickRanking", "Lobby.OnClickEventOpen", "Lobby.OnClickEventClose", "Lobby.OnClickEvent",
                              "Lobby.OnClickEventNew", "Lobby.OnClickEventReturn", "Lobby.OnClickWebEvent",
                              "Lobby.OnClickEventRareGachaButton", "Lobby.OnClickEventDiaRouletteButton",
                              "Lobby.OnClickEventGoldenCardButton", "ChatLobbyBtnScript.OnClickButton", "UIHeader.OnClickChat",
                              // Not part of the offline build yet: attendance and pet gifts were never finished by the developers
                              // themselves; and the real-money shop
                              "Lobby.OnClickPetReward", "UIHeader.OnClickDiamond", "UIHeader.OnClickCrystal" };
    // Modes whose lock is decided on the client; the rest is never reported as open by the server
    static readonly HashSet<string> off = new HashSet<string> { "conquest", "clandungeon" };
    public static bool Off(string key) { return key != null && (off.Contains(key) || key == "team_boss" && !Boot.Unlocked(key)); }

    // Panels that go away together with their button: button call -> name of the parent to hide
    static readonly Dictionary<string, string> panel =
        new Dictionary<string, string> { { "TwoTinyChatBar.OnClickBtn", "TinyChatBar" } };

    static float next;
    static bool broken, probed, capped;
    static Type button;
    static FieldInfo click, target, method;
    static readonly Dictionary<int, bool> known = new Dictionary<int, bool>();
    static readonly HashSet<string> logged = new HashSet<string>();

    // Called from LRK.Update
    public static void Tick()
    {
#if BOT
        if (button != null)
            Bot.Tick(button.Assembly);
#endif
        if (broken || Time.realtimeSinceStartup < next)
            return;
        next = Time.realtimeSinceStartup + 0.4f;
        try
        {
            if (button == null)
            {
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (a.GetName().Name == "Assembly-CSharp")
                        button = a.GetType("UIButton");
                BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                Type d = button.Assembly.GetType("EventDelegate");
                click = button.GetField("onClick", f);
                target = d.GetField("mTarget", f);
                method = d.GetField("mMethodName", f);
            }
            Tabs("PopupQuest",
                 new string[] { "toggle_Daily", "toggle_Mission", "toggle_Pvp", "toggle_Tower", "toggle_Achievement" },
                 "toggle_Pvp");
            Tabs("Grocery", new string[] { "_toggle_Page" }, "");
            Tabs("InvestLobby", new string[] { "_mainTab_Search", "_mainTab_Plunder" }, "_mainTab_Plunder");
            RaidButtons();
            Lesson();
            if (!capped)
                Cap();
            if (!probed)
            {
                probed = true;
                foreach (string pp in new string[] { "UI/PopupResultBossRaid", "UI/PopupBossRaidFound",
                                                     "UI/PopupSelectModePveparty", "UI/PopupResultWin", "UI/PopupBossRaidGuide" })
                    Boot.Log("prefab: " + pp + " " + (Resources.Load("Prefabs/" + pp) != null) + " " +
                             (Resources.Load(pp) != null));
                foreach (string sc in new string[] { "scBossRaidLobby", "scBossRaidCombat", "scInvestLobby", "scPlunderCombat",
                                                     "FishingPlace", "scHeroEquipmentBox", "scStarsystem",
                                                     "scBossRaidLobby_Aofei", "scBossRaidCombat_Aofei" })
                    Boot.Log("scene: " + sc + " " + Application.CanStreamedLevelBeLoaded(sc));
            }
            if (known.Count > 4000)
                known.Clear();
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(button))
            {
                bool hide;
                int id = o.GetInstanceID();
                if (!known.TryGetValue(id, out hide))
                    known[id] = hide = Check((Component)o);
                if (hide)
                    ((Component)o).gameObject.SetActive(false);
            }
        }
        catch (Exception e)
        {
            broken = true;
            Boot.Log("tidy: " + e);
        }
    }
    static bool Check(Component c)
    {
        bool hide = false;
        IList l = click.GetValue(c) as IList;
        if (l == null)
            return false;
        foreach (object d in l)
        {
            Component t = target.GetValue(d) as Component;
            if (t == null)
                continue;
            string call = t.GetType().Name + "." + method.GetValue(d);
            if (gone.Contains(call) || call.EndsWith(".OnClickChatButton") || call.EndsWith(".OnClickShare"))
                hide = true;
            string up;
            if (panel.TryGetValue(call, out up))
                for (Transform p = c.transform; p != null; p = p.parent)
                    if (p.name == up)
                    {
                        p.gameObject.SetActive(false);
                        break;
                    }
            if (call == "Lobby.OnClickPresent")
                Mastery(d, c.transform);
            if (call == "Lobby.OnClickPVP")
            {
                Reuse(d, c.transform, "OnClickTeamPVP", "PopupMode_PVE_BossRaid");
                hide = false;
            }
            if (call == "LobbyLeftTab.OnClickCollapse")
                TeamTab(c.transform.parent);
            if (logged.Count < 1500 && logged.Add(call))
                Boot.Log("ui: " + call + (hide ? " HIDDEN " : " ") + Name(c.transform));
        }
        return hide;
    }
    static Component Label(object o, string field)
    {
        return o == null ? null : o.GetType().GetField(field).GetValue(o) as Component;
    }
    // A lesson waits for the window that the player has just been told to open. A tap made while the lobby is still fading in is
    // lost, the window never opens and the lesson blocks the screen for good: give up after a few seconds, the player can go on
    // without it.
    static float lessonSince = -1;
    static void Lesson()
    {
        Type t = button.Assembly.GetType("LuaScriptMgr");
        Component mgr = t == null ? null : UnityEngine.Object.FindObjectOfType(t) as Component;
        BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        FieldInfo wait = t == null ? null : t.GetField("_waitForObjectAppear", f);
        if (mgr == null || !(bool)wait.GetValue(mgr))
        {
            lessonSince = -1;
            return;
        }
        if (lessonSince < 0)
            lessonSince = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup - lessonSince < 20)
            return;
        lessonSince = -1;
        IList q = t.GetField("_scriptQueue", f).GetValue(mgr) as IList;
        Boot.Log("lesson given up, waiting before: " +
                 (q != null && q.Count > 0 ? q[0].GetType().GetField("content", f).GetValue(q[0]) : ""));
        if (q != null)
            q.Clear();
        wait.SetValue(mgr, false);
    }
    // The party raid had no automatic play or pause: bring the common battle buttons back for the solo raid
    static void RaidButtons()
    {
        // The old result window prints its color codes as text: switch their support on
        Type rt = button.Assembly.GetType("PopupResultBossRaid");
        Component rw = UnityEngine.Object.FindObjectOfType(rt) as Component;
        if (rw != null && !known.ContainsKey(rw.GetInstanceID()))
        {
            known[rw.GetInstanceID()] = false;
            foreach (Component l in rw.GetComponentsInChildren(button.Assembly.GetType("UILabel"), true))
                l.GetType().GetProperty("supportEncoding").SetValue(l, true, null);
            // Ranking among clan members means nothing offline: only the damage of this fight stays, in the middle
            object c = rt.GetField("contribution").GetValue(rw);
            Component mine = Label(c, "txtContribution"), total = Label(c, "txtTotalContribution"), rank = Label(c, "txtRank");
            Type loc = button.Assembly.GetType("UILocalize");
            Vector3 mid = Vector3.zero;
            bool found = false;
            foreach (Component l in rw.GetComponentsInChildren(loc, true))
            {
                string k = (string)loc.GetField("key").GetValue(l);
                if (k == "PopupResultWin_TotalContribution")
                {
                    mid = l.transform.position;
                    found = true;
                    l.gameObject.SetActive(false);
                }
                if (k == "PopupResultWin_Rank")
                    l.gameObject.SetActive(false);
            }
            foreach (Component l in rw.GetComponentsInChildren(loc, true))
                if (found && (string)loc.GetField("key").GetValue(l) == "PopupResultWin_Contribution")
                    l.transform.position = new Vector3(mid.x, l.transform.position.y, l.transform.position.z);
            if (rank != null)
                rank.gameObject.SetActive(false);
            if (mine != null && total != null)
            {
                mine.transform.position = total.transform.position;
                total.gameObject.SetActive(false);
            }
        }
        // The scene keeps two models of a third dragon for the party raid, they would stand right in front of the camera
        Component agent =
            UnityEngine.Object.FindObjectOfType(button.Assembly.GetType("AofeiZhuoyou.BossRaidCombatAgent_Aofei")) as Component;
        if (agent == null)
            return;
        foreach (Transform x in agent.transform)
            if (x.name.Contains("Valakas") && x.gameObject.activeSelf)
            {
                x.gameObject.SetActive(false);
                Boot.Log("raid: hidden " + x.name);
            }
        Type t = button.Assembly.GetType("BossRaidCombatUI");
        Component ui = t == null ? null : UnityEngine.Object.FindObjectOfType(t) as Component;
        if (ui == null)
            return;
        int id = ui.GetInstanceID();
        if (known.ContainsKey(id))
            return;
        known[id] = false;
        foreach (Transform x in ui.transform)
        {
            if (x.name == "Common")
            {
                x.gameObject.SetActive(true);
                foreach (Transform y in x)
                    if (y.name == "PauseButton")
                        y.gameObject.SetActive(true);
            }
        }
    }
    // This version stops at level 50, but destiny tasks ask for 52: lower them to the cap in the loaded tables (the server does
    // the same)
    static void Cap()
    {
        IList destiny = Rows("_AchievementCombatant"), tasks = Rows("_MasteryPointAcquisition"),
              steps = Rows("_DefineMasteryGroup");
        if (destiny == null || tasks == null || steps == null)
            return;
        capped = true;
        int n = 0;
        foreach (object o in destiny)
            if ((string)Value(o, "sAchievementKey", null) == "A_pet_level" && (int)Value(o, "nValue", null) > 50)
            {
                Value(o, "nValue", 50);
                n++;
            }
        foreach (object o in steps)
            if ((int)Value(o, "nOpenCondition2", null) > 50)
            {
                Value(o, "nOpenCondition2", 50);
                n++;
            }
        // Mastery tasks were tuned for years of online play: shorter counters, the same as in rk/tables.py
        foreach (object o in tasks)
        {
            int g = (int)Value(o, "nGroup", null), by = g == 8 || g == 9               ? 10
                                                        : g == 12                      ? 5
                                                        : g >= 4 && g <= 11 || g == 17 ? 2
                                                                                       : 1;
            if (by > 1)
            {
                Value(o, "nValue", Math.Max(1, (int)Value(o, "nValue", null) / by));
                n++;
            }
        }
        Boot.Log("tables adjusted: " + n);
    }
    static IList Rows(string type)
    {
        Type row = null, table = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            row = row ?? a.GetType(type);
            table = table ?? a.GetType("_MasterData`1");
        }
        if (row == null || table == null)
            return null;
        IList all = table.MakeGenericType(row).GetMethod("GetAll").Invoke(null, null) as IList;
        return all == null || all.Count == 0 ? null : all;
    }
    static object Value(object o, string field, object set)
    {
        FieldInfo f = o.GetType().GetField(field);
        if (set != null)
            f.SetValue(o, set);
        return f.GetValue(o);
    }
    // The unfinished attendance button becomes the entrance to mastery, which had no button of its own in this version
    static void Mastery(object call, Transform b)
    {
        Reuse(call, b, "OnClickMastery", "TeamMenu_Mastery_Title");
        b.localPosition = new Vector3(-303, 401, 0);
        Assembly a = button.Assembly;
        UnityEngine.Object atlas = null;
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(a.GetType("UIAtlas")))
            if (o.name == "CommonHeader")
                atlas = o;
        if (atlas == null)
            return;
        foreach (Component x in b.GetComponentsInChildren(a.GetType("UISprite"), true))
            if (x.name == "Spr Background")
            {
                Type w = x.GetType();
                w.GetProperty("atlas").SetValue(x, atlas, null);
                w.GetProperty("spriteName").SetValue(x, "Item_Mon_Star", null);
                w.GetProperty("width").SetValue(x, 80, null);
                w.GetProperty("height").SetValue(x, 80, null);
            }
    }
    // Gives a button of a removed mode another action and another title
    static void Reuse(object call, Transform b, string action, string title)
    {
        call.GetType().GetProperty("methodName").SetValue(call, action, null);
        Assembly a = button.Assembly;
        Type loc = a.GetType("UILocalize"), locks = a.GetType("UnLockContents");
        foreach (Component x in b.GetComponentsInChildren(typeof(Component), true))
            Boot.Log("btn: " + x.name + " " + x.GetType().Name + " " + x.transform.localPosition +
                     (x.GetType().Name == "UISprite" ? " " + x.GetType().GetProperty("spriteName").GetValue(x, null) : ""));
        foreach (Component x in b.GetComponentsInChildren(loc, true))
        {
            loc.GetField("key").SetValue(x, title);
            loc.GetMethod("OnLocalize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(x, null);
        }
        foreach (Component x in b.GetComponentsInChildren(locks, true))
        {
            locks.GetField("_contents", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(x, action == "OnClickMastery" ? "mastery" : "team_boss");
            ((Behaviour)x).enabled = false;
            ((Behaviour)x).enabled = true;
        }
    }
    // Window tabs of removed modes: hide the tab and move the following ones into its place
    static void Tabs(string window, string[] fields, string dead)
    {
        Type t = button.Assembly.GetType(window);
        Component w = t == null ? null : UnityEngine.Object.FindObjectOfType(t) as Component;
        if (w == null)
            return;
        int id = w.GetInstanceID();
        if (known.ContainsKey(id))
            return;
        known[id] = false;
        List<Component> tabs = new List<Component>();
        List<bool> drop = new List<bool>();
        foreach (string f in fields)
        {
            object v = t.GetField(f, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(w);
            IList many = v as IList;
            if (many == null)
                many = new object[] { v };
            foreach (object o in many)
            {
                Component c = o as Component;
                if (c == null)
                    continue;
                string n = c.name.ToLowerInvariant();
                tabs.Add(c);
                drop.Add(f == dead || n.Contains("pvp") || n.Contains("clan") || n.Contains("guild") || n.Contains("battle"));
                Boot.Log("tab: " + window + " " + Name(c.transform) + " " + c.transform.localPosition + " active " +
                         c.gameObject.activeSelf);
            }
        }
        for (int i = 0; i < tabs.Count; i++)
            if (drop[i] && tabs[i].gameObject.activeSelf)
            {
                // Follow the order on the screen, not the order of the fields
                Vector3 hole = tabs[i].transform.localPosition;
                tabs[i].gameObject.SetActive(false);
                List<Component> after = new List<Component>();
                foreach (Component c in tabs)
                    if (c.gameObject.activeSelf && c.transform.parent == tabs[i].transform.parent &&
                        c.transform.localPosition.x > hole.x)
                        after.Add(c);
                after.Sort(delegate(Component a, Component b) {
                    return a.transform.localPosition.x.CompareTo(b.transform.localPosition.x);
                });
                foreach (Component c in after)
                {
                    Vector3 was = c.transform.localPosition;
                    c.transform.localPosition = new Vector3(hole.x, was.y, was.z);
                    hole = was;
                }
            }
    }
    // Left panel of the lobby: "Team" and "Quests" tabs, only the second one is useful offline
    static void TeamTab(Transform root)
    {
        foreach (Transform x in root)
        {
            if (logged.Add("tab " + x.name))
                Boot.Log("tab: " + x.name + " " + x.localPosition);
            if (x.name == "Grp Btn 1")
                x.gameObject.SetActive(false);
        }
    }
    static string Name(Transform t)
    {
        string s = t.name;
        for (int i = 0; i < 6 && t.parent != null; i++)
        {
            t = t.parent;
            s = t.name + "/" + s;
        }
        return s;
    }
}

// Client side: the "Enter" button of the raid window opens the deck of the solo raid instead of looking for a party
public static class Raid
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic |
                             BindingFlags.FlattenHierarchy;
    static object Get(object o, Type t, string name)
    {
        FieldInfo f = t.GetField(name, All);
        if (f != null)
            return f.GetValue(o);
        PropertyInfo p = t.GetProperty(name, All);
        return p == null ? null : p.GetValue(o, null);
    }
    // Called first in ModeSelectSlot._DoClick; true means that the click is handled here
    public static bool Open(object slot)
    {
        try
        {
            Type t = slot.GetType();
            int kind = (int)Get(slot, t, "eType");
            if (kind < 19 || kind > 22)
                return false;
            Assembly a = t.Assembly;
            Type ul = a.GetType("UILock");
            PropertyInfo lp = ul.GetProperty("bLocked", All);
            if (lp != null)
                lp.SetValue(null, false, null);
            else
                ul.GetField("bLocked", All).SetValue(null, false);
            object list = Get(slot, t, "goBossRaid"),
                   way = kind > 20 || list == null ? null : list.GetType().GetMethod("GetSelectConfig", All).Invoke(list, null);
            Boot.Log("raid: click " + kind + " " + (way == null ? "nothing chosen" : Get(way, way.GetType(), "sKey")));
            if (way == null)
                return true;
            string seq = (string)Get(way, way.GetType(), "sKey"), part = Boot.RaidPart(seq);
            Type deck = a.GetType("PopupDeck"), par = deck.GetNestedType("ParamBossRaid", All),
                 types = deck.GetNestedType("E_TYPE", All), pm = a.GetType("PopupManager");
            object p = par.GetConstructors(All)[0].Invoke(new object[] { 12, part, seq, null, null, null });
            foreach (MethodInfo m in pm.GetMethods(All))
            {
                ParameterInfo[] x = m.GetParameters();
                if (m.Name != "Show" || x.Length != 2 || x[0].ParameterType != typeof(string))
                    continue;
                m.Invoke(Get(null, pm, "instance"), new object[] { "Deck", new object[] { Enum.Parse(types, "BOSS_RAID"), p } });
                break;
            }
        }
        catch (Exception e)
        {
            Boot.Log("raid: " + e);
        }
        return true;
    }
}
}
