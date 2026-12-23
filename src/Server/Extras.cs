using System;
using System.Collections.Generic;

namespace RKOffline
{
// Side content: equipment collection and costumes, pet destiny, exploration, fishing
public sealed partial class Game
{
    // ---- equipment collection: every item ever owned counts, a full set opens a costume
    void Seen(string item, long strengthen)
    {
        Obj s = save.Sub("seen");
        if (!s.ContainsKey(item) || s.Num(item) < strengthen)
        {
            s[item] = strengthen;
            dirty = true;
        }
    }
    Obj Collection(string hero)
    {
        Obj all = new Obj(), mine = save.Sub("collection"), seen = save.Sub("seen");
        foreach (object e in save.Sub("equip").Values)
            Seen(((Obj)e).Str("class_key"), ((Obj)e).Num("strengthen"));
        foreach (string[] b in data.More.Get("hbx"))
        {
            if (b[2] != hero)
                continue;
            Obj items = new Obj(), stats = new Obj(), st = mine.ContainsKey(b[1]) ? mine.Sub(b[1]) : null;
            foreach (string[] i in data.More.Get("hbi", b[1]))
                if (seen.ContainsKey(i[2]))
                    items[i[2]] = seen.Num(i[2]);
            if (st != null)
                foreach (string[] s in data.More.Get("hbs", b[1]))
                    if (st.Num(s[2]) == 1)
                        stats[s[2]] = 1L;
                    else if (items.Count >= int.Parse(s[3]))
                        stats[s[2]] = 0L;
            all[b[1]] = new Obj().Set("item_list", items).Set("stat_list", stats).Set("open", st != null);
        }
        return all;
    }
    string[] BoxOf(Obj q)
    {
        List<string[]> b = data.More.Get("hbx", q.Str("group_id"));
        return b.Count == 0 || !save.Sub("heroes").ContainsKey(b[0][2]) ? null : b[0];
    }
    void OpenCollection(Obj q, Obj r)
    {
        string[] b = BoxOf(q);
        if (b == null || save.Sub("collection").ContainsKey(b[1]) || !Pay(b[3], long.Parse(b[4])))
        {
            Fail(r);
            return;
        }
        save.Sub("collection")[b[1]] = new Obj();
        dirty = true;
        r.Set("changed_inventory_info", Changed()).Set("equipment_box", Collection(b[2]));
    }
    void ActivateCollection(Obj q, Obj r)
    {
        string[] b = BoxOf(q);
        string key = q.Str("stat_key");
        string[] s = b == null ? null : data.More.Get("hbs", b[1]).Find(delegate(string[] x) { return x[2] == key; });
        if (s == null || !save.Sub("collection").ContainsKey(b[1]) || save.Sub("collection").Sub(b[1]).Num(key) == 1 ||
            !Collection(b[2]).Sub(b[1]).Sub("stat_list").ContainsKey(key))
        {
            Fail(r);
            return;
        }
        save.Sub("collection").Sub(b[1])[key] = 1L;
        Obj h = save.Sub("heroes").Sub(b[2]);
        if (s[4] != "" && !h.Arr("costumes").Contains(s[4]))
            h.Arr("costumes").Add(s[4]);
        if (s[5] != "")
            h.Sub("equip_costumes")[s[5]] = 1L;
        dirty = true;
        r.Set("class_key", b[2]).Set("hero_equipment_box", Collection(b[2]));
    }

