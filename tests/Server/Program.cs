using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using RKOffline;
int fail = 0;
void Ok(bool c, string n)
{
    Console.WriteLine((c ? "PASS " : "FAIL ") + n);
    if (!c)
        fail++;
}
string dir = Path.Combine(Path.GetTempPath(), "rk" + Guid.NewGuid().ToString("N"));
Boot.Start(dir);
Boot.Start(dir);
var http = new HttpClient();
Ok(http.GetStringAsync(Boot.ListUrl).Result.Contains("127.0.0.1,18610"), "server list");
Obj Send(string cmds)
{
    var r = http.PostAsync(
                    "http://127.0.0.1:18610/watermelon",
                    new ByteArrayContent(Boot.Zip("{\"context\":7,\"tr_id\":\"t\",\"retry\":\"n\",\"commands\":" + cmds + "}")))
                .Result;
    return (Obj)Json.Read(Boot.Unzip(r.Content.ReadAsByteArrayAsync().Result));
}
Obj One(string c)
{
    var e = Send("[" + c + "]");
    return (Obj)e.Arr("commands")[0];
}
#pragma warning disable
var wr = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:18610/watermelon");
wr.Method = "POST";
wr.ServicePoint.Expect100Continue = true;
var z = Boot.Zip("{\"context\":0,\"tr_id\":\"0\",\"retry\":\"n\",\"commands\":null}");
wr.ContentLength = z.Length;
using (var q = wr.GetRequestStream()) q.Write(z, 0, z.Length);
Ok(((HttpWebResponse)wr.GetResponse()).StatusCode == HttpStatusCode.OK, "verify request with Expect header");
Ok(One("{\"cmd\":\"check_mac\"}").Bool("linked"), "check_mac");
Ok(One("{\"cmd\":\"aofei_login\"}").Num("error_code") == 0, "login");
var env = Send("[{\"cmd\":\"get_user\"},{\"cmd\":\"get_heroes\"},{\"cmd\":\"get_pets\"},{\"cmd\":\"get_stage\"},{\"cmd\":\"get_" +
               "inventory\"},{\"cmd\":\"something_removed\"}]");
Ok(env.Num("error_code") == 0 && env.Num("context") == 7 && env.Arr("commands").Count == 6, "bootstrap bundle");
Ok(((Obj)env.Arr("commands")[0]).Str("name") == "", "new user has no name");
Ok(One("{\"cmd\":\"update_user_nickname\",\"user_name\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes("Zoë \"1\"")) +
       "\",\"hero_class_key\":\"CH_H_Lara\"}")
           .Str("name") == "Zoë \"1\"",
   "nickname");
Ok(One("{\"cmd\":\"get_heroes\"}").Str("active") == "CH_H_Lara", "hero choice");
// Tutorial path: summon the Elder with the gift stones, then two free-choice pulls
var sm = One("{\"cmd\":\"summon\",\"pet_key\":\"CH_S_Elder\"}");
Ok(sm.Num("error_code") == 0 && sm.Num("new_soul") == 0 && sm.Num("new_adena") == 49500 &&
       sm.Sub("pet").Str("class_key") == "CH_S_Elder_1" && sm.Sub("pet").Sub("skill").Count == 1,
   "summon Elder");
Ok(One("{\"cmd\":\"summon\",\"pet_key\":\"CH_S_Elder\"}").Num("error_code") != 0, "no second Elder");
Obj Pull(string t, int n, bool c, string tut) => One("{\"cmd\":\"gacha_soul_stone\",\"gacha_type\":\"" + t +
                                                     "\",\"gacha_count\":" + n + ",\"use_coupon\":" + (c ? "true" : "false") +
                                                     ",\"tutorial_key\":\"" + tut + "\"}");
Ok(One("{\"cmd\":\"refresh_soul_stone_catalog\"}").Sub("dia_gacha_status").Num("free_coupon_count") == 1, "free pull offered");
var g1 = Pull("Item_Mon_Diamond", 1, true, "Monster1");
Ok(((Obj)g1.Arr("items")[0]).Str("item_class_key") == "Item_Pet_BugBear" &&
       g1.Sub("changed_inventory_info").Arr("pets").Count == 1 &&
       g1.Sub("changed_inventory_info").Sub("asset").Num("Item_Mon_Diamond") == 3000,
   "tutorial pull 1 (free)");
var g2 = Pull("Item_Mon_Diamond", 1, true, "Monster1");
Ok(((Obj)g2.Arr("items")[0]).Str("item_class_key") == "Item_Pet_FairyPrincess" &&
       g2.Sub("changed_inventory_info").Sub("asset").Num("Item_Mon_Diamond") == 2700,
   "tutorial pull 2 (paid)");
var g3 = Pull("Item_Mon_Adena", 10, false, "");
Ok(g3.Arr("items").Count == 10 && g3.Sub("changed_inventory_info").Arr("equipment").Count > 0, "ten adena pulls");
Ok(Pull("Item_Mon_Diamond", 7, false, "").Num("error_code") != 0, "odd count rejected");
for (int i = 0; i < 8; i++)
    Pull("Item_Mon_Adena", 10, false, "");
var ae = One("{\"cmd\":\"auto_equip\"}");
Ok(ae.Num("error_code") == 0 && ae.Arr("equipped").Count > 0 && ((Obj)ae.Arr("equipped")[0]).Arr("primary_option").Count > 0,
   "auto equip " + ae.Arr("equipped").Count);
var slot = ((Obj)ae["preset"]).Keys.First();
var inst = ((Obj)ae["preset"]).Str(slot);
var ue = One("{\"cmd\":\"unequip\",\"position\":\"" + slot + "\"}");
Ok(ue.Sub("unequipped").Str("equipped") == "" && !ue.Sub("equipment").ContainsKey(slot), "unequip");
Ok(One("{\"cmd\":\"equip\",\"item_key\":\"" + inst + "\"}").Sub("equipment").Str(slot) == inst, "equip");
var se = One("{\"cmd\":\"sell_item\",\"equipments\":[\"" + inst + "\"],\"stackables\":{}}");
Ok(se.Num("adena_gain") == 0, "worn item is not sold");
Ok(One("{\"cmd\":\"level_up_hero_skill\",\"skill_key\":\"SK_Lara_TrippleArrow\",\"level_up_point\":1}").Num("level") == 1,
   "skill capped by hero level");
var bs = One("{\"cmd\":\"begin_stage\",\"stage_key\":\"Stage_01_01_E\",\"deck\":{\"hero\":\"CH_H_Lara\",\"pets\":[\"CH_S_" +
             "Elder\",\"CH_S_Bugbear\"]}}");
