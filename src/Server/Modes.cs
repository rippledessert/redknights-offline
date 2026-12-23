using System;
using System.Collections.Generic;
using System.Globalization;

namespace RKOffline
{
// Generic row store for the remaining tables: Rows("type") and Rows("type", firstKey)
public sealed class Rows
{
    static readonly List<string[]> none = new List<string[]>();
    readonly Dictionary<string, List<string[]>> map = new Dictionary<string, List<string[]>>();
    public void Add(string[] f)
    {
        Put(f[0], f);
        if (f.Length > 1)
            Put(f[0] + "/" + f[1], f);
    }
    void Put(string k, string[] f)
    {
        List<string[]> l;
        if (!map.TryGetValue(k, out l))
            map[k] = l = new List<string[]>();
        l.Add(f);
    }
    public List<string[]> Get(string type)
    {
        List<string[]> l;
        return map.TryGetValue(type, out l) ? l : none;
    }
    public List<string[]> Get(string type, string key) { return Get(type + "/" + key); }
}

public sealed partial class Game
{
    // ---- counters behind quests; "day" is dropped every morning
    Obj Day()
    {
        Obj d = save.Sub("day");
        long t = DayStart();
        if (d.Num("start") != t)
        {
            d.Clear();
            d["start"] = t;
            dirty = true;
        }
        return d;
    }
    void Bump(string what, long n)
    {
        if (n <= 0)
            return;
        Obj a = save.Sub("total"), b = Day().Sub("c");
        a[what] = a.Num(what) + n;
        b[what] = b.Num(what) + n;
        dirty = true;
    }
    int MasterLevel() { return Data.Level(data.MasterLv, save.Num("exp")); }
    static bool Removed(string a)
    {
        return a.StartsWith("A_pvp") || a.StartsWith("A_free_for_all") || a.StartsWith("A_battle_field") ||
               a.StartsWith("A_clan") || a.StartsWith("A_friend") || a.StartsWith("A_plunder") || a == "A_soldier_registration";
    }
    long Progress(string a, string target, Obj c)
    {
        string[] t = target.Split(',');
        long n = 0;
        switch (a)
        {
        case "A_master_level":
            return MasterLevel();
        case "A_hero_level":
            foreach (object h in save.Sub("heroes").Values)
                n = Math.Max(n, Data.Level(data.HeroLv, ((Obj)h).Num("exp")));
            return n;
        case "A_pet_level_count":
            foreach (object p in save.Sub("pets").Values)
                if (Data.Level(data.PetLv, ((Obj)p).Num("exp")) >= long.Parse(t[0]))
                    n++;
            return n;
        case "A_pet_training_step_count":
            foreach (object p in save.Sub("pets").Values)
                if (TrainLevel((Obj)p) >= long.Parse(t[0]))
                    n++;
            return n;
        case "A_equipment_strengthen_count":
            foreach (object e in save.Sub("equip").Values)
                if (((Obj)e).Num("strengthen") >= long.Parse(t[0]))
                    n++;
            return n;
        case "A_pet_get":
            return save.Sub("pets").Count;
        case "A_hero_get":
            return save.Sub("heroes").ContainsKey(t[0]) ? 1 : 0;
        case "A_star_reward_get":
            return Field(t[0]).Sub("star_reward_info").Arr("easy").Contains(t[1]) ? 1 : 0;
        case "A_stage_win":
            if (t.Length > 2 && t[2] != "*")
                return Field("Field_" + t[1])
                                   .Sub(t[0])
                                   .Sub("Stage_" + t[1] + "_" + t[2] +
                                        (t[0] == "easy"   ? "_E"
                                         : t[0] == "norm" ? "_N"
                                                          : "_H"))
                                   .Num("star") > 0
                           ? 1
                           : 0;
            return c.Num("A_stage_win:" + t[0]);
        case "A_proud_tower_begin":
        case "A_proud_tower_win":
        case "A_proud_tower_lose":
            return t[0] == "*" || t[0] == "" ? c.Num(a) : c.Num(a + ":" + t[0]);
        case "A_proud_tower_boss_find":
        case "A_proud_tower_boss_win":
        case "A_proud_tower_boss_lose":
        case "A_proud_tower_lucky_box_get":
        case "A_gacha":
        case "A_item_get":
        case "A_monster_kill":
            return c.Num(a + ":" + t[0]);
        case "A_kuzak_kill":
            return c.Num("A_monster_kill:Kuzak");
        case "A_asset_get":
            return Money(t[0]);
        case "A_login":
        case "A_time":
        case "A_check_help":
            return 1;
        default:
            return c.Num(a);
        }
    }
    static List<KeyValuePair<string, long>> Parse(string rewards)
    {
        List<KeyValuePair<string, long>> l = new List<KeyValuePair<string, long>>();
        foreach (string x in rewards.Split(';'))
        {
            int i = x.LastIndexOf(':');
            if (i > 0)
                l.Add(new KeyValuePair<string, long>(x.Substring(0, i), long.Parse(x.Substring(i + 1))));
        }
        return l;
    }
    void PayOut(Obj r, List<KeyValuePair<string, long>> g)
    {
        List<object> l = new List<object>();
        foreach (KeyValuePair<string, long> x in g)
            l.Add(new Obj().Set("item_class_key", x.Key).Set("count", x.Value));
        r.Set("inventory_change", Give(g)).Set("inventory_items", l);
    }

    // Main story quests: one group is open at a time; groups that need a removed online mode are passed over
    Obj MainQuest(out string[] row)
    {
        Obj m = save.Sub("main");
        if (!m.ContainsKey("theme"))
        {
            m.Set("theme", 1L).Set("group", 1L);
            dirty = true;
        }
        row = null;
        foreach (string[] f in data.More.Get("qm"))
        {
            long th = long.Parse(f[2]), g = long.Parse(f[3]);
            if (th < m.Num("theme") || (th == m.Num("theme") && g < m.Num("group")))
                continue;
            if (Removed(f[4]))
            {
                if (th == m.Num("theme"))
                    m.Arr("taken").Add(g);
                continue;
            }
            if (th != m.Num("theme"))
                m.Remove("taken");
            m.Set("theme", th).Set("group", g);
            row = f;
            break;
        }
        if (row != null && m.Str("active") != row[1])
        {
            m["active"] = row[1];
            m["base"] = row[7] == "1" ? Progress(row[4], row[5], save.Sub("total")) : 0L;
            dirty = true;
        }
        return m;
    }
    void MainState(Obj r, string takenKey)
    {
        string[] f;
        Obj m = MainQuest(out f), q = new Obj();
        if (f != null)
            q[f[1]] = Math.Max(0, Progress(f[4], f[5], save.Sub("total")) - m.Num("base"));
        r.Set("theme", m.Num("theme"))
            .Set("group", f == null ? m.Num("group") + 1 : m.Num("group"))
            .Set(takenKey, m.Arr("taken"))
            .Set("items", q);
    }
    void MainDone(Obj q, Obj r)
    {
        string[] f;
        Obj m = MainQuest(out f);
        if (f == null || q.Num("theme") != m.Num("theme") || q.Num("group") != m.Num("group") ||
            Progress(f[4], f[5], save.Sub("total")) - m.Num("base") < long.Parse(f[6]))
        {
            Fail(r);
            return;
        }
        PayOut(r, Parse(f[8]));
        m.Arr("taken").Add(m.Num("group"));
        m["group"] = m.Num("group") + 1;
        dirty = true;
        MainState(r, "group_take_reward");
    }

