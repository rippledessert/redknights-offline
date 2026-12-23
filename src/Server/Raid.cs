using System;
using System.Collections.Generic;

namespace RKOffline
{
// Boss raid for one player. The original raid was shared by a clan: every part of the boss had its own health that many
// players wore down together. Here the same boss, parts and rules are used, the health is cut down and kept between attempts.
public sealed partial class Game
{
    static readonly int[] RaidLevel = {
        0, 20, 28, 35, 42, 47, 50
    }; // six difficulties; the original went up to level 60, above the cap of this version
    const long RaidAp = 12, RaidRewards = 7;
    public double RaidHealth = 0.05; // share of the original health of a part

    static int RaidRank(string seq)
    {
        int d;
        return seq.Length > 1 && int.TryParse(seq.Substring(seq.Length - 1), out d) && d >= 1 && d <= 6 ? d : 0;
    }
    static string RaidBoss(string seq) { return seq.Length > 1 ? seq.Substring(0, seq.Length - 1) : ""; }
    List<string[]> RaidParts(string seq)
    {
        return RaidRank(seq) == 0 ? new List<string[]>() : data.More.Get("rbp", RaidBoss(seq));
    }
    long RaidMax(string part, int rank)
    {
        foreach (string[] f in data.More.Get("rbt", part))
            if (f[2] == RaidLevel[rank].ToString())
                return Math.Max(1, (long)(long.Parse(f[3]) * RaidHealth));
        return 0;
    }
    // The head comes last: it can be attacked only when the other parts are destroyed
    public string RaidPart(string seq)
    {
        foreach (string[] p in RaidParts(seq))
            if (RaidHp(seq, p[2]) > 0)
                return p[2];
        return "";
    }
    long RaidHp(string seq, string part)
    {
        Obj h = save.Sub("raid").Sub(seq).Sub("hp");
        long m = RaidMax(part, RaidRank(seq));
        return h.ContainsKey(part) ? Math.Min(m, h.Num(part)) : m;
    }
    long RaidLeft() { return Math.Max(0, RaidRewards - Day().Num("raids")); }
    Obj RaidView(string seq)
    {
        Obj parts = new Obj();
        List<object> alive = new List<object>();
        long hp = 0, max = 0;
        int rank = RaidRank(seq);
        foreach (string[] p in RaidParts(seq))
        {
            long h = RaidHp(seq, p[2]), m = RaidMax(p[2], rank);
            hp += h;
            max += m;
            if (h > 0)
                alive.Add(p[2]);
            parts[p[2]] = new Obj()
                              .Set("hp", h)
                              .Set("hp_max", m)
                              .Set("released", true)
                              .Set("time_start", 0L)
                              .Set("time_end", 0L)
                              .Set("user_id", "")
                              .Set("server_user_id", "")
                              .Set("user_nick", "");
        }
        Obj t = new Obj()
                    .Set("finder_server_user_id", Uid)
                    .Set("finder_nick", save.Str("name"))
                    .Set("time_start", Now())
                    .Set("time_end", Now() + 86400L)
                    .Set("time_close", Now() + 86400L)
                    .Set("hp", hp)
                    .Set("hp_max", max)
                    .Set("level", (long)RaidLevel[rank])
                    .Set("status", 0L)
                    .Set("raid_id", seq)
                    .Set("raid_seq", seq)
                    .Set("raid_boss_key", RaidBoss(seq))
                    .Set("parts_remain", alive)
                    .Set("destroy_parts_order", new List<object>(save.Sub("raid").Sub(seq).Arr("order")));
        return new Obj().Set("contribution", new Obj()).Set("thumbnail", t).Set("parts", parts);
    }
    public bool Unlocked(string key) { return save.Arr("unlocked").Contains(key); }
    void RaidList(Obj q, Obj r)
    {
        List<object> l = new List<object>();
        foreach (string b in new string[] { "Antharas", "Fafurion" })
            for (int i = 1; i <= 6; i++)
                l.Add(RaidView(b + i)["thumbnail"]);
        r.Set("raid_id", "offline")
            .Set("unread", new List<object>())
            .Set("done", new List<object>())
            .Set("ing", l)
            .Set("raid_start", 0L)
            .Set("raid_end", Now() + 86400L)
            .Set("find_season_boss_level", 1L)
            .Set("init_inheritance_boss_level_flag", false)
            .Set("rest_reward_times", RaidLeft());
    }
    void RaidBegin(Obj q, Obj r)
    {
        string seq = q.Str("raid_seq"), part = RaidPart(seq);
        if (part == "" || !save.Arr("unlocked").Contains("team_boss"))
        {
            Fail(r);
            return;
        }
        RefreshAp();
        if (save.Num("ap") < RaidAp)
        {
            r["error_code"] = 10011L;
            return;
        }
        save["raid_fight"] = new Obj().Set("seq", seq).Set("part", part).Set("deck", q.Sub("deck")).Set("time", Now());
        dirty = true;
        PutAp(r);
        r.Set("random_seed", (long)rnd.Next(1, int.MaxValue))
            .Set("raid", RaidView(seq))
            .Set("raid_id", seq)
            .Set("raid_seq", seq)
            .Set("deck", q.Sub("deck"))
            .Set("part", part);
    }
    void RaidEnd(Obj q, Obj r)
    {
        object o;
        Obj f = save.TryGetValue("raid_fight", out o) ? o as Obj : null;
        if (f == null)
        {
            Fail(r);
            return;
        }
        save.Remove("raid_fight");
        dirty = true;
        string seq = f.Str("seq"), part = f.Str("part");
        int rank = RaidRank(seq), lv = RaidLevel[rank];
        long max = RaidMax(part, rank), was = RaidHp(seq, part), dmg = Math.Max(0, Math.Min(was, q.Num("damage")));
        Obj raid = save.Sub("raid").Sub(seq);
        raid.Sub("hp")[part] = was - dmg;
        bool broken = was - dmg <= 0, dead = false;
        if (broken)
        {
            raid.Arr("order").Add(part);
            dead = RaidPart(seq) == "";
        }
        RefreshAp();
        save["ap"] = Math.Max(0, save.Num("ap") - RaidAp);
        long cap = data.MasterLv[data.MasterLv.Count - 1][1];
        save["exp"] = Math.Max(save.Num("exp"), Math.Min(cap, save.Num("exp") + RaidAp));
        Bump("A_ap_use", RaidAp);
        // Adena follows the constants of the original (base, level and damage share); boxes: a common one for a part, a high one
        // for the head
        double share = max == 0 ? 0 : 100.0 * dmg / max;
        Dictionary<string, long> c = data.Grow.Const;
        List<KeyValuePair<string, long>> g = new List<KeyValuePair<string, long>>();
        g.Add(new KeyValuePair<string, long>(Adena, c["PvERaid_AdenaReward_Base"] + c["PvERaid_AdenaReward_LevelModifier"] * lv +
                                                        (long)(c["PvERaid_AdenaReward_DamageModifier"] * share)));
        if (broken && RaidLeft() > 0)
        {
            Obj d = Day();
            d["raids"] = d.Num("raids") + 1;
            g.Add(new KeyValuePair<string, long>(RaidBox(seq, "COMMON"), 1));
            if (dead)
                g.Add(new KeyValuePair<string, long>(RaidBox(seq, "HIGH"), 1));
        }
        if (broken)
            Bump("A_raid_part", 1);
        if (dead)
        {
            Bump("A_raid_succeed", 1);
            save.Sub("raid").Remove(seq);
            Obj k = save.Sub("raid_kills");
            k[seq] = k.Num(seq) + 1;
        }
        r.Set("battle_result", new Obj()
                                   .Set("contribution", dmg)
                                   .Set("contribution_gain", dmg)
                                   .Set("contribution_rank", 1L)
                                   .Set("cleared", dead)
                                   .Set("damage", dmg)
                                   .Set("damage_rate", share)
                                   .Set("invite", false)
                                   .Set("period", Math.Max(1, Now() - f.Num("time")))
                                   .Set("success", broken))
            .Set("raid_id", seq)
            .Set("raid_seq", seq)
            .Set("data_key", "")
            .Set("reward", Give(g))
            .Set("master_exp", save.Num("exp"));
    }
    string RaidBox(string seq, string kind)
    {
        string best = "";
        int at = 0, lv = RaidLevel[RaidRank(seq)];
        foreach (string[] b in data.More.Get("rbx", RaidBoss(seq)))
            if (b[2] == kind && int.Parse(b[3]) <= lv && int.Parse(b[3]) > at)
            {
                at = int.Parse(b[3]);
                best = b[4];
            }
        return best;
    }
    void RegisterRaid()
    {
        map["get_raid_list"] = RaidList;
        map["begin_raid"] = RaidBegin;
        map["end_raid"] = RaidEnd;
        map["get_raid"] = delegate(Obj q, Obj r)
        {
            string s = q.Str("raid_seq");
            if (RaidRank(s) == 0)
                Fail(r);
            else
                r.Set("raid_id", s).Set("raid_seq", s).Set("raid", RaidView(s));
        };
    }
}
}