    // ---- costumes
    void DressHero(Obj q, Obj r)
    {
        string hero = q.Str("hero_key"), c = q.Str("costume_key");
        if (!save.Sub("heroes").ContainsKey(hero) ||
            (c != "" && !save.Sub("heroes").Sub(hero).Sub("equip_costumes").ContainsKey(c)))
        {
            Fail(r);
            return;
        }
        Obj h = save.Sub("heroes").Sub(hero);
        h["equipping_costume"] = c;
        dirty = true;
        foreach (KeyValuePair<string, object> p in h)
            r[p.Key] = p.Value;
    }
    // The costume tab uses this newer request; both ways of wearing a costume are kept in step
    void ChangeHeroCostume(Obj q, Obj r)
    {
        string hero = q.Str("hero_class_key"), c = q.Str("hero_costume_key");
        Obj h = save.Sub("heroes").ContainsKey(hero) ? save.Sub("heroes").Sub(hero) : null;
        if (h == null || (c != "" && !h.Arr("costumes").Contains(c)))
        {
            Fail(r);
            return;
        }
        string skin = "";
        if (c != "")
            foreach (string[] s in data.More.Get("hbs"))
                if (s[4] == c)
                    skin = s[5];
        h["equipped_costume"] = c;
        h["equipping_costume"] = skin;
        dirty = true;
        r.Set("hero_class_key", hero).Set("hero_costume_key", c);
    }
    long BlessRank(Obj pet)
    {
        string k = pet.Str("bless_key");
        int i = k.LastIndexOf("_B", StringComparison.Ordinal);
        long n;
        return i >= 0 && long.TryParse(k.Substring(i + 2), out n) ? n : 0;
    }
    List<object> PetCostumes(string pet)
    {
        List<object> l =
            new List<object>(save.Sub("pet_costumes").ContainsKey(pet) ? save.Sub("pet_costumes").Arr(pet) : new List<object>());
        if (!save.Sub("pets").ContainsKey(pet))
            return l;
        Obj p = save.Sub("pets").Sub(pet);
        foreach (string[] c in data.More.Get("pcs", pet))
            if (!l.Contains(c[2]) && ((c[3] == "evolve" && RarityOf(p) >= long.Parse(c[4])) ||
                                      (c[3] == "blessevolve" && BlessRank(p) >= long.Parse(c[4]))))
                l.Add(c[2]);
        return l;
    }
    Obj AllPetCostumes()
    {
        Obj all = new Obj();
        foreach (string p in save.Sub("pets").Keys)
        {
            List<object> l = PetCostumes(p);
            if (l.Count > 0)
                all[p] = l;
        }
        return all;
    }
    // The costume that has just been unlocked by growth; the pet puts it on at once
    string NewCostume(string pet, List<object> before)
    {
        foreach (object c in PetCostumes(pet))
            if (!before.Contains(c))
            {
                save.Sub("pets").Sub(pet)["costume"] = c;
                dirty = true;
                return (string)c;
            }
        return "";
    }
    void DressPet(Obj q, Obj r)
    {
        string p = q.Str("pet_base_key"), c = q.Str("costume_key");
        if (!save.Sub("pets").ContainsKey(p) || (c != "" && !PetCostumes(p).Contains(c)))
        {
            Fail(r);
            return;
        }
        save.Sub("pets").Sub(p)["costume"] = c;
        dirty = true;
        r.Set("pet_base_key", p).Set("costume_key", c);
    }
    void BuyPetCostume(Obj q, Obj r)
    {
        string key = q.Str("costume_key");
        string[] c = data.More.Get("pcs").Find(delegate(string[] x) { return x[2] == key; });
        if (c == null || c[3] != "dia" || PetCostumes(c[1]).Contains(key) || !Pay("Item_Mon_Crystal", long.Parse(c[4])))
        {
            Fail(r);
            return;
        }
        save.Sub("pet_costumes").Arr(c[1]).Add(key);
        if (save.Sub("pets").ContainsKey(c[1]))
            save.Sub("pets").Sub(c[1])["costume"] = key;
        dirty = true;
        r.Set("crystal", Money("Item_Mon_Crystal"))
            .Set("crystal_change", -long.Parse(c[4]))
            .Set("costume", new Obj().Set(c[1], PetCostumes(c[1])));
    }