    // Daily quests: the table holds four difficulty tiers per quest, picked here by the account level
    List<string[]> DailySet()
    {
        int lv = MasterLevel(), tier = lv < 15 ? 0 : lv < 25 ? 1 : lv < 40 ? 2 : 3;
        Dictionary<string, List<string[]>> by = new Dictionary<string, List<string[]>>();
        List<string> order = new List<string>();
        foreach (string[] f in data.More.Get("qd"))
        {
            if (Removed(f[2]))
                continue;
            string k = f[2] == "A_time" || f[2] == "A_diamond_use" ? f[1] : f[2] + "/" + f[3];
            List<string[]> l;
            if (!by.TryGetValue(k, out l))
            {
                by[k] = l = new List<string[]>();
                order.Add(k);
            }
            l.Add(f);
        }
        List<string[]> o = new List<string[]>();
        foreach (string k in order)
            o.Add(by[k][Math.Min(tier, by[k].Count - 1)]);
        return o;
    }
    void DailyState(Obj r)
    {
        Obj d = Day(), items = new Obj();
        foreach (string[] f in DailySet())
            items[f[1]] = DailyValue(f, d);
        r.Set("complete", d.Arr("done")).Set("items", items);
    }
    // The "finish N daily quests" goals were set for a list with three more (online) quests in it
    long DailyValue(string[] f, Obj d)
    {
        return f[2] == "A_achievement_day_complete" ? d.Arr("done").Count + 2 : Progress(f[2], f[3], d.Sub("c"));
    }
    void DailyDone(Obj q, Obj r)
    {
        Obj d = Day();
        string[] f = DailySet().Find(delegate(string[] x) { return x[1] == q.Str("key"); });
        if (f == null || d.Arr("done").Contains(f[1]) || DailyValue(f, d) < long.Parse(f[4]))
        {
            Fail(r);
            return;
        }
        d.Arr("done").Add(f[1]);
        PayOut(r, Parse(f[5]));
        DailyState(r);
    }
    // Achievements ("feat") show the first unfinished step of each group, the beginner guide shows all steps
    void StepState(Obj r, string type)
    {
        List<object> done = save.Arr(type);
        Obj items = new Obj();
        HashSet<string> open = new HashSet<string>();
        foreach (string[] f in data.More.Get(type))
            if (!Removed(f[4]) && !done.Contains(f[1]) && (type == "qg" || open.Add(f[2])))
                items[f[1]] = Progress(f[4], f[5], save.Sub("total"));
        r.Set("complete", done).Set("items", items);
    }
    void StepDone(Obj q, Obj r, string type)
    {
        List<string[]> l = data.More.Get(type, q.Str("key"));
        if (l.Count == 0 || Removed(l[0][4]) || save.Arr(type).Contains(l[0][1]) ||
            Progress(l[0][4], l[0][5], save.Sub("total")) < long.Parse(l[0][6]))
        {
            Fail(r);
            return;
        }
        save.Arr(type).Add(l[0][1]);
        PayOut(r, Parse(l[0][7]));
        StepState(r, type);
    }

    // Tower quests: ten themes of ten floors; every group shows its first unpaid step
    void TowerQuests(Obj r)
    {
        List<object> done = save.Arr("qt"), list = new List<object>();
        HashSet<string> open = new HashSet<string>();
        List<Obj> themes = new List<Obj>();
        foreach (string[] f in data.More.Get("qt"))
        {
            int th = int.Parse(f[2]);
            while (themes.Count < th)
            {
                Obj kv = new Obj();
                themes.Add(kv);
                list.Add(new Obj().Set("kv", kv));
            }
            if (!done.Contains(f[1]) && open.Add(f[2] + "/" + f[3]))
                themes[th - 1][f[1]] = Progress(f[4], f[5], save.Sub("total"));
        }
        r.Set("complete", done).Set("items_list", list);
    }
    bool TowerQuestReady()
    {
        Obj r = new Obj();
        TowerQuests(r);
        foreach (object o in r.Arr("items_list"))
            foreach (KeyValuePair<string, object> x in ((Obj)o).Sub("kv"))
                if (Convert.ToInt64(x.Value) >= long.Parse(data.More.Get("qt", x.Key)[0][6]))
                    return true;
        return false;
    }
    void TowerQuestDone(Obj q, Obj r)
    {
        List<string[]> l = data.More.Get("qt", q.Str("key"));
        if (l.Count == 0 || save.Arr("qt").Contains(l[0][1]) ||
            Progress(l[0][4], l[0][5], save.Sub("total")) < long.Parse(l[0][6]))
        {
            Fail(r);
            return;
        }
        save.Arr("qt").Add(l[0][1]);
        PayOut(r, Parse(l[0][7]));
        TowerQuests(r);
    }
    void TowerThemeDone(Obj q, Obj r)
    {
        string th = q.Num("theme").ToString(), mark = "theme" + th;
        List<string[]> l = data.More.Get("qtt", th);
        if (l.Count == 0 || save.Arr("qt").Contains(mark))
        {
            Fail(r);
            return;
        }
        foreach (string[] f in data.More.Get("qt"))
            if (f[2] == th && !save.Arr("qt").Contains(f[1]))
            {
                Fail(r);
                return;
            }
        save.Arr("qt").Add(mark);
        PayOut(r, Parse(l[0][2]));
    }