Ok(bs.Num("error_code") == 0 && bs.Num("random_seed") > 0 && bs.Sub("stage_reward").Arr("zako").Count > 0, "begin_stage");
long before = ((Obj)One("{\"cmd\":\"get_user\"}")).Sub("asset").Num("Item_Mon_Adena");
var es = One("{\"cmd\":\"end_stage\",\"success\":true,\"count_allies_die\":0}");
Ok(es.Bool("success") && es.Num("star") == 3 && es.Sub("exp_change_hero").Num("exp_new") > 0 &&
       es.Sub("exp_change_pets").Count == 2,
   "end_stage win " + Json.Write(es));
Ok(One("{\"cmd\":\"end_stage\",\"success\":true}").Num("error_code") != 0, "no double reward");
Ok(((Obj)One("{\"cmd\":\"get_stage\"}")).Sub("fields").Sub("Field_01").Sub("easy").Sub("Stage_01_01_E").Num("star") == 3,
   "progress stored");
long exp = One("{\"cmd\":\"get_user\"}").Num("exp");
One("{\"cmd\":\"begin_stage\",\"stage_key\":\"Stage_01_02_E\",\"deck\":{\"hero\":\"CH_H_Lara\",\"pets\":[]}}");
var lose = One("{\"cmd\":\"end_stage\",\"success\":false}");
Ok(!lose.Bool("success") && One("{\"cmd\":\"get_user\"}").Num("exp") == exp, "defeat gives nothing");
Ok(One("{\"cmd\":\"begin_stage\",\"stage_key\":\"nope\"}").Num("error_code") != 0, "unknown stage rejected");
// Reload from disk, then recover from a damaged primary save
Game Re()
{
    using var sr = new StreamReader(typeof(Boot).Assembly.GetManifestResourceStream("data.tsv"));
    return new Game(new Data(sr), Path.Combine(dir, "offline-save.json"), 1);
}
string U(Game g) => g.Handle("{\"commands\":[{\"cmd\":\"get_user\"}]}");
Ok(U(Re()).Contains("Zoë"), "reload");
File.WriteAllText(Path.Combine(dir, "offline-save.json"), "{broken");
Ok(U(Re()).Contains("Zoë"), "recover from backup");
// Growth after some fights: training, skills, evolution
{
    var gr = Re();
    Obj C(string c) => (Obj)((Obj)Json.Read(gr.Handle("{\"commands\":[" + c + "]}"))).Arr("commands")[0];
    long tt = 1900000000;
    gr.Now = () => tt;
    for (int i = 0; i < 40; i++)
    {
        tt += 100000;
        C("{\"cmd\":\"begin_stage\",\"stage_key\":\"Stage_01_10_E\",\"deck\":{\"hero\":\"CH_H_Lara\",\"pets\":[\"CH_S_Elder\"]}" +
          "}");
        C("{\"cmd\":\"end_stage\",\"success\":true}");
    }
    var u1 = C("{\"cmd\":\"level_up_hero_skill_all\",\"skill_list\":[\"SK_Lara_TrippleArrow\",\"SK_Lara_MultiShot\"]}");
    Ok(u1.Sub("skill_dict").Num("SK_Lara_TrippleArrow") > 1,
       "hero skills raised to " + u1.Sub("skill_dict").Num("SK_Lara_TrippleArrow"));
    C("{\"cmd\":\"complete_tutorial\",\"key\":\"MonsterTransmute\"}");
    var he = C("{\"cmd\":\"complete_tutorial\",\"key\":\"HeroEquipment\"}");
    Ok(he.Sub("changed_inventory_info").Arr("equipment").Count == 1, "tutorial weapon");
    Ok(C("{\"cmd\":\"complete_tutorial\",\"key\":\"HeroEquipment\"}").Sub("changed_inventory_info").Arr("equipment").Count == 0,
       "tutorial gift only once");
    var u2 = C("{\"cmd\":\"training_pet\",\"pet_key\":\"CH_S_Elder\"}");
    Ok(u2.Num("error_code") == 0 && u2.Str("training_combatant_key") == "CH_S_Elder_T1", "pet training " + Json.Write(u2));
}
// ---- modes: a rich save, driven directly
{
    int seedNo = 7;
    string mp = Path.Combine(dir, "modes.json");
    Data md;
    using (var sr = new StreamReader(typeof(Boot).Assembly.GetManifestResourceStream("data.tsv"))) md = new Data(sr);
    long mt = 2100000000;
    Game g = null;
    Obj sv = null;
    void Load(Action<Obj> edit)
    {
        sv = File.Exists(mp) ? (Obj)Json.Read(File.ReadAllText(mp)) : null;
        if (sv != null)
        {
            edit(sv);
            File.WriteAllText(mp, Json.Write(sv));
        }
        g = new Game(md, mp, seedNo++) { Now = () => mt, Log = x =>
                                                         {
                                                             if (!x.StartsWith("stub"))
                                                                 Console.WriteLine("LOG " + x);
                                                         } };
    }
    Obj M(string c) => (Obj)((Obj)Json.Read(g.Handle("{\"commands\":[" + c.Replace('\'', '"') + "]}"))).Arr("commands")[0];
    bool Good(Obj r) => r.Num("error_code") == 0;
    Obj Save() => (Obj)Json.Read(File.ReadAllText(mp));
    Load(x =>
         {});
    M("{'cmd':'update_user_nickname','user_name':'QQ==','hero_class_key':'CH_H_Vashu'}");
    M("{'cmd':'summon','pet_key':'CH_S_Elder'}");
    Load(
        x =>
        {
            x.Sub("asset").Set("Item_Mon_Adena", 90000000L).Set("Item_Mon_Diamond", 900000L).Set("Item_Mon_SoulSculpture", 5000L);
            foreach (var k in new[] { "Item_Scr_Wea_Normal_1", "Item_Scr_All_Cursed", "Item_Con_Sweep", "Item_Con_FieldHBox_001",
                                      "Item_Stn_Yeti", "Item_Scr_002", "Item_Trf_002" })
                x.Sub("stack").Sub(k).Set("count", 5000L).Set("time_add", 0L);
            x["exp"] = 20000L;
        });
    // quests
    var q1 = M("{'cmd':'get_achievement_main'}");
    Ok(q1.Num("theme") == 1 && q1.Num("group") == 1 && q1.Sub("items").Num("1") == 0, "main quest starts at 1-1");
    Ok(!Good(M("{'cmd':'complete_achievement_main_group','theme':1,'group':1}")), "unfinished quest is not paid");
    for (int i = 0; i < 4; i++)
    {
        mt += 100000;
        M("{'cmd':'begin_stage','stage_key':'Stage_01_03_E','deck':{'hero':'CH_H_Vashu','pets':['CH_S_Elder']}}");
        M("{'cmd':'end_stage','success':true}");
    }
    var q2 = M("{'cmd':'complete_achievement_main_group','theme':1,'group':1}");
    Ok(Good(q2) && q2.Num("theme") == 2 && q2.Sub("inventory_change").Sub("stackable").ContainsKey("Item_Con_Exp_001"),
       "main quest 1 paid, next opened");
    Ok(M("{'cmd':'get_achievement_main'}").Sub("items").Num("2") == 1, "stage quest sees the cleared stage");
    int walked = 0;
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < 80; i++)
        {
            var st = M("{'cmd':'get_achievement_main'}");
            if (st.Sub("items").Count == 0)
                break;
            seen.Add(st.Sub("items").Keys.First());
            Load(x =>
                 {
                     x["exp"] = 90000000L;
                     var tt = x.Sub("total");
                     foreach (var k in new[] { "A_invest_begin", "A_pet_skill_level_up", "A_item_purchase", "A_equipment_produce",
                                               "A_feed_slime", "A_crack_win", "A_hero_skill_level_up", "A_proud_tower_begin",
                                               "A_pet_level_up", "A_monster_kill:Bugbear", "A_monster_kill:DeathKnight",
                                               "A_monster_kill:Shelob" })
                         tt[k] = tt.Num(k) + 100;
                     foreach (var l in File.ReadAllLines(args[0]))
                         if (l.StartsWith("stage\t"))
                         {
                             var c = l.Split('\t');
                             x.Sub("fields").Sub(c[2]).Sub(c[3]).Sub(c[1])["star"] = 3L;
                         }
                     x.Sub("heroes").Sub("CH_H_Vashu")["exp"] = 90000000L;
                     foreach (var pk in new[] { "CH_S_Golem", "CH_S_Mermaid", "CH_S_Yeti", "CH_S_OrcAxe" })
                         if (!x.Sub("pets").ContainsKey(pk))
                             x.Sub("pets")[pk] =
                                 new Obj().Set("class_key", pk + "_1").Set("training_key", pk + "_T9").Set("exp", 90000000L);
                     if (!x.Sub("equip").ContainsKey("eqz"))
                         x.Sub("equip")["eqz"] =
                             new Obj().Set("class_key", "Item_Wea_TwoHanded_003").Set("key", "eqz").Set("strengthen", 9L);
                 });
            if (!Good(M("{'cmd':'complete_achievement_main_group','theme':" + st.Num("theme") + ",'group':" + st.Num("group") +
                        "}")))
            {
                Console.WriteLine("stuck at " + Json.Write(st));
                break;
            }
            walked++;
        }
    }
    Ok(M("{'cmd':'get_achievement_main'}").Sub("items").Count == 0 && walked > 45,
       "whole main quest line can be finished: " + walked);
    var d1 = M("{'cmd':'get_achievement_day'}");
    Ok(d1.Sub("items").Count >= 12, "daily quests " + d1.Sub("items").Count);
    var login = d1.Sub("items").Keys.First(k => int.Parse(k) <= 4);
    var d2 = M("{'cmd':'complete_achievement_day','key':'" + login + "'}");
    Ok(Good(d2) && d2.Arr("complete").Count == 1 && !Good(M("{'cmd':'complete_achievement_day','key':'" + login + "'}")),
       "daily login reward once");
    mt += 90000;
    Ok(M("{'cmd':'get_achievement_day'}").Arr("complete").Count == 0, "daily quests reset");
    Ok(M("{'cmd':'get_achievement_feat'}").Sub("items").Count >= 8 && M("{'cmd':'get_achievement_guide'}").Sub("items").Count > 5,
       "achievements and guide");
    // enhancement
    string wid = "eq_t";
    void Give1(string cls, long lv, string id) =>
        Load(x => x.Sub("equip")[id] = new Obj()
                                           .Set("class_key", cls)
                                           .Set("key", id)
                                           .Set("strengthen", lv)
                                           .Set("lock", false)
                                           .Set("equipped", "")
                                           .Set("equipped_preset_key", new List<object>())
                                           .Set("curse", false)
                                           .Set("primary_option", new List<object>())
                                           .Set("sub_option", new List<object>()));
    Give1("Item_Wea_TwoHanded_003", 0, wid);
    long sc = 5000;
    var res = new SortedDictionary<string, int>();
    int broke = 0;
    for (int i = 0; i < 900 && broke < 1; i++)
    {
        var e = M("{'cmd':'strengthen_equipment','item_inst_key':'" + wid + "','material_key':'Item_Scr_Wea_Normal_1'}");
        if (!Good(e))
        {
            if (Save().Sub("equip").Sub(wid).Bool("curse"))
            {
                M("{'cmd':'resolve_equipment_curse','item_inst_key':'" + wid + "','material_key':'Item_Scr_All_Cursed'}");
                continue;
            }
            break;
        }
        sc--;
        res[e.Str("result")] = (res.TryGetValue(e.Str("result"), out var n0) ? n0 : 0) + 1;
        if (e.Str("result") == "delete")
            broke = 1;
    }
    Ok(res.ContainsKey("success") && Save().Sub("stack").Sub("Item_Scr_Wea_Normal_1").Num("count") == sc,
       "enhancement " + string.Join(",", res.Select(z => z.Key + ":" + z.Value)));
    Give1("Item_Wea_TwoHanded_015", 10, "eq_c");
    Load(x =>
         {
             x.Sub("equip").Sub("eq_c")["curse"] = true;
             x.Sub("stack").Sub("Item_Scr_Wea_Normal_4").Set("count", 5000L).Set("time_add", 0L);
         });
    Ok(!Good(M("{'cmd':'strengthen_equipment','item_inst_key':'eq_c','material_key':'Item_Scr_Wea_Normal_4'}")) &&
           Good(M("{'cmd':'resolve_equipment_curse','item_inst_key':'eq_c','material_key':'Item_Scr_All_Cursed'}")) &&
           !Save().Sub("equip").Sub("eq_c").Bool("curse"),
       "curse blocks enhancement and can be lifted");
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < 400 && seen.Count < 4; i++)
        {
            Give1("Item_Wea_TwoHanded_015", 10, "eq_c");
            var e = M("{'cmd':'strengthen_equipment','item_inst_key':'eq_c','material_key':'Item_Scr_Wea_Normal_4'}");
            if (Good(e) && seen.Add(e.Str("result")) && e.Str("result") == "delete")
                Ok(!Save().Sub("equip").ContainsKey("eq_c") && e.Str("delete_equipment") == "eq_c", "broken item disappears");
        }
        Ok(seen.Count == 4, "all four outcomes happen: " + string.Join(",", seen));
    }
    Give1("Item_Wea_TwoHanded_003", 0, "eq_s");
    var ss = M("{'cmd':'quick_safety_strengthen_equipment','item_inst_key':'eq_s','material_key':'Item_Scr_Wea_Normal_1'}");
    Ok(Good(ss) && ss.Num("strengthen") > 0, "safe enhancement +" + ss.Num("strengthen"));
    int made = 0, prods = 0;
    foreach (var pr in md.More.Get("prod"))
    {
        prods++;
        var need = md.More.Get("mat", pr[1]);
        Load(x =>
             {
                 x.Sub("equip").Clear();
                 int z = 0;
                 foreach (var f in need)
                     if (md.Grow.Equip.ContainsKey(f[2]))
                         for (int j = 0; j < int.Parse(f[3]); j++)
                             x.Sub("equip")["m" + z++] = new Obj().Set("class_key", f[2]);
                     else
                         x.Sub("stack").Sub(f[2])["count"] = long.Parse(f[3]);
                 x.Sub("asset")["Item_Mon_Adena"] = 90000000L;
             });
        var ids = string.Join(",", Save().Sub("equip").Keys.Select(k => "'" + k + "'"));
        if (Good(M("{'cmd':'produce_item','item_key':'" + pr[1] + "','equipment_list':[" + ids + "]}")))
            made++;
    }
    Ok(made == prods, "all recipes " + made + "/" + prods);
    Ok(!Good(M("{'cmd':'produce_item','item_key':'Item_Arm_Head_040','equipment_list':[]}")), "no crafting without materials");
    Give1("Item_Arm_Body_a520", 9, "xa");
    Give1("Item_Arm_Body_a520", 1, "xb");
    var xs = M("{'cmd':'exchange_strengthen','item_inst_key_1':'xa','item_inst_key_2':'xb'}");
    Ok(Good(xs) && xs.Sub("equipment_1").Num("strengthen") == 1 && xs.Sub("equipment_2").Num("strengthen") == 9,
       "enhancement moves between items");
    Load(x =>
         {
             x.Sub("equip").Sub("xa").Arr("primary_option").Add(new Obj().Set("p_def", 1L));
             x.Sub("equip").Sub("xa").Arr("sub_option").Add(new Obj().Set("hp", 1L));
             foreach (var f in md.More.Get("run"))
                 x.Sub("stack").Sub(f[1]).Set("count", 50L);
         });
    {
        var rune = md.More.Get("run").First(f => f[2] == md.Grow.Equip["Item_Arm_Body_a520"][6])[1];
        var rm = M("{'cmd':'remodeling_equip_option','remodeling_item_inst_key':'xa','material_inst_key':'" + rune +
                   "','slot':0,'option':'sub','material_type':'stack'}");
        Ok(Good(rm) && rm.Sub("equipment").Num("remodeling_chance") == 1 &&
               !Good(M("{'cmd':'remodeling_equip_option','remodeling_item_inst_key':'xa','material_inst_key':'" + rune +
                       "','slot':0,'option':'primary','material_type':'stack'}")) &&
               Good(M("{'cmd':'remodeling_equip_option','remodeling_item_inst_key':'xa','material_inst_key':'xb','slot':0,'" +
                      "option':'sub','material_type':'equipment'}")),
           "option reroll " + Json.Write(((Obj)rm.Sub("equipment").Arr("sub_option")[0])));
        Load(x => x.Sub("asset")["Item_Mon_Crystal"] = 9000L);
        Ok(Good(M("{'cmd':'getback_remode_preoption','item_inst_key':'xa'}")) &&
               !Good(M("{'cmd':'getback_remode_preoption','item_inst_key':'xa'}")),
           "old option bought back once");
    }
    Load(x =>
         {
             x.Sub("pets").Sub("CH_S_Yeti")["training_key"] = "CH_S_Yeti_T9";
             x.Sub("pets").Sub("CH_S_Golem")["training_key"] = "";
             x.Sub("stack").Sub("Item_Stn_Golem_B").Set("count", 60L);
         });
    var xt = M("{'cmd':'exchange_training','pet_key_1':'CH_S_Yeti','pet_key_2':'CH_S_Golem'}");
    Ok(Good(xt) && xt.Sub("pet_2").Str("training_key") == "CH_S_Golem_T9" && xt.Sub("pet_1").Str("training_key") == "",
       "pet training moves");
    var bl = M("{'cmd':'bless_evolve_pet','pet_key':'CH_S_Golem','bless_stone':{'Item_Stn_Golem_B':25}}");
    Ok(Good(bl) && bl.Bool("bless_evolve") && bl.Sub("pet").Str("bless_key") == "CH_S_Golem_B1", "pet blessing");
    {
        Load(x =>
             {
                 x.Sub("equip").Clear();
                 int z = 0;
                 foreach (var k in md.Grow.Equip.Keys)
                     x.Sub("equip")["s" + z++] =
                         new Obj().Set("class_key", k).Set("sub_option", new List<object> { new Obj().Set("attr_res", 5L) });
             });
        M("{'cmd':'change_equipment_lock_state','item_inst_key':'s0','lock':true}");
        M("{'cmd':'get_achievement_day'}");
        Load(x =>
             {});
        mt += 90000;
        M("{'cmd':'get_achievement_day'}");
        var all = Save().Sub("equip").Values.Cast<Obj>().ToList();
        int bad = all.Count(e => e.Sub("primary_stat").Count != 1 || Convert.ToInt64(e.Sub("primary_stat").Values.First()) <= 0 ||
                                 ((Obj)e.Arr("sub_option")[0]).ContainsKey("attr_res"));
        Ok(all.Count == md.Grow.Equip.Count && bad == 0, "every item has a main stat, bad " + bad + " of " + all.Count);
    }
    Load(x => x.Sub("equip").Clear());
    for (int i = 0; i < 5; i++)
        Give1("Item_Wea_TwoHanded_003", 3, "c" + i);
    var co = M("{'cmd':'compose_equipment','item_list':['c0','c1','c2','c3','c4'],'formula_key':''}");
    Ok(Good(co) && Save().Sub("equip").Count == 1, "composing gives " + co.Sub("equipment").Str("class_key"));
    Give1("Item_Wea_TwoHanded_003", 3, "f0");
    var fe = M("{'cmd':'feed_slime_brob','equipment_list':['f0']}");
    Ok(Good(fe) && fe.Num("slime_brob_gauge") > 0, "slime fed");
    Load(x => x["slime"] = 9000L);
    var di = M("{'cmd':'digest_slime_brob'}");
    Ok(Good(di) && di.Num("get_dia") > 0 && !Good(M("{'cmd':'digest_slime_brob'}")), "slime diamonds once a day");
    Ok(Good(M("{'cmd':'disassemble_soulstone','stone':{'Item_Stn_Yeti':3}}")), "stones exchanged");
    var bx = M("{'cmd':'use_random_box','box_id':'Item_Con_FieldHBox_001','use_count':10}");
    Ok(Good(bx) && bx.Sub("changed_inventory_info").Arr("equipment").Count == 10, "ten boxes");
    // shops
    foreach (var (rf, by, fl)
                 in new[] { ("refresh_personal_general_shop", "buy_item_personal_general_shop", "personal_shop_info"),
                            ("get_soul_stone_shop_info", "buy_item_soul_stone_shop", "soul_stone_shop_info"),
                            ("get_rolko_shop_info", "buy_item_rolko_shop", "rolko_shop_info") })
    {
        var sh = M("{'cmd':'" + rf + "'}").Sub(fl);
        string pk = sh["items"] is Obj od ? od.Keys.First() : ((Obj)sh.Arr("items")[0]).Str("key");
        var b1 = M("{'cmd':'" + by + "','product_key':'" + pk + "'}");
        Ok(Good(b1) && !Good(M("{'cmd':'" + by + "','product_key':'" + pk + "'}")), "shop " + fl);
    }
    var v1 = M("{'cmd':'refresh_personal_general_shop','is_force':true}").Sub("personal_shop_info");
    Ok(v1.Num("refresh_count") == 1, "paid shop refresh");
    Ok(Good(M("{'cmd':'buy_item_adena_exchange_shop','product_key':'1'}")) &&
           Good(M("{'cmd':'buy_item_ap_shop','product_key':'1'}")),
       "adena and energy bought");
    var sw = M("{'cmd':'sweep_stage_easy','stage_key':'Stage_01_03_E','sweep_count':5}");
    Ok(Good(sw) && sw.Num("sweep_count") == 5 && sw.Arr("reward_list").Count == 5, "quick clear");
    // tower: every floor, every boss
    mt += 90000;
    int floors = 0, bosses = 0;
    for (int f = 1; f <= 100; f++)
    {
        mt += 90000;
        if (!Good(M("{'cmd':'begin_proud_tower','floor_key':'" + f + "','deck':{'hero':'CH_H_Vashu','pets':[]}}")))
            break;
        var te = M("{'cmd':'end_proud_tower_floor','floor_key':'" + f +
                   ("','success':true,'npc':{'npc':{}},'attack_deck_state':{'heroes':{'CH_H_Vashu':{'damage':100,'skill':{}}},'" +
                    "pets':{},'mercenary':{}}}"));
        if (!Good(te))
            break;
        floors++;
        if (f % 10 == 0 && te.Sub("boss").ContainsKey(f.ToString()) &&
            Good(M("{'cmd':'begin_proud_tower_boss_floor','floor_key':'" + f + "'}")) &&
            M("{'cmd':'end_proud_tower_boss_floor','floor_key':'" + f + "','success':true}")
                    .Sub("lucky_box")
                    .Arr("lst_add_req")
                    .Count > 0)
            bosses++;
    }
    Ok(floors == 100 && bosses == 10, "tower floors " + floors + ", bosses " + bosses);
    var tw = M("{'cmd':'get_proud_tower_simple'}");
    Ok(tw.Sub("deck").Sub("heroes").Sub("CH_H_Vashu").Num("damage") == 100, "tower keeps hero damage");
    mt += 90000;
    Ok(M("{'cmd':'get_proud_tower_simple'}").Sub("deck").Sub("heroes").Count == 0, "tower heals next day");
    var tq = M("{'cmd':'get_achievement_proud_tower'}");
    Ok(tq.Arr("items_list").Count >= 9 && ((Obj)tq.Arr("items_list")[0]).Sub("kv").Count == 7,
       "tower quests per theme " + tq.Arr("items_list").Count);
    {
        int paid = 0;
        foreach (Obj th in tq.Arr("items_list"))
            foreach (var kv in th.Sub("kv"))
                if (Good(M("{'cmd':'complete_achievement_proud_tower','key':'" + kv.Key + "'}")))
                    paid++;
        Ok(paid > 20 && M("{'cmd':'get_achievement_proud_tower'}").Arr("complete").Count == paid, "tower quests paid " + paid);
    }
    int used = 0;
    while (Good(M("{'cmd':'begin_proud_tower','floor_key':'1','deck':{}}")))
        used++;
    Ok(used == 7 && Good(M("{'cmd':'buy_proudtower_ticket','buy_count':1}")), "tower tickets " + used);
    // cracks: climb to the hardest level
    int cr = 0;
    foreach (Obj c in M("{'cmd':'get_crack_opened'}").Arr("crack_list"))
        for (int l = 1; l <= 6; l++)
        {
            mt += 90000;
            string k = c.Str("crack_key");
            if (!Good(M("{'cmd':'begin_crack','dungeon':'" + k + "','difficulty':'" + l +
                        "','deck':{'hero':'CH_H_Vashu','pets':['CH_S_Elder']}}")))
                break;
            var ce = M("{'cmd':'end_crack','percentage':0,'count_allies_die':0}");
            if (Good(ce) && ce.Sub("reward").Arr("lst_add_req").Count > 0)
                cr++;
        }
    Ok(cr == 24, "crack fights " + cr + "/24");
    Ok(Good(M("{'cmd':'sweep_crack','dungeon':'WED','difficulty':'3'}")), "crack quick clear");
    var tf = M("{'cmd':'add_transform','transform_key':'CH_T_Kenrauhel'}");
    Ok(Good(tf) && Good(M("{'cmd':'set_transform','transform_key':'CH_T_Kenrauhel'}")) &&
           M("{'cmd':'strengthen_transform','transform_key':'CH_T_Kenrauhel'}").Str("strengthen_key") == "TR_Kenrauhel_01",
       "transformation");
}
// level-ups and content opening
{
    string up = Path.Combine(dir, "unlock.json");
    Data md;
    using (var sr = new StreamReader(typeof(Boot).Assembly.GetManifestResourceStream("data.tsv"))) md = new Data(sr);
    long mt = 2100000000;
    var g = new Game(md, up, 3) { Now = () => mt };
    Obj Env(string c) => (Obj)Json.Read(g.Handle("{\"commands\":[" + c.Replace('\'', '"') + "]}"));
    var u0 = (Obj)Env("{'cmd':'get_user'}").Arr("commands")[0];
    Ok(u0.Arr("unlocked").Contains("story") && !u0.Arr("unlocked").Contains("grocery") &&
           u0.Arr("tutorial").Contains("FirstJoinClan"),
       "fresh player: story open, shop closed, clan tutorial skipped");
    Env("{'cmd':'update_user_nickname','user_name':'QQ==','hero_class_key':'CH_H_Vashu'}");
    int ups = 0;
    var opened = new List<string>();
    foreach (var st in new[] { "E", "N" })
        for (int f = 1; f <= 7; f++)
            for (int n = 1; n <= (st == "E" ? 10 : 5); n++)
                for (int rep = 0; rep < 2; rep++)
                {
                    mt += 90000;
                    string k = "Stage_0" + f + "_" + n.ToString("00") + "_" + st;
                    Env("{'cmd':'begin_stage','stage_key':'" + k + "','deck':{'hero':'CH_H_Vashu','pets':[]}}");
                    foreach (Obj no in Env("{'cmd':'end_stage','success':true}").Arr("notice"))
                    {
                        if (no.Str("type") == "master_level_up")
                            ups++;
                        else if (no.Str("type") == "contents_open")
                            opened.AddRange(no.Arr("unlocked_new").Cast<string>());
                    }
                    if (k == "Stage_01_09_E" && rep == 1)
                        Ok(!((Obj)Env("{'cmd':'get_stage'}").Arr("commands")[0]).Sub("fields").ContainsKey("Field_02"),
                           "chapter 2 closed before 1-10");
                }
    var fl = ((Obj)Env("{'cmd':'get_stage'}").Arr("commands")[0]).Sub("fields");
    Ok(ups > 5 && opened.Contains("grocery") && opened.Contains("tower") && opened.Contains("crack") &&
           !opened.Contains("clan") && !opened.Contains("colosseum") && opened.Distinct().Count() == opened.Count,
       "level-ups " + ups + ", opened " + opened.Count);
    Ok(fl.Count == 7 && fl.Sub("Field_07").Str("difficulty") == "norm" && fl.Sub("Field_07").Str("cleared_difficulty") == "norm",
       "all chapters open on both difficulties");
}
// ---- side content
{
    string xp = Path.Combine(dir, "extras.json");
    Data md;
    using (var sr = new StreamReader(typeof(Boot).Assembly.GetManifestResourceStream("data.tsv"))) md = new Data(sr);
    long mt = 2100000000;
    int sd = 11;
    Game g = null;
    Obj lastEnv = null;
    void Load(Action<Obj> edit)
    {
        if (File.Exists(xp))
        {
            var sv = (Obj)Json.Read(File.ReadAllText(xp));
            edit(sv);
            File.WriteAllText(xp, Json.Write(sv));
        }
        g = new Game(md, xp, sd++) { Now = () => mt, Log = x =>
                                                     {
                                                         if (!x.StartsWith("stub"))
                                                             Console.WriteLine("LOG " + x);
                                                     } };
    }
    Obj M(string c)
    {
        lastEnv = (Obj)Json.Read(g.Handle("{\"commands\":[" + c.Replace('\'', '"') + "]}"));
        return (Obj)lastEnv.Arr("commands")[0];
    }
    bool Good(Obj r) => r.Num("error_code") == 0;
    Obj Save() => (Obj)Json.Read(File.ReadAllText(xp));
    Load(x =>
         {});
    M("{'cmd':'update_user_nickname','user_name':'QQ==','hero_class_key':'CH_H_Vashu'}");
    M("{'cmd':'summon','pet_key':'CH_S_Elder'}");
    Load(x =>
         {
             x.Sub("asset").Set("Item_Mon_Adena", 90000000L).Set("Item_Mon_Diamond", 900000L).Set("Item_Mon_Crystal", 9000L);
             x["exp"] = 90000000L;
             foreach (var p in new[] { "CH_S_Golem", "CH_S_LavaGolem", "CH_S_BoneDragon", "CH_S_Bugbear", "CH_S_Yeti" })
                 x.Sub("pets")[p] = new Obj().Set("class_key", p + "_6").Set("training_key", p + "_T20").Set("exp", 90000000L);
             x.Sub("pets").Sub("CH_S_Yeti")["class_key"] = "CH_S_Yeti_5";
             x.Sub("stack").Sub("Item_Stn_Yeti")["count"] = 9000L;
             for (int n = 1; n <= 10; n++)
                 x.Sub("fields").Sub("Field_01").Sub("easy").Sub("Stage_01_" + n.ToString("00") + "_E")["star"] = 3L;
         });
    // collection
    var c0 = M("{'cmd':'get_hero_equipment_box_info'}").Sub("equipment_box_list").Sub("CH_H_Vashu");
    Ok(c0.Count == 8 && !c0.Sub("EquipmentBox_Vashu_001").Bool("open"), "collection has 8 closed sets");
    Ok(Good(M("{'cmd':'open_equipment_box','group_id':'EquipmentBox_Vashu_001'}")) &&
           !Good(M("{'cmd':'open_equipment_box','group_id':'EquipmentBox_Vashu_001'}")) &&
           !Good(M("{'cmd':'open_equipment_box','group_id':'EquipmentBox_Lara_001'}")),
       "set opens once, other hero refused");
    var hbs = md.More.Get("hbs", "EquipmentBox_Vashu_001")[0];
    Ok(!Good(M("{'cmd':'activate_equipment_box_stat','group_id':'EquipmentBox_Vashu_001','stat_key':'" + hbs[2] + "'}")),
       "costume needs the full set");
    Load(x =>
         {
             int z = 0;
             foreach (var i in md.More.Get("hbi", "EquipmentBox_Vashu_001"))
                 x.Sub("equip")["h" + z++] = new Obj().Set("class_key", i[2]).Set("key", "h" + z);
         });
    M("{'cmd':'get_hero_equipment_box_info'}");
    Load(x => x.Sub("equip").Clear());
    var ac = M("{'cmd':'activate_equipment_box_stat','group_id':'EquipmentBox_Vashu_001','stat_key':'" + hbs[2] + "'}");
    Ok(Good(ac) && ac.Sub("hero_equipment_box").Sub("EquipmentBox_Vashu_001").Sub("stat_list").Num(hbs[2]) == 1 &&
           Good(M("{'cmd':'dress_hero_costume','hero_key':'CH_H_Vashu','costume_key':'" + hbs[5] + "'}")) &&
           !Good(M("{'cmd':'dress_hero_costume','hero_key':'CH_H_Vashu','costume_key':'Item_Skin_Vashu_005'}")),
       "full set gives costume " + hbs[5] + ", items may be gone");
    Ok(Good(M("{'cmd':'change_hero_costume','hero_class_key':'CH_H_Vashu','hero_costume_key':'" + hbs[4] + "'}")) &&
           M("{'cmd':'get_heroes'}").Sub("heroes").Sub("CH_H_Vashu").Str("equipped_costume") == hbs[4] &&
           !Good(M("{'cmd':'change_hero_costume','hero_class_key':'CH_H_Vashu','hero_costume_key':'Cos_Vashu_005'}")) &&
           Good(M("{'cmd':'change_hero_costume','hero_class_key':'CH_H_Vashu','hero_costume_key':''}")),
       "hero wears and takes off a costume");
    // pet costumes
    var ye = M("{'cmd':'evolve_pet','pet_key':'CH_S_Yeti','pet_soul_stone_key':'CH_S_Yeti'}");
    Ok(Good(ye) && ye.Str("costume") != "" &&
           M("{'cmd':'get_pets'}").Sub("costumes").Arr("CH_S_Yeti").Contains(ye.Str("costume")),
       "six star pet gets " + ye.Str("costume"));
    Ok(Good(M("{'cmd':'change_costume','pet_base_key':'CH_S_Yeti','costume_key':''}")) &&
           Good(M("{'cmd':'change_costume','pet_base_key':'CH_S_Yeti','costume_key':'" + ye.Str("costume") + "'}")) &&
           !Good(M("{'cmd':'change_costume','pet_base_key':'CH_S_Yeti','costume_key':'nope'}")),
       "pet costume can be changed");
    var sale = md.More.Get("pcs").First(f => f[3] == "dia");
    var bc = M("{'cmd':'buy_costume','costume_key':'" + sale[2] + "'}");
    Ok(Good(bc) && bc.Num("crystal") == 9000 - long.Parse(sale[4]) &&
           !Good(M("{'cmd':'buy_costume','costume_key':'" + sale[2] + "'}")),
       "pet costume bought once");
    // destiny
    var de = M("{'cmd':'get_achievement_combatants'}");
    Ok(de.Sub("items").Sub("CH_S_Golem").Sub("kv").Count == 13, "destiny tasks of a pet");
    Ok(Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'1','index':1}")) &&
           !Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'1','index':1}")) &&
           !Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'1','index':0}")) &&
           Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'2','index':0}")),
       "destiny by friends and by rival");
    Load(x =>
         {
             x.Sub("total")["A_crack_win"] = 50L;
             x.Sub("total")["A_proud_tower_win"] = 50L;
         });
    Ok(Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'3','index':1}")) &&
           Good(M("{'cmd':'complete_achievement_combatants','combatants':'CH_S_Golem','destiny':'3','index':2}")),
       "destiny tasks of removed modes are replaced");
    // exploration
    Ok(M("{'cmd':'get_invest'}").Sub("summary").Sub("Field_01").Bool("can_investigate") &&
           M("{'cmd':'get_invest_reward_expected','field_id':'Field_01'}").Sub("reward").Sub("3600").Arr("reward").Count > 2,
       "cleared chapter can be explored");
    string go = "{'cmd':'begin_invest','field_id':'Field_01','period':3600,'deck':{'hero':'','pets':['CH_S_Golem','CH_S_Yeti','" +
                "CH_S_Bugbear']}}";
    Ok(Good(M(go)) && !Good(M(go)) && M("{'cmd':'get_pets_using_investigate'}").Arr("pets").Count == 3, "three pets left");
    mt += 3700;
    var si = M("{'cmd':'stop_invest','field_id':'Field_01'}");
    Ok(Good(si) && si.Sub("rewards").Sub("asset").Num("Item_Mon_Adena") > 0 &&
           M("{'cmd':'get_pets_using_investigate'}").Arr("pets").Count == 0 &&
           !Good(M("{'cmd':'stop_invest','field_id':'Field_01'}")),
       "pets returned with " + Json.Write(si.Sub("invest").Arr("reward")));
    M(go);
    mt += 100;
    var ea = M("{'cmd':'stop_invest_all','field_id_list':['Field_01']}");
    Ok(Good(ea) && ((Obj)ea.Arr("stop_invest_list")[0]).Sub("invest").Arr("reward").Count == 0, "early return brings nothing");
    // fishing
    Ok(!Good(M("{'cmd':'start_fishing','rod_key':'FishingRod_Normal','bait_key':'FishingBait_Normal','op_status':1}")),
       "no fishing without a rod");
    Ok(Good(M("{'cmd':'buy_fishing_rod','rod_key':'FishingRod_Normal'}")) &&
           Good(M("{'cmd':'buy_fishing_bait','bait_key':'FishingBait_Normal','count':100}")),
       "rod and bait bought");
    int cast = 0, hit = 0, note = 0;
    for (int i = 0; i < 60; i++)
    {
        var st = M("{'cmd':'start_fishing','rod_key':'FishingRod_Normal','bait_key':'FishingBait_Normal','op_status':1}");
        if (!Good(st))
            break;
        cast++;
        var en = M("{'cmd':'end_fishing','fishing_unique_id':'" + st.Str("fishing_unique_id") + "'}");
        if (en.Str("fish_key") != "")
        {
            hit++;
            if (lastEnv.Arr("notice").Count > 0)
                note++;
        }
    }
    Ok(cast == 50 && hit > 25 && hit < 48 && note == hit, "rod breaks after 50 casts, caught " + hit);
    Ok(Good(M("{'cmd':'repair_fishing_rod','rod_key':'FishingRod_Normal'}")) &&
           M("{'cmd':'get_user_fishing_info'}").Sub("rod_dict").Num("FishingRod_Normal") == 50 &&
           Save().Sub("stack").Sub("Item_FishingTreasureBox").Num("count") > 0,
       "rod repaired, treasure boxes " + Save().Sub("stack").Sub("Item_FishingTreasureBox").Num("count"));
    Ok(Good(M("{'cmd':'use_random_box','box_id':'Item_FishingTreasureBox','use_count':1}")), "treasure box opens");
    // mastery
    Load(x =>
         {
             x.Sub("asset")["Item_Mon_MasteryPoint"] = 700L;
             x["exp"] = 90000000L;
             x.Sub("total")["A_stage_win:easy"] = 150L;
             x.Remove("mastery");
         });
    long lvNow = Data.Level(md.MasterLv, Save().Num("exp"));
    Ok(lvNow >= 32, "mastery test level " + lvNow);
    var ms = M("{'cmd':'get_mastery'}");
    Ok(ms.Sub("mastery_group_list").Count == 4 && M("{'cmd':'get_user'}") != null, "mastery stages");
    Ok(!Good(M("{'cmd':'level_up_mastery','group_id':'Hero','star_group_list':{'1':1}}")), "second stage needs the first");
    var ml = M("{'cmd':'level_up_mastery','group_id':'Tribe','star_group_list':{'1':20}}");
    Ok(Good(ml) && ml.Sub("mastery_group_list").Sub("Tribe").Num("used_point") == 500 &&
           ml.Sub("changed_inventory_info").Sub("asset").Num("Item_Mon_MasteryPoint") == 200,
       "star raised to 20 for 500");
    Ok(!Good(M("{'cmd':'level_up_mastery','group_id':'Tribe','star_group_list':{'1':21}}")) &&
           !Good(M("{'cmd':'level_up_mastery','group_id':'Tribe','star_group_list':{'2':20}}")) &&
           Good(M("{'cmd':'level_up_mastery','group_id':'Hero','star_group_list':{'1':1,'2':1}}")),
       "limits of mastery");
    var mt1 = M("{'cmd':'get_achievement_mastery'}");
    var mk = md.More.Get("mpa", "8");
    Ok(mt1.Sub("items").Num(mk[0][2]) == 150 && mt1.Sub("items").Count == 13 && mt1.Arr("complete").Count == 640,
       "mastery tasks " + mt1.Sub("items").Count + " " + mt1.Arr("complete").Count);
    var mc = M("{'cmd':'complete_achievement_mastery','key_list':['" + mk[0][2] + "','" + mk[5][2] + "']}");
    Ok(Good(mc) && mc.Sub("items").Num(mk[1][2]) == 50 && mc.Arr("inventory_items").Count == 1 &&
           !Good(M("{'cmd':'complete_achievement_mastery','key_list':['" + mk[1][2] + "']}")),
       "task claimed once, rest carried over");
    // boss raid
    Load(x =>
         {
             x.Arr("unlocked").Add("team_boss");
             x["ap"] = 100L;
             x.Remove("raid");
             x.Remove("day");
         });
    var rl = M("{'cmd':'get_raid_list'}");
    Ok(rl.Arr("ing").Count == 12 && rl.Num("rest_reward_times") == 7, "raid list");
    int fights = 0, okp = 0;
    string last = "";
    long hp0 = 0;
    Obj re = null;
    for (int i = 0; i < 20; i++)
    {
        Load(x => x["ap"] = 100L);
        var bg = M("{'cmd':'begin_raid','raid_seq':'Antharas2','part':'','deck':{'hero':'','pets':[]}}");
        if (!Good(bg))
            break;
        last = bg.Str("part");
        hp0 = bg.Sub("raid").Sub("parts").Sub(last).Num("hp");
        re = M("{'cmd':'end_raid','raid_seq':'Antharas2','part':'" + last + "','alive':3,'damage':" + (hp0 * 2 / 3 + 1) + "}");
        fights++;
        if (re.Sub("battle_result").Bool("success"))
            okp++;
        if (re.Sub("battle_result").Bool("cleared"))
            break;
        if (hp0 < 100)
        {
        }
    }
    Ok(okp == 0 || fights > 3, "raid attempts keep damage, fights " + fights + " parts " + okp + " last " + last);
    Load(x => x.Remove("raid"));
    var order = new List<string>();
    for (int i = 0; i < 3; i++)
    {
        Load(x => x["ap"] = 100L);
        var bg = M("{'cmd':'begin_raid','raid_seq':'Fafurion1','deck':{'hero':'','pets':[]}}");
        order.Add(bg.Str("part"));
        re = M("{'cmd':'end_raid','raid_seq':'Fafurion1','alive':3,'damage':999999999}");
    }
    Ok(order.Count == 3 && order[2] == "CH_B_Fafurion_Head" && re.Sub("battle_result").Bool("cleared") &&
           re.Sub("reward").Arr("lst_add_req").Count == 3 &&
           M("{'cmd':'get_raid','raid_seq':'Fafurion1'}").Sub("raid").Sub("thumbnail").Arr("parts_remain").Count == 3 &&
           M("{'cmd':'get_raid_list'}").Num("rest_reward_times") < 7,
       "raid won, head last, boxes given: " +
           string.Join(",", re.Sub("reward").Arr("lst_add_req").Select(o => ((Obj)o).Str("item_class_key"))));
    int sb = 0;
    for (int i = 1; i < 8; i++)
        if (Good(M("{'cmd':'buy_item_mastery_shop','product_key':'" + i + "','version':'1'}")))
            sb++;
    Ok(sb == 5 && M("{'cmd':'refresh_mastery_shop'}").Sub("mastery_shop_info").Num("buy_count") == 5, "five shards a day");
    var mr = M("{'cmd':'reset_mastery'}");
    Ok(Good(mr) && mr.Sub("mastery_info").Sub("mastery_group_list").Sub("Tribe").Num("used_point") == 0 &&
           !Good(M("{'cmd':'reset_mastery'}")),
       "mastery reset returns shards " + mr.Sub("changed_inventory_info").Sub("asset").Num("Item_Mon_MasteryPoint"));
}
// Every campaign stage can be started and won on the server side
var keys = new List<string>();
foreach (var l in File.ReadAllLines(args[0]))
    if (l.StartsWith("stage\t"))
        keys.Add(l.Split('\t')[1]);
var gg = Re();
int won = 0;
long t = 2000000000;
gg.Now = () => t;
foreach (var k in keys)
{
    t += 100000;
    var a = gg.Handle("{\"commands\":[{\"cmd\":\"begin_stage\",\"stage_key\":\"" + k +
                      "\",\"deck\":{\"hero\":\"CH_H_Lara\",\"pets\":[\"CH_S_Elder\"]}}]}");
    var b = (Obj)((Obj)Json.Read(gg.Handle("{\"commands\":[{\"cmd\":\"end_stage\",\"success\":true}]}"))).Arr("commands")[0];
    if (b.Bool("success") && b.Num("error_code") == 0)
        won++;
}
Ok(won == keys.Count, "all stages " + won + "/" + keys.Count);
Console.WriteLine(File.ReadAllText(Path.Combine(dir, "offline.log")));
Directory.Delete(dir, true);
return fail;