    // ---- pet destiny. Two of its tasks came from removed modes: arena wins are counted as tower wins, plundering as time crack
    // wins
    long DestinyValue(string[] f)
    {
        Obj c = save.Sub("total");
        string[] t = f[6].Split(',');
        Obj pets = save.Sub("pets"), me = pets.Sub(f[1]), it = pets.ContainsKey(t[0]) ? pets.Sub(t[0]) : null;
        switch (f[5])
        {
        case "A_pet_get":
            return it == null ? 0 : 1;
        case "A_pet_level":
            return it == null ? 0 : Math.Min(Data.Level(data.PetLv, me.Num("exp")), Data.Level(data.PetLv, it.Num("exp")));
        case "A_pet_rarity":
            return it == null ? 0 : Math.Min(RarityOf(me), RarityOf(it));
        case "A_pet_training_step":
            return it == null ? 0 : Math.Min(TrainLevel(me), TrainLevel(it));
        case "A_stage_win":
            return t.Length < 3 ? 0
                                : save.Sub("fields")
                                      .Sub("Field_" + t[1])
                                      .Sub(t[0])
                                      .Sub("Stage_" + t[1] + "_" + t[2] + (t[0] == "easy" ? "_E" : "_N"))
                                      .Num("xth");
        case "A_crack_win":
        case "A_plunder_succeed":
            return c.Num("A_crack_win");
        case "A_pvp_win_against_stronger_get_battle_coin":
            return c.Num("A_proud_tower_win");
        default:
            return Progress(f[5], f[6], c);
        }
    }
    void Destiny(Obj q, Obj r)
    {
        Obj all = new Obj();
        foreach (string p in new List<string>(save.Sub("pets").Keys))
        {
            Obj kv = new Obj();
            foreach (string[] f in data.More.Get("dst", p))
                kv[f[2]] = DestinyValue(f);
            if (kv.Count > 0)
                all[p] = new Obj().Set("kv", kv);
        }
        r["items"] = all;
    }
    void DestinyDone(Obj q, Obj r)
    {
        string p = q.Str("combatants"), d = q.Str("destiny");
        long ix = q.Num("index");
        if (!save.Sub("pets").ContainsKey(p))
        {
            Fail(r);
            return;
        }
        List<string[]> need =
            data.More.Get("dst", p).FindAll(delegate(string[] f) { return f[3] == d && f[4] == ix.ToString(); });
        Obj pet = save.Sub("pets").Sub(p);
        List<object> done = pet.Sub("destiny").Arr(d);
        if (need.Count == 0 || done.Contains(ix))
        {
            Fail(r);
            return;
        }
        foreach (string[] f in need)
            if (DestinyValue(f) < long.Parse(f[7]))
            {
                Fail(r);
                return;
            }
        done.Add(ix);
        dirty = true;
        r["destiny"] = pet.Sub("destiny");
    }