    // ---- crafting
    Obj Item(string id)
    {
        object o;
        return save.Sub("equip").TryGetValue(id, out o) ? o as Obj : null;
    }
    Obj HeroObj() { return save.Sub("heroes").Sub(save.Str("hero")); }
    // Takes an item off every hero and removes it from the inventory
    void Destroy(string id)
    {
        foreach (object h in save.Sub("heroes").Values)
            foreach (object p in ((Obj)h).Sub("equipped_preset").Values)
                foreach (string s in Slots)
                    if (((Obj)p).Str(s) == id)
                        ((Obj)p).Remove(s);
        save.Sub("equip").Remove(id);
        dirty = true;
    }
    string[] StrengthenRow(Obj e, string scroll)
    {
        string[] q;
        if (!data.Grow.Equip.TryGetValue(e.Str("class_key"), out q))
            return null;
        long to = e.Num("strengthen") + 1;
        List<string[]> l =
            data.More.Get("enh", q[7]).FindAll(delegate(string[] f) { return f[2] == to.ToString() && f[3] == scroll; });
        return l.Count == 0 ? null : PickWeighted(l, 5);
    }
    void Strengthen(Obj q, Obj r)
    {
        string id = q.Str("item_inst_key"), scroll = q.Str("material_key");
        Obj e = Item(id);
        string[] w = e == null || e.Bool("curse") || Count(scroll) < 1 ? null : StrengthenRow(e, scroll);
        if (w == null)
        {
            Fail(r);
            return;
        }
        Take(scroll, 1);
        Bump("A_equipment_strengthen", 1);
        List<object> back = new List<object>();
        long gain = 0;
        if (w[4] == "success")
        {
            gain = Math.Max(1, long.Parse(w[6]));
            e["strengthen"] = e.Num("strengthen") + gain;
        }
        else if (w[4] == "curse")
            e["curse"] = true;
        else if (w[4] == "delete")
        {
            string slot = SlotOf(data.Grow.Equip[e.Str("class_key")][2]);
            List<object> presets = new List<object>(e.Arr("equipped_preset_key"));
            bool worn = e.Str("equipped") != "";
            List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
            foreach (string[] f in data.More.Get("enr", e.Str("class_key")))
                if (rnd.Next(100) < int.Parse(f[3]))
                    g.Add(new KeyValuePair<string, long>(f[2], rnd.Next(int.Parse(f[4]), int.Parse(f[5]) + 1)));
            foreach (string[] f in data.More.Get("ens", w[1]))
                if (f[2] == w[2])
                    g.Add(new KeyValuePair<string, long>(f[3], long.Parse(f[4])));
            Give(g);
            foreach (KeyValuePair<string, long> x in g)
                back.Add(new Obj().Set(x.Key, x.Value));
            Destroy(id);
            r.Set("delete_equipment", id).Set("delete_equipment_pos", worn ? slot : "").Set("delete_equipment_preset", presets);
        }
        dirty = true;
        r.Set("equipment", e)
            .Set("reward", back)
            .Set("result", w[4])
            .Set("strengthen", gain)
            .Set("bless_def", false)
            .Set("blessed", false)
            .Set("strengthen_delete_time", 0L);
    }
    // Repeats up to the level where failure cannot break the item
    void SafeStrengthen(Obj q, Obj r)
    {
        Obj e = Item(q.Str("item_inst_key"));
        string scroll = q.Str("material_key");
        if (e == null || e.Bool("curse"))
        {
            Fail(r);
            return;
        }
        List<object> res = new List<object>();
        long safe = long.Parse(data.Grow.Equip[e.Str("class_key")][8]), from = e.Num("strengthen");
        while (e.Num("strengthen") < safe && Count(scroll) > 0)
        {
            string[] w = StrengthenRow(e, scroll);
            if (w == null || w[4] == "delete" || w[4] == "curse")
                break;
            Take(scroll, 1);
            Bump("A_equipment_strengthen", 1);
            bool ok = w[4] == "success";
            if (ok)
                e["strengthen"] = Math.Min(safe, e.Num("strengthen") + Math.Max(1, long.Parse(w[6])));
            res.Add(ok);
        }
        if (res.Count == 0)
        {
            Fail(r);
            return;
        }
        dirty = true;
        r.Set("equipment", e)
            .Set("results", res)
            .Set("material_count", Count(scroll))
            .Set("strengthen", e.Num("strengthen") - from);
    }
    void Uncurse(Obj q, Obj r)
    {
        Obj e = Item(q.Str("item_inst_key"));
        string scroll = q.Str("material_key");
        if (e == null || !e.Bool("curse"))
        {
            Fail(r);
            return;
        }
        string rar = data.Grow.Equip[e.Str("class_key")][6];
        long need = 1;
        foreach (string[] f in data.More.Get("crs", rar))
            if (f[2] == e.Num("strengthen").ToString())
                need = long.Parse(f[3]);
        if (Count(scroll) < need)
        {
            Fail(r);
            return;
        }
        e["curse"] = false;
        r.Set("material", new Obj().Set(scroll, Take(scroll, need))).Set("equipment", e);
    }
    void Produce(Obj q, Obj r)
    {
        string key = q.Str("item_key");
        List<string[]> p = data.More.Get("prod", key), m = data.More.Get("mat", key);
        if (p.Count == 0)
        {
            Fail(r);
            return;
        }
        List<string> use = new List<string>();
        foreach (object x in q.Arr("equipment_list"))
            use.Add(Convert.ToString(x));
        List<string> burn = new List<string>();
        foreach (string[] f in m)
        {
            long n = long.Parse(f[3]);
            if (data.Grow.Equip.ContainsKey(f[2]))
            {
                foreach (string id in use)
                {
                    Obj e = Item(id);
                    if (n > 0 && e != null && !burn.Contains(id) && e.Str("class_key") == f[2] && e.Str("equipped") == "" &&
                        !e.Bool("lock"))
                    {
                        burn.Add(id);
                        n--;
                    }
                }
                if (n > 0)
                {
                    Fail(r);
                    return;
                }
            }
            else if (Count(f[2]) < n)
            {
                Fail(r);
                return;
            }
        }
        if (!Pay(Adena, long.Parse(p[0][2])))
        {
            Fail(r);
            return;
        }
        foreach (string[] f in m)
            if (!data.Grow.Equip.ContainsKey(f[2]))
                Take(f[2], long.Parse(f[3]));
        foreach (string id in burn)
            Destroy(id);
        Bump("A_equipment_produce", 1);
        r.Set("new_adena", Money(Adena)).Set("equipment", NewEquip(key));
    }
    // The table gives the chances per rarity; the item itself is drawn evenly among ordinary items the active hero can wear
    void Compose(Obj q, Obj r)
    {
        double sum = 0;
        List<string> ids = new List<string>();
        foreach (object x in q.Arr("item_list"))
        {
            string id = Convert.ToString(x);
            Obj e = Item(id);
            if (e == null || ids.Contains(id) || e.Str("equipped") != "" || e.Bool("lock"))
            {
                Fail(r);
                return;
            }
            ids.Add(id);
            foreach (string[] f in data.More.Get("cmp", data.Grow.Equip[e.Str("class_key")][9]))
                if (f[2] == e.Num("strengthen").ToString())
                    sum += D(f[3]);
        }
        string[] rate = data.More.Get("cmr").Find(delegate(string[] f) { return sum >= D(f[1]) && sum < D(f[2]); });
        if (ids.Count < 2 || rate == null)
        {
            Fail(r);
            return;
        }
        double all = 0;
        for (int i = 3; i <= 8; i++)
            all += D(rate[i]);
        double at = rnd.NextDouble() * all;
        int rar = 1;
        for (int i = 3; i <= 8; i++)
        {
            at -= D(rate[i]);
            if (at < 0)
            {
                rar = i - 2;
                break;
            }
        }
        List<string> pool = new List<string>();
        string h = save.Str("hero");
        foreach (string[] f in data.Grow.Equip.Values)
        {
            string[] it;
            int d;
            if (f[6] == rar.ToString() && data.Item.TryGetValue(f[1], out it) && (it[5] == h || it[5] == "Common") &&
                int.TryParse(f[1].Substring(f[1].LastIndexOf('_') + 1), out d) && d < 500)
                pool.Add(f[1]);
        }
        if (pool.Count == 0)
        {
            Fail(r);
            return;
        }
        foreach (string id in ids)
            Destroy(id);
        Bump("A_equipment_compose", 1);
        r["equipment"] = NewEquip(pool[rnd.Next(pool.Count)]);
    }
    void Upgrade2(Obj q, Obj r)
    {
        string id = q.Str("base_item_instance_key"), to = q.Str("target_equipment_id");
        Obj e = Item(id);
        if (e == null)
        {
            Fail(r);
            return;
        }
        List<string[]> m = data.More.Get("upg", e.Str("class_key")).FindAll(delegate(string[] f) { return f[2] == to; });
        if (m.Count == 0)
        {
            Fail(r);
            return;
        }
        foreach (string[] f in m)
            if ((data.Item[f[3]][2] == "ASSET" ? Money(f[3]) : Count(f[3])) < long.Parse(f[4]))
            {
                Fail(r);
                return;
            }
        Obj items = new Obj(), asset = new Obj();
        foreach (string[] f in m)
            if (data.Item[f[3]][2] == "ASSET")
            {
                Pay(f[3], long.Parse(f[4]));
                asset[f[3]] = Money(f[3]);
            }
            else
                items[f[3]] = Take(f[3], long.Parse(f[4]));
        Obj n = NewEquip(to);
        n["strengthen"] = e.Num("strengthen");
        Destroy(id);
        Bump("A_equipment_upgrade", 1);
        r.Set("items", items).Set("asset", asset).Set("equipment", n);
    }
    // The slime eats spare equipment, returns crafting material and pays out diamonds once a day
    void FeedSlime(Obj q, Obj r, string listKey)
    {
        long mat = 0, gauge = save.Num("slime"), eaten = 0;
        bool chance = false;
        foreach (object x in q.Arr(listKey))
        {
            string id = Convert.ToString(x);
            Obj e = Item(id);
            if (e == null || e.Str("equipped") != "" || e.Bool("lock"))
                continue;
            string rar = data.Grow.Equip[e.Str("class_key")][6];
            foreach (string[] f in data.More.Get("slf", rar))
                if (f[2] == e.Num("strengthen").ToString())
                {
                    mat += long.Parse(f[3]);
                    gauge += long.Parse(f[4]);
                }
            Destroy(id);
            eaten++;
        }
        if (eaten == 0)
        {
            Fail(r);
            return;
        }
        const string tm = "Item_Tm_0001";
        Obj got = Give(new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>(tm, mat) });
        Bump("A_feed_slime", eaten);
        save["slime"] = gauge;
        dirty = true;
        Obj total = new Obj().Set(tm, new Obj().Set("count", Count(tm)).Set("time_add", Now()));
        if (listKey == "items_list")
            r.Set("items", total).Set("new_items", new Obj().Set(tm, mat));
        else
            r.Set("chance", chance)
                .Set("items", total)
                .Set("new_item", new Obj().Set(tm, new Obj().Set("count", mat).Set("time_add", Now())))
                .Set("marble_reward", new Obj())
                .Set("slime_brob_gauge", gauge);
    }
    void DigestSlime(Obj q, Obj r)
    {
        string[] row = null;
        foreach (string[] f in data.More.Get("sld"))
            if (save.Num("slime") >= long.Parse(f[2]))
                row = f;
        if (row == null || save.Num("slime_time") >= DayStart())
        {
            Fail(r);
            return;
        }
        bool two = rnd.Next(100) < int.Parse(row[3]);
        long n = long.Parse(row[4]) * (two ? 2 : 1);
        save.Sub("asset")[Diamond] = Money(Diamond) + n;
        save["slime_time"] = Now();
        dirty = true;
        r.Set("chance", two)
            .Set("dia", Money(Diamond))
            .Set("get_dia", n)
            .Set("slime_brob_gauge", save.Num("slime"))
            .Set("aofei_slime_brob_time", Now());
    }
    void SplitStones(Obj q, Obj r)
    {
        long n = 0;
        Obj left = new Obj();
        foreach (KeyValuePair<string, object> x in q.Sub("stone"))
        {
            long c = Math.Min(Count(x.Key), Convert.ToInt64(x.Value));
            string[] f;
            if (c <= 0 || !data.Item.TryGetValue(x.Key, out f))
                continue;
            n += c * data.Grow.Const[f[2] == "BLESSSTONE" ? "ExchangeBlessStone" : "ExchangeSoulStone"];
            left[x.Key] = Take(x.Key, c);
        }
        if (n == 0)
        {
            Fail(r);
            return;
        }
        Obj g = Give(new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>("Item_Mon_SoulSculpture", n) });
        foreach (KeyValuePair<string, object> x in left)
            g.Sub("stackable")[x.Key] = x.Value;
        r["changed_inventory_info"] = g;
    }

    // ---- boxes
    void OpenBox(Obj q, Obj r)
    {
        string k = q.Str("box_id");
        long n = Math.Max(1, q.Num("use_count"));
        List<string[]> l = data.More.Get("box", k);
        if (l.Count == 0 || Count(k) < n)
        {
            Fail(r);
            return;
        }
        Obj left = Take(k, n), shown = new Obj();
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        for (long i = 0; i < n; i++)
        {
            string[] f = l[rnd.Next(l.Count)];
            if (f[2] == "nothing")
                continue;
            long c = Math.Max(1, long.Parse(f[3]));
            g.Add(new KeyValuePair<string, long>(f[2], c));
            shown[f[2]] = shown.Num(f[2]) + c;
        }
        Obj inv = Give(g);
        if (!inv.Sub("stackable").ContainsKey(k))
            inv.Sub("stackable")[k] = left;
        r.Set("changed_inventory_info", inv).Set("recv_item_list", shown);
    }
    void ChooseBox(Obj q, Obj r)
    {
        string k = q.Str("box_id");
        string[] f = data.More.Get("cbox", k).Find(delegate(string[] x) { return x[2] == q.Str("selected_item_key"); });
        if (f == null || Count(k) < 1)
        {
            Fail(r);
            return;
        }
        Obj left = Take(k, 1),
            inv = Give(
                new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>(f[2], Math.Max(1, long.Parse(f[3]))) });
        inv.Sub("stackable")[k] = left;
        r.Set("changed_inventory_info", inv).Set("recv_item_key", f[2]);
    }

    // ---- shops with a personal assortment
    long NextReset(string kind)
    {
        long d = DayStart() - data.Grow.Const["SoulStoneDaySplit"];
        if (kind == "general")
            foreach (string c in new string[] { "GeneralShopDaySplit1", "GeneralShopDaySplit2", "GeneralShopDaySplit3",
                                                "GeneralShopDaySplit4" })
                if (d + data.Grow.Const[c] > Now())
                    return d + data.Grow.Const[c];
        long t = d + 86400L;
        while (t <= Now())
            t += 86400L;
        return t;
    }
    Obj Shop(string kind, bool fresh)
    {
        Obj s = save.Sub("shop").Sub(kind);
        if (!fresh && s.Num("reset_dt") > Now())
            return s;
        int lv = MasterLevel();
        long count = 8;
        bool day = s.Num("reset_dt") <= Now();
        foreach (string[] f in data.More.Get("shn", kind))
            if (lv >= int.Parse(f[2]) && lv <= int.Parse(f[3]))
                count = long.Parse(f[4]);
        string group = kind;
        if (kind == "dealer")
            group = "dealer_" + new string[] { "01_Acc", "02_Wea", "03_Remstn", "04_Arm" }[rnd.Next(4)] +
                    (lv < 30   ? "_20"
                     : lv < 45 ? "_30"
                     : lv < 65 ? "_45"
                               : "_65");
        List<string[]> pool = new List<string[]>(data.More.Get("shop", group));
        List<object> items = new List<object>();
        while (items.Count < count && pool.Count > 0)
        {
            string[] f = PickWeighted(pool, 6);
            pool.RemoveAll(delegate(string[] x) { return x[3] == f[3]; });
            items.Add(new Obj()
                          .Set("key", f[2])
                          .Set("item", f[3])
                          .Set("count", (long)rnd.Next(int.Parse(f[4]), int.Parse(f[5]) + 1))
                          .Set("payment", f[7])
                          .Set("price", long.Parse(f[8]))
                          .Set("buy_count", 0L));
        }
        s.Set("items", items)
            .Set("buy_count", 0L)
            .Set("refresh_count", day ? 0L : s.Num("refresh_count"))
            .Set("reset_dt", NextReset(kind))
            .Set("selected_group", group.StartsWith("dealer_") ? group.Substring(7) : "1")
            .Set("version", Now().ToString() + rnd.Next(1000));
        dirty = true;
        return s;
    }
    // The general shop travels as a dictionary, the other two as a list
    static Obj ShopView(string kind, Obj s)
    {
        if (kind != "general")
            return s;
        Obj v = new Obj(), d = new Obj();
        foreach (KeyValuePair<string, object> x in s)
            v[x.Key] = x.Value;
        foreach (object o in s.Arr("items"))
            d[((Obj)o).Str("key")] = o;
        v["items"] = d;
        return v;
    }
    void RefreshShop(Obj q, Obj r, string kind, string field, bool force)
    {
        Obj s = Shop(kind, false);
        if (force)
        {
            long n = s.Num("refresh_count") + 1;
            List<string[]> l = data.More.Get("shr", Math.Min(n, 20).ToString());
            if (l.Count == 0 || !Pay(Diamond, long.Parse(l[0][kind == "general" ? 2 : kind == "soul" ? 3 : 4])))
            {
                Fail(r);
                return;
            }
            s = Shop(kind, true);
            s["refresh_count"] = n;
        }
        r[field] = ShopView(kind, s);
    }
    void BuyFromShop(Obj q, Obj r, string kind)
    {
        foreach (object o in Shop(kind, false).Arr("items"))
        {
            Obj it = (Obj)o;
            if (it.Str("key") != q.Str("product_key"))
                continue;
            string pay = it.Str("payment");
            if (it.Num("buy_count") > 0 || !Pay(pay, it.Num("price")))
                break;
            it["buy_count"] = 1L;
            Bump("A_item_purchase", 1);
            Obj inv =
                Give(new List<KeyValuePair<string, long>> { new KeyValuePair<string, long>(it.Str("item"), it.Num("count")) });
            inv.Sub("asset")[pay] = Money(pay);
            r.Set("changed_inventory_info", inv).Set("product_key", it.Str("key"));
            return;
        }
        Fail(r);
    }
    void BuyAdena(Obj q, Obj r)
    {
        List<string[]> l = data.More.Get("aex", q.Str("product_key"));
        if (l.Count == 0 || !Pay(l[0][3], long.Parse(l[0][4])))
        {
            Fail(r);
            return;
        }
        save.Sub("asset")[Adena] = Money(Adena) + long.Parse(l[0][2]);
        Bump("A_adena_charge", 1);
        r.Set("asset", new Obj().Set(Adena, Money(Adena))).Set("product_key", l[0][1]);
    }
    void ApShop(Obj q, Obj r)
    {
        r["ap_shop_info"] = new Obj()
                                .Set("items", new Obj())
                                .Set("buy_count", Day().Num("ap_bought"))
                                .Set("refresh_count", 0L)
                                .Set("reset_dt", DayStart() + 86400L)
                                .Set("selected_group", "1")
                                .Set("version", "1");
    }
    void BuyAp(Obj q, Obj r)
    {
        long n = Math.Min(10, Day().Num("ap_bought") + 1), dia = Money(Diamond);
        List<string[]> l = data.More.Get("aps", n.ToString());
        RefreshAp();
        long ap = save.Num("ap");
        if (l.Count == 0 || !Pay(Diamond, long.Parse(l[0][4])))
        {
            Fail(r);
            return;
        }
        Day()["ap_bought"] = Day().Num("ap_bought") + 1;
        save["ap"] = ap + long.Parse(l[0][3]);
        dirty = true;
        Bump("A_ap_charge", 1);
        r.Set("ap_timestamp", save.Num("ap_time"))
            .Set("old_dia", dia)
            .Set("new_dia", Money(Diamond))
            .Set("old_ap", ap)
            .Set("new_ap", save.Num("ap"))
            .Set("product_key", l[0][2]);
    }

    // ---- quick clear of a stage finished with three stars
    void Sweep(Obj q, Obj r)
    {
        const string ticket = "Item_Con_Sweep";
        string key = q.Str("stage_key");
        string[] st;
        List<string[]> pool;
        long n = Math.Max(1, Math.Min(50, q.Num("sweep_count")));
        int ap;
        if (!data.Stage.TryGetValue(key, out st) || !data.Reward.TryGetValue(key, out pool) ||
            Field(st[2]).Sub(st[3]).Sub(key).Num("star") < 3 || (ap = StageAp(st[3])) == 0)
        {
            Fail(r);
            return;
        }
        RefreshAp();
        n = Math.Min(n, Math.Min(Count(ticket), save.Num("ap") / ap));
        if (n == 0)
        {
            Fail(r);
            return;
        }
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        List<object> each = new List<object>();
        int zako;
        data.Zako.TryGetValue(key, out zako);
        long before = save.Num("exp");
        int lv = MasterLevel();
        for (long i = 0; i < n; i++)
        {
            Obj t = new Obj();
            for (int z = 0; z < zako; z++)
                Box(key, pool, "0", t);
            Box(key, pool, "1", t);
            foreach (KeyValuePair<string, object> x in t)
                g.Add(new KeyValuePair<string, long>(x.Key, Convert.ToInt64(x.Value)));
            each.Add(t);
            CountStage(st, key, ap);
        }
        save["ap"] = save.Num("ap") - ap * n;
        save["exp"] = Math.Min(data.MasterLv[data.MasterLv.Count - 1][1], before + ap * n);
        int now = MasterLevel();
        foreach (int[] m in data.MasterLv)
            if (m[0] > lv && m[0] <= now)
                save["ap"] = save.Num("ap") + m[3];
        Bump("A_stage_win_quick", n);
        Obj left = Take(ticket, n);
        PutAp(r);
        r.Set("reward", Give(g))
            .Set("items", new Obj().Set(ticket, left))
            .Set("status", 0L)
            .Set("master_exp", save.Num("exp"))
            .Set("get_master_exp", save.Num("exp") - before)
            .Set("sweep_count", n)
            .Set("reward_list", each);
    }
    void CountStage(string[] st, string key, long ap)
    {
        Bump("A_stage_win:" + st[3], 1);
        Bump("A_ap_use", ap);
        foreach (string[] f in data.More.Get("npc", key))
            if (f.Length > 3)
            {
                string[] p = f[3].Split('_');
                if (p.Length > 2)
                    Bump("A_monster_kill:" + p[2], 1);
            }
    }

    // ---- tower of insolence: HP is carried over between fights until the next morning
    Obj Tower()
    {
        Obj t = save.Sub("tower");
        if (t.Num("floor") == 0)
            t["floor"] = 1L;
        long d = DayStart();
        if (t.Num("day") != d)
        {
            t.Set("day", d)
                .Set("tickets", data.Grow.Const["ProudTower_TicketMax"])
                .Set("bought", 0L)
                .Set("deck", new Obj())
                .Set("npc", new Obj());
            dirty = true;
        }
        Obj b = t.Sub("boss");
        foreach (string k in new List<string>(b.Keys))
            if (b.Sub(k).Num("try_date") <= Now())
            {
                b.Remove(k);
                dirty = true;
            }
        return t;
    }
    void TowerState(Obj q, Obj r)
    {
        Obj t = Tower();
        r.Set("boss", t.Sub("boss"))
            .Set("npc", t.Sub("npc"))
            .Set("deck", Deck(t))
            .Set("mercenary", new Obj())
            .Set("try_count", t.Num("tickets"))
            .Set("try_date", t.Num("day"))
            .Set("last_floor", t.Num("floor").ToString())
            .Set("try_floor", t.Num("try") == 0 ? "1" : t.Num("try").ToString())
            .Set("buy_ticket_count", t.Num("bought"));
    }
    static Obj Deck(Obj t)
    {
        Obj d = t.Sub("deck");
        d.Sub("heroes");
        d.Sub("pets");
        d.Sub("mercenary");
        return d;
    }
    void TowerBegin(Obj q, Obj r, bool boss)
    {
        Obj t = Tower();
        string f = q.Str("floor_key");
        long n;
        if (!long.TryParse(f, out n) || n < 1 || n > t.Num("floor") || (boss && !t.Sub("boss").ContainsKey(f)) ||
            t.Num("tickets") < 1)
        {
            Fail(r);
            return;
        }
        t.Set("tickets", t.Num("tickets") - 1).Set("try", n).Set("fight", f + (boss ? "b" : ""));
        dirty = true;
        Bump("A_proud_tower_begin", 1);
        if (!boss)
            Bump("A_proud_tower_begin:" + f, 1);
        r["random_seed"] = (long)rnd.Next(1, int.MaxValue);
        if (boss)
            r["boss"] = t.Sub("boss").Sub(f);
        else
        {
            Obj p = t.Sub("npc").Sub(f);
            p.Sub("npc");
            r["floor_npc"] = p;
        }
    }
    void TowerEnd(Obj q, Obj r, bool boss)
    {
        Obj t = Tower();
        string f = q.Str("floor_key");
        if (t.Str("fight") != f + (boss ? "b" : ""))
        {
            Fail(r);
            return;
        }
        t.Remove("fight");
        dirty = true;
        Obj deck = Deck(t);
        long n = long.Parse(f);
        foreach (string part in new string[] { "heroes", "pets" })
            foreach (KeyValuePair<string, object> x in q.Sub("attack_deck_state").Sub(part))
                deck.Sub(part)[x.Key] = x.Value;
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>(),
                                         lucky = new List<KeyValuePair<string, long>>();
        Obj left = q.Sub(boss ? "boss_npc" : "npc");
        string met = "";
        List<string[]> who = data.More.Get("twb", f);
        string name = who.Count == 0 ? "" : who[0][2].Substring(0, who[0][2].LastIndexOf('_'));
        Bump((boss ? "A_proud_tower_boss_" : "A_proud_tower_") + (q.Bool("success") ? "win:" : "lose:") + (boss ? name : f), 1);
        if (q.Bool("success"))
        {
            Bump("A_proud_tower_win", 1);
            TowerLoot(f, boss ? "boss" : "normal", boss ? 3 : 2, g);
            if (boss)
            {
                TowerLoot(f, "luckybox", 1, lucky);
                Bump("A_proud_tower_lucky_box_get:" + f, 1);
                t.Sub("boss").Remove(f);
            }
            else
            {
                t.Sub("npc").Remove(f);
                if (n == t.Num("floor") && n < 100)
                    t["floor"] = n + 1;
                List<string[]> b = data.More.Get("twb", f);
                if (b.Count > 0)
                {
                    met = b[0][2];
                    Bump("A_proud_tower_boss_find:" + name, 1);
                    t.Sub("boss")[f] = new Obj()
                                           .Set("floor", f)
                                           .Set("try_date", Now() + 86400L)
                                           .Set("boss_npcs", new Obj().Set("npc", new Obj()));
                }
            }
        }
        else if (boss)
        {
            if (t.Sub("boss").ContainsKey(f))
                t.Sub("boss").Sub(f)["boss_npcs"] = left;
        }
        else
            t.Sub("npc")[f] = left;
        r.Set("boss", t.Sub("boss"))
            .Set("reward", Give(g))
            .Set("last_floor", t.Num("floor").ToString())
            .Set("try_floor", f)
            .Set("data_key", "")
            .Set("try_count", t.Num("tickets"))
            .Set("try_date", t.Num("day"))
            .Set("period", 0L);
        if (boss)
            r.Set("attack_deck_state", deck).Set("lucky_box", Give(lucky));
        else
            r.Set("npc", left).Set("boss_class_key", met);
    }
    void TowerLoot(string floor, string type, int n, List<KeyValuePair<string, long>> to)
    {
        List<string[]> l = data.More.Get("twr", floor).FindAll(delegate(string[] f) {
            return f[2] == type && (type != "luckybox" || f[3] != "nothing");
        });
        for (; n > 0 && l.Count > 0; n--)
        {
            string[] f = l[rnd.Next(l.Count)];
            if (f[3] != "nothing")
                to.Add(new KeyValuePair<string, long>(f[3], 1));
        }
    }
    void TowerTicket(Obj q, Obj r)
    {
        Obj t = Tower();
        long n = Math.Max(1, q.Num("buy_count")), cost = 0;
        for (long i = 1; i <= n; i++)
        {
            List<string[]> l = data.More.Get("shr", Math.Min(20, t.Num("bought") + i).ToString());
            cost += l.Count == 0 ? 150 : long.Parse(l[0][5]);
        }
        if (!Pay(Diamond, cost))
        {
            Fail(r);
            return;
        }
        t.Set("bought", t.Num("bought") + n).Set("tickets", t.Num("tickets") + n);
        dirty = true;
        r.Set("now_count", t.Num("tickets"))
            .Set("buy_count", t.Num("bought"))
            .Set("change_inventory_info", Changed().Set("asset", new Obj().Set(Diamond, Money(Diamond))));
    }

    // ---- time cracks
    Obj Crack(string key)
    {
        Obj c = save.Sub("crack").Sub(key);
        long d = DayStart();
        if (c.Num("day") != d)
        {
            c.Set("day", d).Set("ticket", data.Grow.Const["CrackDailyTicketCount"]).Set("ticket_purchase", 0L);
            dirty = true;
        }
        if (c.Num("open") == 0)
            c["open"] = 1L;
        c.Arr("deck");
        return c;
    }
    // Three stars on the hardest open level unlock the next one, so the open level itself always shows its own stars
    Obj CrackView(string key)
    {
        Obj c = Crack(key);
        return new Obj()
            .Set("star", c.Num("star"))
            .Set("ticket", c.Num("ticket"))
            .Set("ticket_ts", Now())
            .Set("ticket_purchase", 0L)
            .Set("ticket_purchase_ts", Now())
            .Set("deck", c.Arr("deck"))
            .Set("difficulty", c.Num("open").ToString());
    }
    bool CrackExists(string key)
    {
        List<string[]> l = data.More.Get("ck", key);
        return l.Count > 0 && l[0][2] != "-1";
    }
    void CrackBegin(Obj q, Obj r)
    {
        string k = q.Str("dungeon");
        long lv;
        if (!CrackExists(k) || !long.TryParse(q.Str("difficulty"), out lv) || lv < 1 || lv > Crack(k).Num("open") ||
            Crack(k).Num("ticket") < 1)
        {
            Fail(r);
            return;
        }
        Bump("A_crack_begin", 1);
        save["crack_fight"] = new Obj().Set("key", k).Set("lv", lv).Set("deck", q.Sub("deck"));
        dirty = true;
        r.Set("random_seed", (long)rnd.Next(1, int.MaxValue)).Set("reward_box", new Obj());
    }
    // Amounts of adena are our own scale: the original kept them on its server
    List<KeyValuePair<string, long>> CrackLoot(string k, long lv, int draws)
    {
        List<string[]> l =
            data.More.Get("ckr", k).FindAll(delegate(string[] f) { return f[2] == lv.ToString() && f[3] != "nothing"; });
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        for (; draws > 0 && l.Count > 0; draws--)
        {
            string it = l[rnd.Next(l.Count)][3];
            g.Add(new KeyValuePair<string, long>(it, it == Adena ? 2500L * lv * (lv + 1) / 2 + rnd.Next(500) : 1));
        }
        return g;
    }
    // "percentage" is the health the boss has left: 0 means victory
    void CrackEnd(Obj q, Obj r)
    {
        object o;
        Obj f = save.TryGetValue("crack_fight", out o) ? o as Obj : null;
        if (f == null)
        {
            Fail(r);
            return;
        }
        save.Remove("crack_fight");
        dirty = true;
        string k = f.Str("key");
        Obj c = Crack(k);
        long lv = f.Num("lv"), pc = q.ContainsKey("percentage") ? Math.Max(0, Math.Min(100, q.Num("percentage"))) : 100,
             star = pc == 0 ? Math.Max(1, 3 - q.Num("count_allies_die")) : 0;
        bool open = false;
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        if (star > 0)
        {
            Bump("A_crack_win", 1);
            c["ticket"] = Math.Max(0, c.Num("ticket") - 1);
            g = CrackLoot(k, lv, 2 + (int)star);
            if (lv == c.Num("open"))
            {
                c["star"] = Math.Max(c.Num("star"), star);
                if (star == 3 && lv < 6)
                {
                    c.Set("open", lv + 1).Set("star", 0L);
                    open = true;
                }
            }
        }
        Obj pets = new Obj();
        foreach (object p in f.Sub("deck").Arr("pets"))
        {
            object pet;
            if (p is string && save.Sub("pets").TryGetValue((string)p, out pet))
                pets[(string)p] = Gain((Obj)pet, 0, data.PetLv);
        }
        PutAp(r);
        r.Set("percentage", pc)
            .Set("score", lv * (100 - pc) * 100 - (star > 0 ? (3 - star) * lv * 1000 : 0))
            .Set("dungeon", k)
            .Set("difficulty", lv.ToString())
            .Set("data_key", "")
            .Set("ticket", c.Num("ticket"))
            .Set("star", star)
            .Set("period", 0L)
            .Set("reward", Give(g))
            .Set("exp_change_hero", Gain(HeroObj(), 0, data.HeroLv))
            .Set("exp_change_pets", pets)
            .Set("new_difficulty_open", open);
    }
    void CrackSweep(Obj q, Obj r)
    {
        string k = q.Str("dungeon");
        long lv;
        if (!CrackExists(k) || !long.TryParse(q.Str("difficulty"), out lv))
        {
            Fail(r);
            return;
        }
        Obj c = Crack(k);
        if (c.Num("ticket") < 1 || !(lv < c.Num("open") || (lv == c.Num("open") && c.Num("star") >= 3)))
        {
            Fail(r);
            return;
        }
        c["ticket"] = c.Num("ticket") - 1;
        Bump("A_crack_begin", 1);
        Bump("A_crack_win", 1);
        r.Set("reward", Give(CrackLoot(k, lv, 5))).Set("items", new Obj()).Set("ticket", c.Num("ticket"));
    }

    // ---- hero transformations
    string[] TransRow(string key, long lv)
    {
        return data.More.Get("tfs", key).Find(delegate(string[] f) { return f[2] == lv.ToString(); });
    }
    void AddTransform(Obj q, Obj r)
    {
        string k = q.Str("transform_key");
        string[] f = TransRow(k, 0);
        Obj l = HeroObj().Sub("transform_list");
        if (f == null || l.ContainsKey(k) || !Pay(f[4], long.Parse(f[5])))
        {
            Fail(r);
            return;
        }
        l[k] = f[3];
        r.Set("strengthen_key", f[3])
            .Set("transform_key", k)
            .Set("transform_list", l)
            .Set("asset_type", f[4])
            .Set("asset_value", Money(f[4]));
    }
    void SetTransform(Obj q, Obj r)
    {
        string k = q.Str("transform_key");
        if (k != "" && !HeroObj().Sub("transform_list").ContainsKey(k))
        {
            Fail(r);
            return;
        }
        HeroObj()["equipped_transform"] = k;
        dirty = true;
        r["equipped_transform"] = k;
    }
    void GrowTransform(Obj q, Obj r)
    {
        string k = q.Str("transform_key");
        Obj l = HeroObj().Sub("transform_list");
        string[] cur = data.More.Get("tfs", k).Find(delegate(string[] f) { return f[3] == l.Str(k); }),
                 next = cur == null ? null : TransRow(k, long.Parse(cur[2]) + 1);
        if (next == null || Count(cur[6]) < long.Parse(cur[7]) || Count(cur[8]) < long.Parse(cur[9]))
        {
            Fail(r);
            return;
        }
        l[k] = next[3];
        r.Set("transform_key", k)
            .Set("strengthen_key", next[3])
            .Set("scroll", new Obj().Set(cur[6], Take(cur[6], long.Parse(cur[7]))))
            .Set("ring", new Obj().Set(cur[8], Take(cur[8], long.Parse(cur[9]))))
            .Set("item", new Obj());
    }

    // ---- enhancement transfer, pet training transfer, option reroll, blessing
    long Table(string t, string a, string b, int col)
    {
        foreach (string[] f in data.More.Get(t, a))
            if (b == null || f[2] == b)
                return long.Parse(f[col]);
        return -1;
    }
    void SwapStrengthen(Obj q, Obj r)
    {
        Obj all = save.Sub("equip");
        string a = q.Str("item_inst_key_1"), b = q.Str("item_inst_key_2");
        string[] ea, eb;
        if (a == b || !all.ContainsKey(a) || !all.ContainsKey(b) ||
            !data.Grow.Equip.TryGetValue(all.Sub(a).Str("class_key"), out ea) ||
            !data.Grow.Equip.TryGetValue(all.Sub(b).Str("class_key"), out eb) || ea[2] != eb[2])
        {
            Fail(r);
            return;
        }
        List<string[]> cost = data.More.Get("xst", ea[6]);
        if (cost.Count == 0 || !Pay(cost[0][3], long.Parse(cost[0][2])))
        {
            Fail(r);
            return;
        }
        long x = all.Sub(a).Num("strengthen");
        all.Sub(a)["strengthen"] = all.Sub(b).Num("strengthen");
        all.Sub(b)["strengthen"] = x;
        dirty = true;
        r.Set("equipment_1", all.Sub(a))
            .Set("equipment_2", all.Sub(b))
            .Set("asset_type", cost[0][3])
            .Set("asset_num_now", Money(cost[0][3]));
    }
    void SwapTraining(Obj q, Obj r)
    {
        Obj all = save.Sub("pets");
        string a = q.Str("pet_key_1"), b = q.Str("pet_key_2");
        if (a == b || !all.ContainsKey(a) || !all.ContainsKey(b))
        {
            Fail(r);
            return;
        }
        long la = TrainLevel(all.Sub(a)), lb = TrainLevel(all.Sub(b)),
             price = Math.Max(0, Math.Max(0, Table("ttr", la.ToString(), null, 2)) -
                                     Math.Max(0, Table("ttr", lb.ToString(), null, 2)));
        if (la <= lb || !Pay(Diamond, price))
        {
            Fail(r);
            return;
        }
        all.Sub(a)["training_key"] = lb > 0 ? a + "_T" + lb : "";
        all.Sub(b)["training_key"] = b + "_T" + la;
        dirty = true;
        LearnPet(a);
        LearnPet(b);
        r.Set("pet_1", all.Sub(a))
            .Set("pet_2", all.Sub(b))
            .Set("back_adena", 0L)
            .Set("adena", Money(Adena))
            .Set("need_diamond", price)
            .Set("diamond", Money(Diamond));
    }
    // Rerolls one option; the item then remembers the slot, and the old value can be bought back once
    void Remodel(Obj q, Obj r)
    {
        Obj all = save.Sub("equip");
        string id = q.Str("remodeling_item_inst_key"), mat = q.Str("material_inst_key"), kind = q.Str("option");
        int slot = (int)q.Num("slot");
        string[] eq;
        List<string[]> l;
        if (!all.ContainsKey(id) || !data.Grow.Equip.TryGetValue(all.Sub(id).Str("class_key"), out eq))
        {
            Fail(r);
            return;
        }
        Obj e = all.Sub(id);
        bool prim = kind == "primary";
        List<object> opts = e.Arr(prim ? "primary_option" : "sub_option");
        if (slot < 0 || slot >= opts.Count)
        {
            Fail(r);
            return;
        }
        if (e.Num("remodeling_chance") > 0 && (e.Str("remodeling_type") != kind || e.Num("remodeling_slot") != slot))
        {
            Fail(r);
            return;
        }
        bool twin = mat != id && all.ContainsKey(mat) && all.Sub(mat).Str("class_key") == e.Str("class_key") &&
                    !all.Sub(mat).Bool("lock") && all.Sub(mat).Arr("equipped_preset_key").Count == 0,
             stack = !twin && Table("run", mat, eq[6], 2) >= 0 && Count(mat) > 0;
        Obj next = null;
        Obj old = (Obj)opts[slot];
        if (prim)
        {
            if (data.Grow.Primary.TryGetValue(eq[3] + "/" + eq[6] + "/" + slot, out l))
            {
                string[] o = l[rnd.Next(l.Count)];
                next = new Obj().Set(o[2], (long)rnd.Next(int.Parse(o[5]), int.Parse(o[6]) + 1));
            }
        }
        else if (data.Grow.Sub.TryGetValue(eq[4] + "/" + eq[6], out l))
        {
            List<string[]> pool = l.FindAll(delegate(string[] x) {
                for (int i = 0; i < opts.Count; i++)
                    if (i != slot && ((Obj)opts[i]).ContainsKey(x[2]))
                        return false;
                return true;
            });
            if (pool.Count > 0)
            {
                string[] o = pool[rnd.Next(pool.Count)];
                next = new Obj().Set(o[2], (long)Math.Round(D(o[4]) + rnd.NextDouble() * (D(o[5]) - D(o[4]))));
            }
        }
        long cost = Table("rmc", eq[6], e.Num("remodeling_chance").ToString(), 3);
        if (cost < 0)
        {
            List<string[]> c = data.More.Get("rmc", eq[6]);
            foreach (string[] x in c)
                cost = Math.Max(cost, long.Parse(x[3]));
        }
        if (!twin && !stack || next == null || !Pay(Adena, cost))
        {
            Fail(r);
            return;
        }
        Bump("A_equipment_option_remodel", 1);
        if (twin)
            all.Remove(mat);
        else
            Take(mat, 1);
        save["remodel_undo"] = new Obj().Set("id", id).Set("option", old).Set("kind", kind).Set("slot", (long)slot);
        opts[slot] = next;
        RollStat(e);
        e.Set("remode_preoption", old)
            .Set("remodeling_chance", e.Num("remodeling_chance") + 1)
            .Set("remodeling_slot", (long)slot)
            .Set("remodeling_type", kind);
        dirty = true;
        r.Set("equipment", e).Set("new_adena", Money(Adena)).Set("delete_material", mat);
    }
    void RemodelBack(Obj q, Obj r)
    {
        string id = q.Str("item_inst_key");
        Obj all = save.Sub("equip"), u = save.Sub("remodel_undo");
        string[] eq, it;
        if (u.Str("id") != id || !all.ContainsKey(id) || !data.Grow.Equip.TryGetValue(all.Sub(id).Str("class_key"), out eq) ||
            !data.Item.TryGetValue(eq[1], out it))
        {
            Fail(r);
            return;
        }
        List<string[]> c = data.More.Get("rmb", eq[6]).FindAll(delegate(string[] x) { return x[2] == SlotOf(eq[2]); });
        if (c.Count == 0 || !Pay(c[0][3], long.Parse(c[0][4])))
        {
            Fail(r);
            return;
        }
        Obj e = all.Sub(id);
        e.Arr(u.Str("kind") == "primary" ? "primary_option" : "sub_option")[(int)u.Num("slot")] = u.Sub("option");
        e.Remove("remode_preoption");
        save.Remove("remodel_undo");
        dirty = true;
        r.Set("equipment", e).Set("payment", c[0][3]).Set("payment_value", Money(c[0][3]));
    }
    void Bless(Obj q, Obj r)
    {
        string key = q.Str("pet_key");
        string stone = "", bk;
        long n = 0;
        string[] it;
        foreach (KeyValuePair<string, object> x in q.Sub("bless_stone"))
        {
            stone = x.Key;
            n = Convert.ToInt64(x.Value);
        }
        if (!save.Sub("pets").ContainsKey(key) || n <= 0 || Count(stone) < n || !data.Item.TryGetValue(stone, out it) ||
            it[2] != "BLESSSTONE" || it[4] != key)
        {
            Fail(r);
            return;
        }
        Obj p = save.Sub("pets").Sub(key);
        bk = p.Str("bless_key");
        List<object> had = PetCostumes(key);
        p["bless_exp"] = p.Num("bless_exp") + n;
        long rank = 0, top;
        string ck = p.Str("class_key");
        long.TryParse(ck.Substring(ck.LastIndexOf('_') + 1), out top);
        foreach (string[] x in data.More.Get("bev"))
            if (p.Num("bless_exp") >= long.Parse(x[2]))
                rank = Math.Max(rank, Math.Min(top, long.Parse(x[1])));
        foreach (string[] x in data.More.Get("bls", key))
            if (long.Parse(x[2]) == rank)
                p["bless_key"] = x[3];
        dirty = true;
        r.Set("bless_stone", new Obj().Set(stone, Take(stone, n)))
            .Set("pet", p)
            .Set("bless_evolve", p.Str("bless_key") != bk)
            .Set("costume", NewCostume(key, had));
    }

    void RegisterModes()
    {
        map["get_achievement_main"] = delegate(Obj q, Obj r)
        {
            MainState(r, "group_reward_take");
        };
        map["complete_achievement_main_group"] = MainDone;
        map["get_achievement_day"] = delegate(Obj q, Obj r)
        {
            DailyState(r);
        };
        map["complete_achievement_day"] = DailyDone;
        map["get_achievement_feat"] = delegate(Obj q, Obj r)
        {
            StepState(r, "qf");
        };
        map["complete_achievement_feat"] = delegate(Obj q, Obj r)
        {
            StepDone(q, r, "qf");
        };
        map["get_achievement_guide"] = delegate(Obj q, Obj r)
        {
            StepState(r, "qg");
            r["complete_count_reward_take"] = 0L;
        };
        map["complete_achievement_guide"] = delegate(Obj q, Obj r)
        {
            StepDone(q, r, "qg");
        };
        map["exchange_strengthen"] = SwapStrengthen;
        map["exchange_training"] = SwapTraining;
        map["remodeling_equip_option"] = Remodel;
        map["getback_remode_preoption"] = RemodelBack;
        map["bless_evolve_pet"] = Bless;
        map["strengthen_equipment"] = Strengthen;
        map["quick_safety_strengthen_equipment"] = SafeStrengthen;
        map["resolve_equipment_curse"] = Uncurse;
        map["produce_item"] = Produce;
        map["compose_equipment"] = Compose;
        map["upgrade_equipment"] = Upgrade2;
        map["disassemble_items"] = delegate(Obj q, Obj r)
        {
            FeedSlime(q, r, "items_list");
        };
        map["feed_slime_brob"] = delegate(Obj q, Obj r)
        {
            FeedSlime(q, r, "equipment_list");
        };
        map["digest_slime_brob"] = DigestSlime;
        map["disassemble_soulstone"] = SplitStones;
        map["use_random_box"] = OpenBox;
        map["open_choice_box"] = ChooseBox;
        map["sweep_stage_easy"] = map["sweep_stage_normal"] = Sweep;
        map["refresh_personal_general_shop"] = delegate(Obj q, Obj r)
        {
            RefreshShop(q, r, "general", "personal_shop_info", q.Bool("is_force"));
        };
        map["buy_item_personal_general_shop"] = delegate(Obj q, Obj r)
        {
            BuyFromShop(q, r, "general");
        };
        map["get_soul_stone_shop_info"] = delegate(Obj q, Obj r)
        {
            RefreshShop(q, r, "soul", "soul_stone_shop_info", false);
        };
        map["refresh_soul_stone_shop"] = delegate(Obj q, Obj r)
        {
            RefreshShop(q, r, "soul", "soul_stone_shop_info", true);
        };
        map["buy_item_soul_stone_shop"] = delegate(Obj q, Obj r)
        {
            BuyFromShop(q, r, "soul");
        };
        map["get_rolko_shop_info"] = delegate(Obj q, Obj r)
        {
            RefreshShop(q, r, "dealer", "rolko_shop_info", false);
            r["is_thumbnail"] = q.Bool("is_thumbnail");
        };
        map["refresh_rolko_shop"] = delegate(Obj q, Obj r)
        {
            RefreshShop(q, r, "dealer", "rolko_shop_info", true);
        };
        map["buy_item_rolko_shop"] = delegate(Obj q, Obj r)
        {
            BuyFromShop(q, r, "dealer");
        };
        map["buy_item_adena_exchange_shop"] = BuyAdena;
        map["refresh_ap_shop"] = ApShop;
        map["buy_item_ap_shop"] = BuyAp;
        map["get_achievement_proud_tower"] = delegate(Obj q, Obj r)
        {
            TowerQuests(r);
        };
        map["complete_achievement_proud_tower"] = TowerQuestDone;
        map["complete_achievement_proud_tower_theme"] = TowerThemeDone;
        map["get_new_achievement_reward"] = delegate(Obj q, Obj r)
        {
            r["has_reward"] = q.Str("category") == "tower" && TowerQuestReady();
        };
        map["get_proud_tower_simple"] = TowerState;
        map["get_proud_tower_summary"] = delegate(Obj q, Obj r)
        {
            Obj t = Tower();
            r.Set("last_floor", t.Num("floor").ToString()).Set("try_count", t.Num("tickets")).Set("try_date", t.Num("day"));
        };
        map["begin_proud_tower"] = delegate(Obj q, Obj r)
        {
            TowerBegin(q, r, false);
        };
        map["begin_proud_tower_boss_floor"] = delegate(Obj q, Obj r)
        {
            TowerBegin(q, r, true);
        };
        map["end_proud_tower_floor"] = delegate(Obj q, Obj r)
        {
            TowerEnd(q, r, false);
        };
        map["end_proud_tower_boss_floor"] = delegate(Obj q, Obj r)
        {
            TowerEnd(q, r, true);
        };
        map["buy_proudtower_ticket"] = TowerTicket;
        map["get_crack_opened"] = delegate(Obj q, Obj r)
        {
            List<object> l = new List<object>();
            foreach (string[] f in data.More.Get("ck"))
                if (f[2] != "-1")
                    l.Add(new Obj()
                              .Set("crack_key", f[1])
                              .Set("open_time", DayStart())
                              .Set("close_time", DayStart() + 86400L)
                              .Set("min_difficulty", 1L)
                              .Set("max_difficulty", 6L));
            r["crack_list"] = l;
        };
        map["get_crack"] = delegate(Obj q, Obj r)
        {
            Obj l = new Obj();
            foreach (string[] f in data.More.Get("ck"))
                if (f[2] != "-1")
                    l[f[1]] = CrackView(f[1]);
            r["crack_list"] = l;
        };
        map["get_crack_deck"] = delegate(Obj q, Obj r)
        {
            Obj l = new Obj();
            foreach (string[] f in data.More.Get("ck"))
                if (f[2] != "-1")
                    l[f[1]] = Crack(f[1]).Arr("deck");
            r["deck"] = l;
        };
        map["update_crack_deck"] = delegate(Obj q, Obj r)
        {
            string k = q.Str("dungeon");
            if (!CrackExists(k))
            {
                Fail(r);
                return;
            }
            Crack(k)["deck"] = q.Arr("deck");
            dirty = true;
            r.Set("dungeon", k).Set("deck", q.Arr("deck")).Set("fail_list", new List<object>());
        };
        map["begin_crack"] = CrackBegin;
        map["end_crack"] = CrackEnd;
        map["sweep_crack"] = CrackSweep;
        map["buy_crack_ticket"] = delegate(Obj q, Obj r)
        {
            string k = q.Str("dungeon");
            long old = Money(Diamond);
            if (!CrackExists(k) || !Pay(Diamond, data.Grow.Const["CrackCostTicket"]))
            {
                Fail(r);
                return;
            }
            Crack(k)["ticket"] = Crack(k).Num("ticket") + 1;
            r.Set("ticket", Crack(k).Num("ticket")).Set("diamond_now", Money(Diamond)).Set("diamond_old", old);
        };
        map["add_transform"] = AddTransform;
        map["set_transform"] = SetTransform;
        map["strengthen_transform"] = GrowTransform;
        map["get_mail_list"] = delegate(Obj q, Obj r)
        {
            r.Set("read_mails", new List<object>()).Set("mails", new List<object>());
        };
        map["get_mail_count"] = map["get_mail_count_notice"] = map["get_new_mail_count"] = delegate(Obj q, Obj r)
        {
            r.Set("mail_count", 0L).Set("clan_mail_count", 0L).Set("tab_mail_count", new List<object> { 0L, 0L, 0L });
        };
    }
}
}
