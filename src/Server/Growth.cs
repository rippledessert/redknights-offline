using System;
using System.Collections.Generic;
using System.Globalization;

namespace RKOffline
{
// Growth tables: evolution, training, skills, summoning, equipment options
public sealed class Growth
{
    public readonly Dictionary<string, string[]> Evolve = new Dictionary<string, string[]>(),
                                                 Combatant = new Dictionary<string, string[]>(),
                                                 Rarity = new Dictionary<string, string[]>();
    public readonly Dictionary<string, string[]> Training = new Dictionary<string, string[]>(),
                                                 TrainingKey = new Dictionary<string, string[]>(),
                                                 Equip = new Dictionary<string, string[]>();
    public readonly Dictionary<string, List<string[]>> Material = new Dictionary<string, List<string[]>>(),
                                                       Gacha = new Dictionary<string, List<string[]>>();
    public readonly Dictionary<string, List<string[]>> Primary = new Dictionary<string, List<string[]>>(),
                                                       Sub = new Dictionary<string, List<string[]>>();
    public readonly Dictionary<string, long> SkillCost = new Dictionary<string, long>(), Const = new Dictionary<string, long>();
    public readonly Dictionary<string, string> SkillCategory = new Dictionary<string, string>(),
                                               Stone = new Dictionary<string, string>();