    // ---- exploration: up to five pets leave for 1, 3 or 10 hours and bring one find per half hour from every cleared difficulty
    const long InvestStep = 1800;
    Obj InvestView(string field)
    {
        Obj v = save.Sub("invest").ContainsKey(field) ? save.Sub("invest").Sub(field) : null;
        Obj f = Fields();
        bool can = f.ContainsKey(field) && f.Sub(field).Str("cleared_difficulty") != "";
        return new Obj()
            .Set("events", new List<object>())
            .Set("deck", v != null ? v.Sub("deck") : new Obj().Set("hero", "").Set("pets", new List<object>()))
            .Set("can_investigate", can)
            .Set("field_id", field)
            .Set("deck_hidden", new List<object>())
            .Set("reward", new List<object>())
            .Set("time_check_event", 0L)
            .Set("time_start", v != null ? v.Num("start") : 0L)
            .Set("time_end", v != null ? v.Num("end") : 0L);
    }
    List<object> Exploring()
    {
        List<object> l = new List<object>();
        foreach (object v in save.Sub("invest").Values)
            l.AddRange(((Obj)v).Sub("deck").Arr("pets"));
        return l;
    }
    Obj InvestBegin(string field, long period, Obj deck)
    {
        List<object> away = Exploring(), pets = deck.Arr("pets");
        if (pets.Count < 1 || pets.Count > 5 || (period != 3600 && period != 10800 && period != 36000) ||
            save.Sub("invest").ContainsKey(field) || !InvestView(field).Bool("can_investigate"))
            return null;
        foreach (object p in pets)
            if (!(p is string) || away.Contains(p) || !save.Sub("pets").ContainsKey((string)p))
                return null;
        save.Sub("invest")[field] = new Obj()
                                        .Set("start", Now())
                                        .Set("end", Now() + period)
                                        .Set("deck", new Obj().Set("hero", deck.Str("hero")).Set("pets", new List<object>(pets)));
        dirty = true;
        Bump("A_invest_begin", 1);
        return InvestView(field);
    }
    // Coming back early keeps the finds of every finished half hour
    Obj InvestStop(string field, out Obj reward)
    {
        reward = null;
        if (!save.Sub("invest").ContainsKey(field))
            return null;
        Obj v = save.Sub("invest").Sub(field), was = InvestView(field);
        long steps = Math.Max(0, (Math.Min(Now(), v.Num("end")) - v.Num("start")) / InvestStep);
        Obj sum = new Obj();
        string cleared = Fields().Sub(field).Str("cleared_difficulty");
        foreach (string[] f in data.More.Get("inv", field))
            sum[f[2]] = sum.Num(f[2]) + long.Parse(f[3]) * steps;
        foreach (string d in new string[] { "easy", "norm" })
        {
            List<string[]> pool = data.More.Get("inr", field).FindAll(delegate(string[] x) { return x[2] == d; });
            if (pool.Count == 0)
                continue;
            for (long i = 0; i < steps; i++)
            {
                string it = pool[rnd.Next(pool.Count)][3];
                if (it != "nothing")
                    sum[it] = sum.Num(it) + (it == Adena ? 300 * int.Parse(field.Substring(6)) : it == Diamond ? 3 : 1);
            }
            if (cleared == d)
                break;
        }
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        foreach (KeyValuePair<string, object> x in sum)
            if (Convert.ToInt64(x.Value) > 0)
                g.Add(new KeyValuePair<string, long>(x.Key, Convert.ToInt64(x.Value)));
        if (Now() >= v.Num("end"))
            Bump("A_invest_succeed", 1);
        save.Sub("invest").Remove(field);
        dirty = true;
        reward = Give(g);
        List<object> shown = new List<object>();
        foreach (KeyValuePair<string, long> x in g)
            shown.Add(new Obj().Set("item_class_key", x.Key).Set("count", x.Value));
        return was.Set("reward", shown);
    }
    void InvestExpected(Obj q, Obj r)
    {
        string field = q.Str("field_id");
        Obj all = new Obj();
        foreach (int h in new int[] { 1, 3, 10 })
        {
            List<object> l = new List<object>();
            List<string> seen = new List<string>();
            foreach (string[] f in data.More.Get("inv", field))
            {
                l.Add(new Obj().Set("item_class_key", f[2]).Set("count", long.Parse(f[3]) * 2 * h));
                seen.Add(f[2]);
            }
            foreach (string[] f in data.More.Get("inr", field))
                if (f[3] != "nothing" && !seen.Contains(f[3]))
                {
                    seen.Add(f[3]);
                    l.Add(new Obj().Set("item_class_key", f[3]).Set("count", 1L));
                }
            Obj e = new Obj().Set("reward", l);
            all[h.ToString()] = e;
            all[(h * 3600).ToString()] = e;
        }
        r.Set("field_id", field)
            .Set("bonus", 0L)
            .Set("cleared", Fields().ContainsKey(field) ? Fields().Sub(field).Str("cleared_difficulty") : "")
            .Set("reward", all);
    }

    // ---- fishing: rods wear out and can be repaired, bait is spent on every cast; each 60 points of catch bring a treasure box
    const int BoxScore = 60;
    string[] FishGear(string key, string kind)
    {
        List<string[]> l = data.More.Get("fia", key);
        return l.Count == 0 || !key.StartsWith(kind, StringComparison.Ordinal) ? null : l[0];
    }
    void FishInfo(Obj q, Obj r)
    {
        Obj bait = new Obj();
        foreach (string[] f in data.More.Get("fia"))
            if (f[1].StartsWith("FishingBait", StringComparison.Ordinal))
                bait[f[1]] = Count(f[1]);
        r.Set("rod_dict", save.Sub("fishing").Sub("rods"))
            .Set("bait_dict", bait)
            .Set("fishing_score", save.Sub("fishing").Num("score"));
    }
    void BuyRod(Obj q, Obj r)
    {
        string[] g = FishGear(q.Str("rod_key"), "FishingRod");
        Obj rods = save.Sub("fishing").Sub("rods");
        if (g == null || rods.ContainsKey(g[1]) || !Pay(g[5], long.Parse(g[6])))
        {
            Fail(r);
            return;
        }
        rods[g[1]] = long.Parse(g[4]);
        Obj c = Give(new KeyValuePair<string, long>[] { new KeyValuePair<string, long>(g[1], 1) });
        c.Sub("asset")[g[5]] = Money(g[5]);
        r["changed_inventory_info"] = c;
    }
    void BuyBait(Obj q, Obj r)
    {
        string[] g = FishGear(q.Str("bait_key"), "FishingBait");
        long n = q.Num("count");
        if (g == null || n < 1 || n > 9999 || !Pay(g[5], long.Parse(g[6]) * n))
        {
            Fail(r);
            return;
        }
        Obj c = Give(new KeyValuePair<string, long>[] { new KeyValuePair<string, long>(g[1], n) });
        c.Sub("asset")[g[5]] = Money(g[5]);
        r["changed_inventory_info"] = c;
    }
    void RepairRod(Obj q, Obj r)
    {
        string[] g = FishGear(q.Str("rod_key"), "FishingRod");
        Obj rods = save.Sub("fishing").Sub("rods");
        if (g == null || !rods.ContainsKey(g[1]))
        {
            Fail(r);
            return;
        }
        long lost = long.Parse(g[4]) - rods.Num(g[1]);
        if (lost <= 0 || !Pay(g[7], long.Parse(g[8]) * lost))
        {
            Fail(r);
            return;
        }
        rods[g[1]] = long.Parse(g[4]);
        dirty = true;
        r["changed_inventory_info"] = Changed().Set("asset", new Obj().Set(g[7], Money(g[7])));
    }
    static string FishTier(string key)
    {
        return key.EndsWith("Legend", StringComparison.Ordinal)   ? "3"
               : key.EndsWith("Rarity", StringComparison.Ordinal) ? "2"
                                                                  : "1";
    }
    void CastRod(Obj q, Obj r)
    {
        string[] rod = FishGear(q.Str("rod_key"), "FishingRod"), bait = FishGear(q.Str("bait_key"), "FishingBait");
        Obj f = save.Sub("fishing"), rods = f.Sub("rods");
        if (rod == null || bait == null || rods.Num(rod[1]) < 1 || Count(bait[1]) < 1)
        {
            Fail(r);
            return;
        }
        rods[rod[1]] = rods.Num(rod[1]) - 1;
        Take(bait[1], 1);
        long id = f.Num("casts") + 1;
        f["casts"] = id;
        long op = Math.Max(0, Math.Min(3, q.Num("op_status"))),
             chance = 7000 + long.Parse(rod[3]) + long.Parse(bait[3]) + new long[] { 0, 300, 600, 1000 }[op];
        string fish = "";
        if (rnd.Next(10000) < chance)
            fish = PickWeighted(data.More.Get("frt", "ROD" + FishTier(rod[1]) + "_BAIT" + FishTier(bait[1]) + "_TEAM0"), 3)[2];
        if (fish == "Nothing")
            fish = "";
        f["cast"] = new Obj().Set("id", id.ToString()).Set("fish", fish);
        dirty = true;
        r.Set("fishing_unique_id", id.ToString())
            .Set("hook_time", (long)Math.Max(5, rnd.Next(30, 41) - int.Parse(rod[2]) - int.Parse(bait[2])));
    }
    void PullRod(Obj q, Obj r)
    {
        Obj f = save.Sub("fishing"), c = f.Sub("cast");
        if (c.Str("id") == "" || c.Str("id") != q.Str("fishing_unique_id"))
        {
            Fail(r);
            return;
        }
        string fish = c.Str("fish");
        f.Remove("cast");
        dirty = true;
        if (fish != "")
        {
            List<string[]> k = data.More.Get("fsh", fish);
            long pts = k.Count == 0 ? 0 : new long[] { 2, 4, 8, 15, 30 } [Math.Max(0, Math.Min(4, int.Parse(k[0][2]) - 1))],
                 was = f.Num("score");
            f["score"] = was + pts;
            List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
            g.Add(new KeyValuePair<string, long>(fish, 1));
            long boxes = (was + pts) / BoxScore - was / BoxScore;
            if (boxes > 0)
                g.Add(new KeyValuePair<string, long>("Item_FishingTreasureBox", boxes));
            Give(g);
            Bump("A_fishing", 1);
            refreshBag = true;
        }
        r.Set("fish_key", fish).Set("fishing_score", f.Num("score"));
    }
    bool refreshBag; // asks the client to reload the inventory with the next answer