    public void Add(string[] f)
    {
        switch (f[0])
        {
        case "evo":
            Evolve[f[1] + "/" + f[2]] = f;
            break;
        case "cmb":
            Combatant[f[1] + "/" + f[2]] = f;
            Rarity[f[3]] = f;
            break;
        case "tr":
            Training[f[1] + "/" + f[2]] = f;
            TrainingKey[f[3]] = f;
            break;
        case "trm":
            Put(Material, f[1], f);
            break;
        case "sc":
            SkillCost[f[1] + "/" + f[2]] = long.Parse(f[3]);
            break;
        case "gacha":
            Put(Gacha, f[1] + "/" + f[2], f);
            break;
        case "eq":
            Equip[f[1]] = f;
            break;
        case "prim":
            Put(Primary, f[1] + "/" + f[3] + "/" + f[4], f);
            break;
        case "sub":
            Put(Sub, f[1] + "/" + f[3], f);
            break;
        case "const":
            Const[f[1]] = long.Parse(f[2]);
            break;
        case "skill":
            SkillCategory[f[2]] = f[4];
            break;
        case "item":
            if (f[2] == "SOULSTONE")
                Stone[f[4]] = f[1];
            break;
        }
    }
    static void Put(Dictionary<string, List<string[]>> d, string k, string[] f)
    {
        List<string[]> l;
        if (!d.TryGetValue(k, out l))
            d[k] = l = new List<string[]>();
        l.Add(f);
    }
}

public sealed partial class Game
{
    static readonly string[] Slots = { "weapon", "armor", "helm", "gloves", "boots", "cloak", "ring", "earring", "necklace" };
    static string SlotOf(string type)
    {
        switch (type)
        {
        case "ARMOR":
            return "armor";
        case "HEAD":
            return "helm";
        case "GLOVES":
            return "gloves";
        case "BOOTS":
            return "boots";
        case "CLOAK":
            return "cloak";
        case "RING":
            return "ring";
        case "EARRING":
            return "earring";
        case "NECKLACE":
            return "necklace";
        default:
            return "weapon";
        }
    }
    long Money(string k) { return save.Sub("asset").Num(k); }
    bool Pay(string k, long n)
    {
        if (n < 0 || Money(k) < n)
            return false;
        save.Sub("asset")[k] = Money(k) - n;
        dirty = true;
        if (k == Diamond)
            Bump("A_diamond_use", n);
        return true;
    }
    long Count(string item)
    {
        object o;
        return save.Sub("stack").TryGetValue(item, out o) && o is Obj ? ((Obj)o).Num("count") : 0;
    }
    Obj Take(string item, long n)
    {
        Obj s = save.Sub("stack").Sub(item);
        s.Set("count", Math.Max(0, s.Num("count") - n)).Set("time_add", Now());
        dirty = true;
        return new Obj().Set("count", s.Num("count")).Set("time_add", s.Num("time_add"));
    }
    int RarityOf(Obj pet)
    {
        string[] f;
        return data.Grow.Rarity.TryGetValue(pet.Str("class_key"), out f) ? int.Parse(f[2]) : 1;
    }
    long TrainLevel(Obj pet)
    {
        string[] f;
        return data.Grow.TrainingKey.TryGetValue(pet.Str("training_key"), out f) ? long.Parse(f[2]) : 0;
    }
    string[] PickWeighted(List<string[]> l, int at)
    {
        double sum = 0;
        foreach (string[] f in l)
            sum += D(f[at]);
        double x = rnd.NextDouble() * sum;
        foreach (string[] f in l)
        {
            x -= D(f[at]);
            if (x < 0)
                return f;
        }
        return l[l.Count - 1];
    }
    static double D(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
    // Error 10001: the client already checks prices, so this only guards against stale state
    static void Fail(Obj r) { r["error_code"] = 10001L; }

    // Main stat (attack or defence); also repairs items made before it existed and turns "random resist" into a real element
    void RollStat(Obj e)
    {
        List<string[]> l = data.More.Get("pst", e.Str("class_key"));
        if (l.Count > 0 && e.Sub("primary_stat").Count == 0)
        {
            e["primary_stat"] = new Obj().Set(l[0][2], (long)rnd.Next(int.Parse(l[0][3]), int.Parse(l[0][4]) + 1));
            dirty = true;
        }
        foreach (string part in new string[] { "primary_option", "sub_option" })
        {
            List<object> o = e.Arr(part);
            for (int i = 0; i < o.Count; i++)
                foreach (string res in new string[] { "attr_res", "cond_res" })
                    if (((Obj)o[i]).ContainsKey(res))
                    {
                        l = data.More.Get("rso", res);
                        o[i] = new Obj().Set(l[rnd.Next(l.Count)][2], ((Obj)o[i])[res]);
                        dirty = true;
                        break;
                    }
        }
    }
    double StatGrowth(Obj e)
    {
        List<string[]> k = data.More.Get("esk", e.Str("class_key"));
        if (k.Count > 0)
            foreach (string[] f in data.More.Get("sst", k[0][2]))
                if (f[2] == e.Num("strengthen").ToString())
                    return D(f[3]);
        return 0;
    }

    void RollOptions(Obj e, string key)
    {
        RollStat(e);
        string[] q;
        if (!data.Grow.Equip.TryGetValue(key, out q))
            return;
        List<string[]> l;
        List<object> prim = e.Arr("primary_option"), sub = e.Arr("sub_option");
        for (int slot = 0; slot < 5; slot++)
            if (data.Grow.Primary.TryGetValue(q[3] + "/" + q[6] + "/" + slot, out l))
            {
                string[] f = l[rnd.Next(l.Count)];
                prim.Add(new Obj().Set(f[2], (long)rnd.Next(int.Parse(f[5]), int.Parse(f[6]) + 1)));
            }
        if (!data.Grow.Sub.TryGetValue(q[4] + "/" + q[6], out l))
            return;
        List<string[]> pool = new List<string[]>(l);
        for (int n = int.Parse(q[5]); n > 0 && pool.Count > 0; n--)
        {
            int i = rnd.Next(pool.Count);
            string[] f = pool[i];
            pool.RemoveAll(delegate(string[] x) { return x[2] == f[2]; });
            sub.Add(new Obj().Set(f[2], (long)Math.Round(D(f[4]) + rnd.NextDouble() * (D(f[5]) - D(f[4])))));
        }
        RollStat(e);
    }

    // Start of the current "game day": the original server split days at 05:00
    long DayStart()
    {
        long tz = (long)(DateTime.Now - DateTime.UtcNow).TotalSeconds;
        tz = (long)Math.Round(tz / 60.0) * 60;
        long split;
        if (!data.Grow.Const.TryGetValue("SoulStoneDaySplit", out split))
            split = 18000;
        long t = Now() + tz - split;
        return t - t % 86400 - tz + split;
    }
    Obj Bucket(string kind)
    {
        Obj b = save.Sub("gacha").Sub(kind);
        long day = DayStart();
        string free = kind == "adena"   ? "SoulStoneAdenaGachaFreeCount"
                      : kind == "dia"   ? "SoulStoneDiaGachaFreeCount"
                      : kind == "equip" ? "SoulStoneEquipmentFreeCount"
                                        : "";
        if (b.Num("day") != day)
        {
            long n;
            b.Set("day", day).Set("free", data.Grow.Const.TryGetValue(free, out n) ? n : 0L);
            dirty = true;
        }
        return b;
    }
    Obj BucketStatus(string kind)
    {
        Obj b = Bucket(kind);
        return new Obj()
            .Set("try_count", b.Num("try"))
            .Set("free_coupon_count", b.Num("free"))
            .Set("free_coupon_reset_dt", b.Num("day") + 86400L)
            .Set("reset_dt", b.Num("day") + 86400L);
    }

    void Summon(Obj q, Obj r)
    {
        string pay = q.Str("gacha_type"),
               kind = pay == Adena         ? "adena"
                      : pay == Diamond     ? "dia"
                      : pay == "equipment" ? "equip"
                                           : "rare",
               money = kind == "adena" ? Adena : Diamond;
        long n = q.Num("gacha_count");
        if (n != 1 && n != 10 && !(n == 100 && kind == "adena"))
        {
            Fail(r);
            return;
        }
        Obj b = Bucket(kind);
        string pk = kind == "adena"   ? "SoulStoneAdenaPrice"
                    : kind == "dia"   ? "SoulStoneDiaPrice"
                    : kind == "equip" ? "SoulStoneEquipmentPrice"
                                      : "SoulStoneRareEquipmentPrice";
        long price = n == 1 ? data.Grow.Const[pk] : data.Grow.Const[pk + "_10"] * (n / 10);
        if (q.Bool("use_coupon") && n == 1 && b.Num("free") > 0)
            b["free"] = b.Num("free") - 1;
        else if (!Pay(money, price))
        {
            Fail(r);
            return;
        }
        List<KeyValuePair<string, long>> got = new List<KeyValuePair<string, long>>(),
                                         bonus = new List<KeyValuePair<string, long>>();
        List<string[]> l;
        Dictionary<string, List<string[]>> g = data.Grow.Gacha;
        string hero = save.Str("hero").Replace("CH_H_", "");
        long step = save.Num("tuto_summon") + 1;
        if (q.Str("tutorial_key") != "" && kind == "dia" && n == 1 && g.TryGetValue("dia/tuto" + step + "_" + hero, out l))
        {
            save["tuto_summon"] = step;
            b["try"] = b.Num("try") + 1;
            Draw(l, got);
        }
        else
            for (int i = 0; i < n; i++)
            {
                long t = b.Num("try") + 1;
                b["try"] = t;
                if (kind == "dia" && n == 10 && i == 9)
                {
                    Draw(g["dia/pet"], got);
                    Draw(g["dia/stn_B"], bonus);
                    continue;
                } // the button promises one S-class pet and one bless stone
                if (t % 10 != 0 || !g.TryGetValue(kind + "/fixed", out l))
                    l = g[kind + "/common"];
                Draw(l, got);
                if (n >= 10 && i % 10 == 9)
                    foreach (string x in new string[] { "/bonus_A", "/bonus_GP" })
                        if (g.TryGetValue(kind + x, out l))
                            Draw(l, bonus);
            }
        Bump("A_gacha:" + (kind == "adena" ? "gold" : "bm"), n);
        List<object> a = new List<object>(), c = new List<object>();
        foreach (KeyValuePair<string, long> x in got)
            a.Add(Entry(x));
        foreach (KeyValuePair<string, long> x in bonus)
            c.Add(Entry(x));
        List<KeyValuePair<string, long>> all = new List<KeyValuePair<string, long>>(got);
        all.AddRange(bonus);
        Obj inv = Give(all);
        inv.Sub("asset")[money] = Money(money);
        r.Set("changed_inventory_info", inv)
            .Set("gacha_type", pay)
            .Set("dia_mileage", 0L)
            .Set("rare_mileage", 0L)
            .Set("items", a)
            .Set("bonus_items", c);
    }
    static Obj Entry(KeyValuePair<string, long> x)
    {
        return new Obj().Set("item_class_key", x.Key).Set("count", x.Value).Set("extra", 1L);
    }
    void Draw(List<string[]> l, List<KeyValuePair<string, long>> to)
    {
        string[] f = PickWeighted(l, 6);
        to.Add(new KeyValuePair<string, long>(f[3], rnd.Next(int.Parse(f[4]), int.Parse(f[5]) + 1)));
    }

    void EvolvePet(Obj q, Obj r, bool create)
    {
        string key = q.Str("pet_key"), stone;
        object o;
        Obj pets = save.Sub("pets"), pet = pets.TryGetValue(key, out o) ? o as Obj : null;
        string[] e, next;
        if (!data.Pet.ContainsKey(key) || create == (pet != null) || !data.Grow.Stone.TryGetValue(key, out stone))
        {
            Fail(r);
            return;
        }
        int to = create ? int.Parse(data.Grow.Rarity[data.Pet[key][2]][2]) : RarityOf(pet) + 1;
        if (!data.Grow.Evolve.TryGetValue((create ? "soul/" : "evolve/") + to, out e) ||
            !data.Grow.Combatant.TryGetValue(key + "/" + to, out next) || Count(stone) < long.Parse(e[3]) ||
            !Pay(Adena, long.Parse(e[4])))
        {
            Fail(r);
            return;
        }
        Obj left = Take(stone, long.Parse(e[3]));
        if (create)
        {
            pet = AddPet(key);
            LearnPet(key);
            r["pet"] = pet;
        }
        else
        {
            List<object> had = PetCostumes(key);
            pet["class_key"] = next[3];
            r.Set("new_class_key", next[3]).Set("costume", NewCostume(key, had));
        }
        r.Set("new_adena", Money(Adena)).Set("new_soul", left.Num("count"));
    }

    void TrainPet(Obj q, Obj r)
    {
        string key = q.Str("pet_key");
        object o;
        Obj pet = save.Sub("pets").TryGetValue(key, out o) ? o as Obj : null;
        string[] f;
        if (pet == null || !data.Grow.Training.TryGetValue(key + "/" + (TrainLevel(pet) + 1), out f))
        {
            Fail(r);
            return;
        }
        List<string[]> mats;
        if (!data.Grow.Material.TryGetValue(f[5], out mats))
            mats = new List<string[]>();
        foreach (string[] m in mats)
            if (Count(m[2]) < long.Parse(m[3]))
            {
                Fail(r);
                return;
            }
        if (!Pay(Adena, long.Parse(f[4])))
        {
            Fail(r);
            return;
        }
        Bump("A_pet_training_step_up", 1);
        Obj used = new Obj();
        foreach (string[] m in mats)
            used[m[2]] = Take(m[2], long.Parse(m[3]));
        pet["training_key"] = f[3];
        List<string> before = new List<string>(pet.Sub("skill").Keys);
        LearnPet(key);
        string learned = "";
        foreach (string s in pet.Sub("skill").Keys)
            if (!before.Contains(s))
                learned = s;
        r.Set("adena", Money(Adena)).Set("training_combatant_key", f[3]).Set("learn_skill", learned).Set("materials", used);
    }

    // Raises one skill by up to n levels while the owner level and money allow; returns the reached level
    long RaiseSkill(Obj who, string skill, long n, long cap)
    {
        Obj sk = who.Sub("skill");
        string cat;
        if (!sk.ContainsKey(skill) || !data.Grow.SkillCategory.TryGetValue(skill, out cat))
            return 0;
        long lv = sk.Num(skill), cost;
        for (; n > 0 && lv < cap && data.Grow.SkillCost.TryGetValue(cat + "/" + (lv + 1), out cost) && Pay(Adena, cost); n--)
            lv++;
        Bump(who.ContainsKey("training_key") ? "A_pet_skill_level_up" : "A_hero_skill_level_up", lv - sk.Num(skill));
        sk[skill] = lv;
        return lv;
    }
    void HeroSkill(Obj q, Obj r)
    {
        Obj h = save.Sub("heroes").Sub(save.Str("hero"));
        long lv = RaiseSkill(h, q.Str("skill_key"), Math.Max(1, q.Num("level_up_point")), Data.Level(data.HeroLv, h.Num("exp")));
        if (lv == 0)
        {
            Fail(r);
            return;
        }
        r.Set("skill_key", q.Str("skill_key")).Set("adena", Money(Adena)).Set("level", lv);
    }
    void PetSkill(Obj q, Obj r)
    {
        object o;
        Obj p = save.Sub("pets").TryGetValue(q.Str("pet_base_key"), out o) ? o as Obj : null;
        if (p == null)
        {
            Fail(r);
            return;
        }
        long lv = RaiseSkill(p, q.Str("skill_key"), Math.Max(1, q.Num("level_up_point")), Data.Level(data.PetLv, p.Num("exp")));
        if (lv == 0)
        {
            Fail(r);
            return;
        }
        r.Set("pet_base_key", q.Str("pet_base_key"))
            .Set("skill_key", q.Str("skill_key"))
            .Set("adena", Money(Adena))
            .Set("level", lv);
    }
    // "Upgrade all": one level per pass over the requested skills, so money is spread evenly
    void AllSkills(Obj q, Obj r, bool isPet)
    {
        object o;
        Obj who = isPet ? (save.Sub("pets").TryGetValue(q.Str("pet_base_key"), out o) ? o as Obj : null)
                        : save.Sub("heroes").Sub(save.Str("hero"));
        if (who == null)
        {
            Fail(r);
            return;
        }
        long cap = Data.Level(isPet ? data.PetLv : data.HeroLv, who.Num("exp"));
        bool any = true;
        while (any)
        {
            any = false;
            foreach (object k in q.Arr("skill_list"))
            {
                string s = Convert.ToString(k);
                long a = who.Sub("skill").Num(s);
                if (a > 0 && RaiseSkill(who, s, 1, cap) > a)
                    any = true;
            }
        }
        Obj d = new Obj();
        foreach (object k in q.Arr("skill_list"))
        {
            string s = Convert.ToString(k);
            if (who.Sub("skill").ContainsKey(s))
                d[s] = who.Sub("skill").Num(s);
        }
        if (isPet)
            r["pet_base_key"] = q.Str("pet_base_key");
        r.Set("adena", Money(Adena)).Set("skill_dict", d);
    }

    void ExpPotion(Obj q, Obj r)
    {
        string key = q.Str("target_class_key");
        object o;
        bool isPet = save.Sub("pets").TryGetValue(key, out o);
        if (!isPet && !save.Sub("heroes").TryGetValue(key, out o))
        {
            Fail(r);
            return;
        }
        long exp = 0;
        Obj left = new Obj();
        foreach (KeyValuePair<string, object> p in q.Sub("use_potion_list"))
        {
            string[] f;
            long n = Convert.ToInt64(p.Value);
            if (n <= 0 || Count(p.Key) < n || !data.Item.TryGetValue(p.Key, out f))
            {
                Fail(r);
                return;
            }
            exp += long.Parse(f[6]) * n;
        }
        foreach (KeyValuePair<string, object> p in q.Sub("use_potion_list"))
            left[p.Key] = Take(p.Key, Convert.ToInt64(p.Value));
        r["exp_change_info"] = Gain((Obj)o, exp, isPet ? data.PetLv : data.HeroLv);
        r["changed_inventory_info"] = Changed().Set("stackable", left);
        LearnAll();
    }
    void ApPotion(Obj q, Obj r)
    {
        string k = q.Str("potion_id");
        string[] f;
        long n = Math.Max(1, q.Num("use_count"));
        if (Count(k) < n || !data.Item.TryGetValue(k, out f))
        {
            Fail(r);
            return;
        }
        RefreshAp();
        Bump("A_ap_charge", n);
        save["ap"] = save.Num("ap") + Math.Max(1, long.Parse(f[6])) * n;
        r["changed_inventory_info"] = Changed().Set("stackable", new Obj().Set(k, Take(k, n)));
        PutAp(r);
    }
    static Obj Changed()
    {
        return new Obj()
            .Set("asset", new Obj())
            .Set("stackable", new Obj())
            .Set("equipment", new List<object>())
            .Set("costume", new Obj())
            .Set("pets", new List<object>())
            .Set("lst_add_req", new List<object>());
    }

    // ---- equipment of the active hero
    Obj Preset(out string key)
    {
        Obj h = save.Sub("heroes").Sub(save.Str("hero"));
        key = h.Str("equipped_preset_key");
        if (key == "")
        {
            key = "1";
            h["equipped_preset_key"] = key;
        }
        return h.Sub("equipped_preset").Sub(key);
    }
    Obj Wear(Obj p, string preset, string slot, string inst)
    {
        Obj old = p.Str(slot) == "" ? null : save.Sub("equip").Sub(p.Str(slot));
        string hero = save.Str("hero");
        if (old != null)
        {
            List<object> l = old.Arr("equipped_preset_key");
            l.Remove(preset);
            if (l.Count == 0)
                old["equipped"] = "";
        }
        if (inst == "")
            p.Remove(slot);
        else
        {
            p[slot] = inst;
            Obj e = save.Sub("equip").Sub(inst);
            e["equipped"] = hero;
            List<object> l = e.Arr("equipped_preset_key");
            if (!l.Contains(preset))
                l.Add(preset);
        }
        dirty = true;
        return old;
    }
    bool Usable(Obj e)
    {
        string[] f;
        string h = save.Str("hero");
        return data.Item.TryGetValue(e.Str("class_key"), out f) && (f[5] == h || f[5] == "Common") &&
               data.Grow.Equip.ContainsKey(e.Str("class_key")) && (e.Str("equipped") == "" || e.Str("equipped") == h);
    }
    void Equip(Obj q, Obj r)
    {
        string id = q.Str("item_key"), k;
        object o;
        if (!save.Sub("equip").TryGetValue(id, out o) || !Usable((Obj)o))
        {
            Fail(r);
            return;
        }
        Obj p = Preset(out k), old = Wear(p, k, SlotOf(data.Grow.Equip[((Obj)o).Str("class_key")][2]), id);
        r.Set("preset_key", k).Set("equipment", p).Set("equipped", o);
        if (old != null)
            r["unequipped"] = old;
    }
    void Unequip(Obj q, Obj r)
    {
        string k;
        Obj p = Preset(out k), old = Wear(p, k, q.Str("position").ToLowerInvariant(), "");
        r.Set("preset_key", k).Set("equipment", p);
        if (old != null)
            r["unequipped"] = old;
    }
    long Score(Obj e)
    {
        string[] f = data.Grow.Equip[e.Str("class_key")];
        long s = long.Parse(f[6]) * 100000 + e.Num("strengthen") * 5000;
        foreach (object v in e.Sub("primary_stat").Values)
            s += (long)(Convert.ToInt64(v) * (1 + StatGrowth(e)));
        foreach (string part in new string[] { "primary_option", "sub_option" })
            foreach (object x in e.Arr(part))
                if (x is Obj)
                    foreach (object v in ((Obj)x).Values)
                        s += Convert.ToInt64(v);
        return s;
    }
    void AutoEquip(Obj q, Obj r)
    {
        string k;
        Obj p = Preset(out k);
        List<object> on = new List<object>(), off = new List<object>();
        foreach (string slot in Slots)
        {
            string best = "";
            long top = -1;
            foreach (KeyValuePair<string, object> x in save.Sub("equip"))
            {
                Obj e = (Obj)x.Value;
                if (Usable(e) && SlotOf(data.Grow.Equip[e.Str("class_key")][2]) == slot && Score(e) > top)
                {
                    top = Score(e);
                    best = x.Key;
                }
            }
            if (best == "" || best == p.Str(slot))
                continue;
            Obj old = Wear(p, k, slot, best);
            if (old != null)
                off.Add(old);
            on.Add(save.Sub("equip").Sub(best));
        }
        r.Set("preset_key", k).Set("preset", p).Set("equipped", on).Set("unequipped", off);
    }
    void Sell(Obj q, Obj r)
    {
        long gain = 0;
        Obj eq = save.Sub("equip");
        string[] f;
        object o;
        foreach (object x in q.Arr("equipments"))
        {
            string id = Convert.ToString(x);
            if (eq.TryGetValue(id, out o) && ((Obj)o).Str("equipped") == "" && !((Obj)o).Bool("lock") &&
                data.Item.TryGetValue(((Obj)o).Str("class_key"), out f))
            {
                gain += long.Parse(f[3]);
                eq.Remove(id);
            }
        }
        foreach (KeyValuePair<string, object> x in q.Sub("stackables"))
        {
            long n = Math.Min(Count(x.Key), Convert.ToInt64(x.Value));
            if (n > 0 && data.Item.TryGetValue(x.Key, out f))
            {
                gain += long.Parse(f[3]) * n;
                Take(x.Key, n);
            }
        }
        save.Sub("asset")[Adena] = Money(Adena) + gain;
        dirty = true;
        r.Set("adena", Money(Adena)).Set("adena_gain", gain);
    }

    // Items the tutorial scripts promise to the player; taken from the "Tutorial_*" constants of the game
    List<KeyValuePair<string, long>> TutorialGift(string key)
    {
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        string h = save.Str("hero");
        switch (key)
        {
        case "MonsterTransmute":
            for (int i = 1; i <= 5; i++)
                g.Add(new KeyValuePair<string, long>("Item_St_010" + i, 5));
            break;
        case "HeroEquipment":
            g.Add(new KeyValuePair<string, long>("Item_Wea_" +
                                                     (h == "CH_H_Lara"     ? "Bow"
                                                      : h == "CH_H_Ashley" ? "Staff"
                                                      : h == "CH_H_Riche"  ? "MagicGun"
                                                                           : "TwoHanded") +
                                                     "_003",
                                                 1));
            break;
        case "Strengthen":
            foreach (string s in new string[] { "Item_Scr_Wea_Normal_1", "Item_Scr_Wea_Normal_2", "Item_Scr_Arm_Normal_2",
                                                "Item_Scr_All_Cursed" })
                g.Add(new KeyValuePair<string, long>(s, 10));
            break;
        case "MakeEquipment":
            string made = "Item_Wea_" +
                          (h == "CH_H_Lara"     ? "Bow"
                           : h == "CH_H_Ashley" ? "Staff"
                           : h == "CH_H_Riche"  ? "MagicGun"
                                                : "TwoHanded") +
                          "_007";
            foreach (string[] f in data.More.Get("mat", made))
                g.Add(new KeyValuePair<string, long>(f[2], long.Parse(f[3])));
            foreach (string[] f in data.More.Get("prod", made))
                g.Add(new KeyValuePair<string, long>(Adena, long.Parse(f[2])));
            break;
        case "HeroTransformation":
            g.Add(new KeyValuePair<string, long>("Item_Scr_001", 1));
            break;
        }
        return g;
    }

    void RegisterGrowth()
    {
        map["summon"] = delegate(Obj q, Obj r)
        {
            EvolvePet(q, r, true);
        };
        map["evolve_pet"] = delegate(Obj q, Obj r)
        {
            EvolvePet(q, r, false);
        };
        map["training_pet"] = TrainPet;
        map["gacha_soul_stone"] = Summon;
        map["refresh_soul_stone_catalog"] = delegate(Obj q, Obj r)
        {
            r.Set("adena_gacha_status", BucketStatus("adena"))
                .Set("dia_gacha_status", BucketStatus("dia"))
                .Set("equipment_gacha_status", BucketStatus("equip"))
                .Set("rare_equipment_gacha_status", BucketStatus("rare"))
                .Set("dia_mileage", 0L);
        };
        map["level_up_hero_skill"] = HeroSkill;
        map["level_up_pet_skill"] = PetSkill;
        map["level_up_hero_skill_all"] = delegate(Obj q, Obj r)
        {
            AllSkills(q, r, false);
        };
        map["level_up_pet_skill_all"] = delegate(Obj q, Obj r)
        {
            AllSkills(q, r, true);
        };
        map["use_exp_potion"] = ExpPotion;
        map["use_ap_potion"] = ApPotion;
        map["equip"] = Equip;
        map["unequip"] = Unequip;
        map["auto_equip"] = AutoEquip;
        map["sell_item"] = Sell;
        map["select_preset"] = delegate(Obj q, Obj r)
        {
            Obj h = save.Sub("heroes").Sub(save.Str("hero"));
            string old = h.Str("equipped_preset_key"), k = q.Str("preset_key");
            if (k == "1" || k == "2" || k == "3")
            {
                h["equipped_preset_key"] = k;
                h.Sub("equipped_preset").Sub(k);
                dirty = true;
            }
            r.Set("old_preset_key", old).Set("preset_key", h.Str("equipped_preset_key"));
        };
        map["equipment_lock"] = delegate(Obj q, Obj r)
        {
            object o;
            if (!save.Sub("equip").TryGetValue(q.Str("item_inst_key"), out o))
            {
                Fail(r);
                return;
            }
            ((Obj)o)["lock"] = q.Bool("item_lock");
            dirty = true;
            r["equipment"] = o;
        };
        map["create_hero"] = delegate(Obj q, Obj r)
        {
            string k = q.Str("class_key");
            string[] f;
            if (!data.Hero.TryGetValue(k, out f) || save.Sub("heroes").ContainsKey(k) || !Pay(f[2], long.Parse(f[3])))
            {
                Fail(r);
                return;
            }
            AddHero(k);
            LearnHero(k);
        };
    }
}
}