    // ---- mastery ("Nebula"): permanent bonuses bought with star shards
    const string Shard = "Item_Mon_MasteryPoint";
    const long ResetPrice = 500;
    static readonly HashSet<string> goneTasks =
        new HashSet<string> { "13", "14", "15", "16", "18" }; // tasks of removed modes are reported as completed
    Obj MasteryGroups()
    {
        Obj all = save.Sub("mastery").Sub("groups"), v = new Obj();
        foreach (string[] g in data.More.Get("mgr"))
        {
            Obj l = all.Sub(g[1]);
            long used = 0;
            foreach (string[] m in data.More.Get("mst", g[1]))
                if (long.Parse(m[3]) <= l.Num(m[2]))
                    used += long.Parse(m[4]);
            v[g[1]] = new Obj().Set("mastery_list", l).Set("used_point", used);
        }
        return v;
    }
    void LevelMastery(Obj q, Obj r)
    {
        string id = q.Str("group_id");
        string[] g = data.More.Get("mgr").Find(delegate(string[] x) { return x[1] == id; });
        Obj now = MasteryGroups(), want = q.Sub("star_group_list");
        if (g == null || want.Count == 0 || MasterLevel() < long.Parse(g[4]))
        {
            Fail(r);
            return;
        }
        foreach (string[] x in data.More.Get("mgr"))
            if (long.Parse(x[2]) == long.Parse(g[2]) - 1 && now.Sub(x[1]).Num("used_point") < long.Parse(g[3]))
            {
                Fail(r);
                return;
            }
        Obj have = save.Sub("mastery").Sub("groups").Sub(id);
        long cost = 0;
        List<string[]> rows = data.More.Get("mst", id);
        foreach (string star in new List<string>(want.Keys))
        {
            long to = want.Num(star), from = have.Num(star), steps = 0;
            foreach (string[] m in rows)
                if (m[2] == star && long.Parse(m[3]) > from && long.Parse(m[3]) <= to)
                {
                    cost += long.Parse(m[4]);
                    steps++;
                }
            if (steps == 0 || steps != to - from)
            {
                Fail(r);
                return;
            }
        }
        if (!Pay(Shard, cost))
        {
            Fail(r);
            return;
        }
        foreach (string star in new List<string>(want.Keys))
            have[star] = want.Num(star);
        dirty = true;
        Obj c = Changed();
        c.Sub("asset")[Shard] = Money(Shard);
        r.Set("changed_inventory_info", c).Set("mastery_group_list", MasteryGroups());
    }
    void ResetMastery(Obj q, Obj r)
    {
        long back = 0;
        foreach (object g in MasteryGroups().Values)
            back += ((Obj)g).Num("used_point");
        if (back == 0 || !Pay(Diamond, ResetPrice))
        {
            Fail(r);
            return;
        }
        Obj m = save.Sub("mastery");
        m["groups"] = new Obj();
        m["resets"] = m.Num("resets") + 1;
        save.Sub("asset")[Shard] = Money(Shard) + back;
        dirty = true;
        Obj c = Changed();
        c.Sub("asset").Set(Shard, Money(Shard)).Set(Diamond, Money(Diamond));
        r.Set("changed_inventory_info", c)
            .Set("mastery_info", new Obj().Set("mastery_group_list", MasteryGroups()).Set("reset_count", m.Num("resets")));
    }
    void MasteryShop(Obj q, Obj r)
    {
        r["mastery_shop_info"] = new Obj()
                                     .Set("items", new Obj())
                                     .Set("buy_count", Day().Num("shards_bought"))
                                     .Set("refresh_count", 0L)
                                     .Set("reset_dt", DayStart() + 86400L)
                                     .Set("selected_group", "")
                                     .Set("version", "1");
    }
    void BuyShard(Obj q, Obj r)
    {
        string key = q.Str("product_key");
        string[] p = data.More.Get("mpc").Find(delegate(string[] x) { return x[1] == key; });
        long n = Day().Num("shards_bought");
        if (p == null || n >= data.More.Get("mpc").Count || long.Parse(p[3]) != n + 1 || !Pay(Diamond, long.Parse(p[4])))
        {
            Fail(r);
            return;
        }
        Day()["shards_bought"] = n + 1;
        Obj c = Give(new KeyValuePair<string, long>[] { new KeyValuePair<string, long>(Shard, long.Parse(p[2])) });
        c.Sub("asset")[Diamond] = Money(Diamond);
        r.Set("changed_inventory_info", c).Set("product_key", key);
    }
    long MasteryTask(string[] f)
    {
        long n = 0;
        Obj c = save.Sub("total"), pets = save.Sub("pets");
        if (f[3] == "A_pet_star_count")
        {
            foreach (object p in pets.Values)
                n += f[4] == "bless" ? BlessRank((Obj)p) : RarityOf((Obj)p);
            return n;
        }
        n = Progress(f[3] == "A_crack_lose" ? "A_crack_win" : f[3], f[4], c);
        return f[6] == "0" ? n : Math.Max(0, n - save.Sub("mastery").Sub("spent").Num(f[1]));
    }
    // Tasks of one group come one after another; the counter keeps what is left after a completed step
    void MasteryTasks(Obj r)
    {
        Obj items = new Obj(), done = save.Sub("mastery").Sub("done"), at = new Obj();
        List<object> complete = new List<object>();
        foreach (string[] f in data.More.Get("mpa"))
        {
            if (goneTasks.Contains(f[1]))
            {
                complete.Add(f[2]);
                continue;
            }
            long i = at.Num(f[1]);
            at[f[1]] = i + 1;
            if (i < done.Num(f[1]))
                complete.Add(f[2]);
            else if (i == done.Num(f[1]))
                items[f[2]] = Math.Min(MasteryTask(f), 2000000000L);
        }
        r.Set("items", items).Set("complete", complete);
    }
    void ClaimMastery(Obj q, Obj r)
    {
        long sum = 0;
        Obj m = save.Sub("mastery"), done = m.Sub("done");
        foreach (object k in q.Arr("key_list"))
        {
            string key = k as string;
            string[] f = data.More.Get("mpa").Find(delegate(string[] x) { return x[2] == key; });
            if (f == null || goneTasks.Contains(f[1]))
                continue;
            List<string[]> l = data.More.Get("mpa", f[1]);
            int i = l.FindIndex(delegate(string[] x) { return x[2] == key; });
            if (i != done.Num(f[1]) || MasteryTask(f) < long.Parse(f[5]))
                continue;
            done[f[1]] = i + 1L;
            if (f[6] != "0")
            {
                Obj s = m.Sub("spent");
                s[f[1]] = s.Num(f[1]) + long.Parse(f[5]);
            }
            sum += long.Parse(f[7]);
        }
        if (sum == 0)
        {
            Fail(r);
            return;
        }
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        g.Add(new KeyValuePair<string, long>(Shard, sum));
        PayOut(r, g);
        MasteryTasks(r);
    }

    void RegisterExtras()
    {
        map["get_mastery"] = delegate(Obj q, Obj r)
        {
            r.Set("mastery_group_list", MasteryGroups()).Set("reset_count", save.Sub("mastery").Num("resets"));
        };
        map["level_up_mastery"] = LevelMastery;
        map["reset_mastery"] = ResetMastery;
        map["refresh_mastery_shop"] = MasteryShop;
        map["buy_item_mastery_shop"] = BuyShard;
        map["get_achievement_mastery"] = delegate(Obj q, Obj r)
        {
            MasteryTasks(r);
        };
        map["complete_achievement_mastery"] = ClaimMastery;
        map["get_hero_equipment_box_info"] = delegate(Obj q, Obj r)
        {
            Obj all = new Obj();
            foreach (string h in new List<string>(save.Sub("heroes").Keys))
                all[h] = Collection(h);
            r["equipment_box_list"] = all;
        };
        map["open_equipment_box"] = OpenCollection;
        map["activate_equipment_box_stat"] = ActivateCollection;
        map["dress_hero_costume"] = DressHero;
        map["change_hero_costume"] = ChangeHeroCostume;
        map["get_pet_costume"] = delegate(Obj q, Obj r)
        {
            r["costume_list"] = PetCostumes(q.Str("pet_base_key"));
        };
        map["change_costume"] = DressPet;
        map["buy_costume"] = BuyPetCostume;
        map["get_achievement_combatants"] = Destiny;
        map["complete_achievement_combatants"] = DestinyDone;
        map["get_invest"] = delegate(Obj q, Obj r)
        {
            Obj all = new Obj();
            foreach (string f in Fields().Keys)
                all[f] = InvestView(f);
            r["summary"] = all;
        };
        // The screen reloads the plundering counter as soon as it expires, so the answer must lie in the future
        map["get_plunder"] = delegate(Obj q, Obj r)
        {
            r["plunder"] = new Obj()
                               .Set("daily_search_count", 0L)
                               .Set("reset_dt", DayStart() + 8 * 86400L)
                               .Set("server_user_id", Uid)
                               .Set("user_id", Uid);
        };
        map["get_pets_using_investigate"] = delegate(Obj q, Obj r)
        {
            r["pets"] = Exploring();
        };
        map["get_invest_reward_expected"] = InvestExpected;
        map["read_invest_event"] = delegate(Obj q, Obj r)
        {
            r["time_check_event"] = q.Num("check_time");
        };
        map["begin_invest"] = delegate(Obj q, Obj r)
        {
            Obj v = InvestBegin(q.Str("field_id"), q.Num("period"), q.Sub("deck"));
            if (v == null)
                Fail(r);
            else
                r.Set("invest", v).Set("adena_new", Money(Adena)).Set("adena_old", Money(Adena));
        };
        map["stop_invest"] = delegate(Obj q, Obj r)
        {
            Obj g, v = InvestStop(q.Str("field_id"), out g);
            if (v == null)
                Fail(r);
            else
                r.Set("invest", v).Set("rewards", g);
        };
        map["begin_invest_all"] = delegate(Obj q, Obj r)
        {
            List<object> l = new List<object>();
            foreach (object o in q.Arr("investigation_list"))
            {
                Obj x = o as Obj;
                if (x == null)
                    continue;
                Obj v = InvestBegin(x.Str("field_id"), q.Num("period"), x.Sub("deck"));
                if (v != null)
                    l.Add(new Obj().Set("invest", v).Set("adena_new", Money(Adena)).Set("adena_old", Money(Adena)));
            }
            r["begin_invest_list"] = l;
        };
        map["stop_invest_all"] = delegate(Obj q, Obj r)
        {
            List<object> l = new List<object>();
            foreach (object o in q.Arr("field_id_list"))
            {
                Obj g, v = InvestStop(o as string ?? "", out g);
                if (v != null)
                    l.Add(new Obj().Set("invest", v).Set("rewards", g));
            }
            r["stop_invest_list"] = l;
        };
        map["get_user_fishing_info"] = FishInfo;
        map["buy_fishing_rod"] = BuyRod;
        map["buy_fishing_bait"] = BuyBait;
        map["repair_fishing_rod"] = RepairRod;
        map["start_fishing"] = CastRod;
        map["end_fishing"] = PullRod;
        map["enter_fishing_lobby"] = delegate(Obj q, Obj r) {};
        map["get_members_fishing_score"] = delegate(Obj q, Obj r)
        {
            r["mem_score_dict"] = new Obj();
        };
    }
}
}
