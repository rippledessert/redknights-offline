"""Turns the game's master data into the compact table that is built into the offline server (work/data.tsv).

Every line is "kind<TAB>field<TAB>field...". The kinds are read in src/Server (Data, Growth, More); the table contains data of the
game and therefore is generated from your own client and never stored in the repository.
"""

from .common import TABLES, UPDATER, say


def load():
    """Master data: one MonoBehaviour per table with a serialized dictionary called Map."""
    import UnityPy

    out = {}
    for o in UnityPy.load(str(UPDATER / "AssetBundles/Android/masterdata.bundle")).objects:
        if o.type.name == "MonoBehaviour":
            t = o.read_typetree()
            if "Map" in t:
                out[t["m_Name"]] = dict(zip(t["Map"]["keys"], t["Map"]["values"]))
    return out


def build():
    tables = load()
    lines = rows(tables.__getitem__)
    TABLES.write_text("\n".join(lines), encoding="utf-8", newline="\n")
    say(len(tables), "tables,", len(lines), "rows")


def rows(T):
    L = []

    def row(*a):
        L.append("\t".join(str(x) for x in a))

    for v in T("stage").values():
        row("stage", v["sKey"], v["sFieldKey"], v["sDifficulty"], v["nNo"], v["nExp"])
    for v in T("stagereward").values():
        row("reward", v["sStageKey"], v["sItemKey"], v["bOnly"])
    for v in T("stagefirstclearreward").values():
        row("first", v["sStageKey"], v["sItemKey"], v["nValue"])
    for v in T("stagestarrewards").values():
        row("star", v["sFieldKey"], v["sDifficulty"], v["sStarSectionKey"], v["sItemKey"], v["nValue"])
    for n, k in (("herolevel", "hlv"), ("petlevel", "plv"), ("masterlevel", "mlv")):
        for v in sorted(T(n).values(), key=lambda v: v["nLevel"]):
            row(k, v["nLevel"], v["nExp"], v.get("nMaxAP", 0), v.get("nGiveAP", 0))
    for v in T("herocreation").values():
        row("hero", v["sKey"], v["sItemKey"], v["nValue"])

    def attr(v, k):
        d = dict(zip(v["diclistNumberAttr"]["keys"], v["diclistNumberAttr"]["values"]))
        return int(d.get(k, 0))

    for v in T("items").values():
        row("item", v["sKey"], v["sType"], v["nPrice"], v["sReferenceKey"], v["sOwnerClass"], attr(v, "exp") or attr(v, "ap"))
    c = T("combatants")
    tr = T("combatantstraining")
    for k, v in T("combatantsbase").items():
        if v["sGroup"] == "PET" and v["bAvailable"]:
            plain = sorted(
                (x for x in c.values() if x["sCombatantBaseKey"] == k), key=lambda x: (x["nRarity"], len(x["sKey"]), x["sKey"])
            )
            trs = sorted((x for x in tr.values() if x["sCombatantBaseKey"] == k), key=lambda x: x["nLevel"])
            if plain and trs:
                row("pet", k, plain[0]["sKey"], trs[0]["sKey"], v["sRow"], v["sClass"])
            else:
                print("skip", k, len(plain), len(trs))
    for v in T("stagenpcs").values():
        row("npc", v["sStageKey"], v["sRole"], v["sCombatantKey"])
    # Skills: heroes learn them by hero level, pets by training level (passives come with the grade steps)
    beh = T("behavior")
    uh = {v["sKey"]: v["nLevel"] for v in T("unlockheroskill").values()}
    step = {v["nPassive"]: v["sKey"] for v in T("definetraining").values() if v["nPassive"]}
    for v in sorted(beh.values(), key=lambda v: (v["sCombatantBaseKey"], v["nSlot"], v["sKey"])):
        k = v["sKey"]
        base = v["sCombatantBaseKey"]
        if k in uh:
            row("skill", base, k, uh[k], v["sCategory"])
        elif (
            base.startswith("CH_S_")
            and v["nSlot"] in (1, 2, 3)
            and v["sType"] in ("active", "passive")
            and not k.endswith("_Evolve")
        ):
            at = (
                0
                if v["nSlot"] == 1
                else min(
                    [x["nLevel"] for x in tr.values() if x["sCombatantBaseKey"] == base and x["sStepKey"] == step[v["nSlot"]]]
                    or [-1]
                )
            )
            if at >= 0:
                row("skill", base, k, at, v["sCategory"])
    # Growth: evolution, training, skill costs, summon rates, equipment options
    for v in T("evolve").values():
        row("evo", v["sType"], v["nRarity"], v["nSoul"], v["nAdena"])
    base = T("combatantsbase")
    for v in c.values():
        if base.get(v["sCombatantBaseKey"], {}).get("sGroup") == "PET" and base[v["sCombatantBaseKey"]]["bAvailable"]:
            row("cmb", v["sCombatantBaseKey"], v["nRarity"], v["sKey"])
    used = set()
    for v in tr.values():
        if base.get(v["sCombatantBaseKey"], {}).get("bAvailable"):
            row("tr", v["sCombatantBaseKey"], v["nLevel"], v["sKey"], v["nAdena"], v["sMaterialGroupKey"])
            used.add(v["sMaterialGroupKey"])
    for v in T("trainingmaterial").values():
        if v["sGroupKey"] in used:
            row("trm", v["sGroupKey"], v["sItemKey"], v["nCount"])
    for v in T("defineskilllevel").values():
        row("sc", v["sId"], v["nLevel"], v["nAdena"])
    for n, k in (
        ("gachaadenasoulstone", "adena"),
        ("gachadiasoulstonerenew", "dia"),
        ("equipmentgacha", "equip"),
        ("rareequipmentgacha", "rare"),
    ):
        for v in T(n).values():
            row(
                "gacha",
                k,
                v.get("sGrpID") or v.get("sGroup"),
                v.get("sItemKey") or v.get("sItem"),
                v["nMin"],
                v["nMax"],
                round(v["fRate"], 4),
            )
    for v in T("equipment").values():
        row(
            "eq",
            v["sKey"],
            v["sEquipmentType"],
            v["sPrimaryOptionKey"],
            v["sSubOptionKey"],
            v["nSubOptionCount"],
            v["nRarity"],
            v["sStrengthenRateKey"],
            v["nSafetyStrengthen"],
            v["sComposeKey"],
        )
    for v in T("equipmentprimaryoption").values():
        row("prim", v["sPrimaryOptionKey"], v["sOptionKey"], v["nRarity"], v["nSlot"], v["nMin"], v["nMax"])
    for v in T("newequipmentsuboption").values():
        row("sub", v["sId"], v["sOptionKey"], v["nRarity"], round(v["fMin"], 4), round(v["fMax"], 4), v["sValueType"])

    # Crafting, boxes, shops, quests, tower, cracks
    def rw(l):
        return ";".join("%s:%s" % (x["key"], x["val"]) for x in l)

    def tg(l):
        return ",".join(l) or "*"

    for v in T("newstrengthenequipmentrate").values():
        if v["nRate"]:
            row("enh", v["sStrengthenID"], v["nStrengthen"], v["sItemID"], v["sResult"], v["nRate"], v["nValue"])
    for v in T("strengthenreward").values():
        row("enr", v["sItemID"], v["sRewardItemID"], v["nRate"], v["nMin"], v["nMax"])
    for v in T("strengthenscrollreward").values():
        row("ens", v["sItemID"], v["nStrengthen"], v["sRewardItemID"], v["nCount"])
    for v in T("equipmentcurse").values():
        row("crs", v["nRarity"], v["nStrengthen"], v["nCount"])
    for v in T("produceitem").values():
        row("prod", v["sKey"], v["nAdena"])
    for v in T("materials").values():
        row("mat", v["sProduceKey"], v["sMaterialKey"], v["nCount"])
    for v in T("composeresultrate").values():
        row("cmr", v["fMinPoint"], v["fMaxPoint"], *[v["nRarityRate%d" % i] for i in range(1, 7)])
    for v in T("composepoint").values():
        row("cmp", v["sComposeKey"], v["nStrengthen"], v["fComposePoint"])
    for v in T("equipmentupgradefixed").values():
        row("upg", v["sBase"], v["sTarget"], v["sMaterial"], v["nValue"])
    for v in T("feedslimebrobreward").values():
        row("slf", v["nEquipmentRarity"], v["nEquipmentEnchant"], v["nRewardCount"], v["nFeedPoint"])
    for v in sorted(T("digestslimebrobreward").values(), key=lambda v: v["nLevel"]):
        row("sld", v["nLevel"], v["nExp"], v["nDoubleChanceRate"], v["nRewardCount"])
    for n in ("randombox", "multirandombox"):
        for v in T(n).values():
            row("box", v["sBoxItemKey"], v["sItemKey"], v["nValue"])
    for v in T("choicebox").values():
        row("cbox", v["sBoxId"], v["sItemKeyId"], v["nItemValue"])
    for v in T("personalgeneralshop").values():
        row(
            "shop",
            "general",
            v["sKey"],
            v["sItemKey"],
            v["nMinCount"],
            v["nMaxCount"],
            round(v["fRate"], 4),
            v["sPaymentKey"],
            v["nDiscountPrice"] or v["nPrice"],
        )
    for v in T("soulstoneshop").values():
        row(
            "shop",
            "soul",
            v["sKey"],
            v["sItemKey"],
            v["nMinCount"],
            v["nMaxCount"],
            round(v["fRate"], 4),
            v["sPayment"],
            v["nPrice"],
        )
    for v in T("rolkoshop").values():
        row(
            "shop",
            "dealer_" + v["sGroup"],
            v["sKey"],
            v["sItemKey"],
            v["nMinCount"],
            v["nMaxCount"],
            round(v["fRate"], 4),
            v["sPayment"],
            v["nPrice"],
        )
    for n, k in (("personalgeneralshopgroup", "general"), ("soulstoneshopgroup", "soul")):
        for v in T(n).values():
            row("shn", k, v["nLevelMin"], v["nLevelMax"], v["nCount"])
    for v in T("aofeishoprefreshprice").values():
        row("shr", v["sKey"], v["nGeneralShop"], v["nSoulstoneShop"], v["nDealerShop"], v["nProudTowerTicket"])
    for v in T("adenaexchangeshop").values():
        row("aex", v["sKey"], v["nCount"] + v["nBonusCount"], v["sPaymentItemKey"], v["nPrice"])
    for v in T("apshop").values():
        row("aps", v["nBuyCount"], v["sKey"], v["nItemCount"], v["nPrice"])
    grp = {(v["nTheme"], v["nGroup"]): v["rewards"] for v in T("achievementmaingroup").values()}
    for v in sorted(T("achievementmain").values(), key=lambda v: (v["nTheme"], v["nGroup"])):
        row(
            "qm",
            v["sKey"],
            v["nTheme"],
            v["nGroup"],
            v["sAchievement"],
            tg(v["listTarget"]),
            v["nValue"],
            int(v["bVolatile"]),
            rw(grp.get((v["nTheme"], v["nGroup"]), [])),
        )
    for v in sorted(T("achievementday").values(), key=lambda v: int(v["sKey"])):
        row(
            "qd",
            v["sKey"],
            v["sAchievementKey"],
            tg(v["targets"]),
            v["nValue"],
            ";".join("%s:%s" % x for x in zip(v["dicrewards"]["keys"], v["dicrewards"]["values"])),
        )
    for n, k in (("achievementfeat", "qf"), ("achievementguide", "qg")):
        for v in sorted(T(n).values(), key=lambda v: (v["nGroup"], v["nOrder"])):
            row(k, v["sKey"], v["nGroup"], v["nOrder"], v["sAchievementKey"], tg(v["targets"]), v["nValue"], rw(v["rewards"]))
    for v in T("achievementguidecompletecount").values():
        row("qc", v["nCount"], rw(v["rewards"]))
    for v in sorted(T("achievementproudtower").values(), key=lambda v: (v["nTheme"], v["nGroup"], v["nOrder"])):
        row("qt", v["sKey"], v["nTheme"], v["nGroup"], v["sAchievementKey"], tg(v["targets"]), v["nValue"], rw(v["rewards"]))
    for k, v in T("achievementproudtowertheme").items():
        row("qtt", k, rw(v["rewards"]))
    for v in T("crackreward").values():
        row("ckr", v["sCrackKey"], v["sDifficulty"], v["sItemKey"])
    for v in T("crack").values():
        row("ck", v["sKey"], v["nWeekday"])
    for v in T("proudtowerreward").values():
        row("twr", v["sFloorKey"], v["sType"], v["sItemKey"])
    for v in T("proudtowernpcs").values():
        if v["sType"] == "boss" and v["sRole"] == "boss":
            row("twb", v["sFloorKey"], v["sCombatantKey"])
    for v in T("transformstrengthen").values():
        row(
            "tfs",
            v["sCombatantBaseKey"],
            v["nLevel"],
            v["sKey"],
            v["sAssetType"],
            v["nAssetValue"],
            v["sScrollItemKey"],
            v["nScrollCount"],
            v["sRingItemKey"],
            v["nRingCount"],
        )
    for k, v in T("constants").items():
        if k.startswith(
            (
                "SoulStone",
                "PetToSoulStone",
                "Crack",
                "ProudTower",
                "GeneralShop",
                "Exchange",
                "Max_",
                "FeedSlime",
                "PvERaid_AdenaReward",
            )
        ):
            row("const", k, int(v["fValue"]))
    for k, v in T("constants").items():
        if k.startswith("aofei_exchange_strengthen_"):
            row("xst", k[-1], int(v["fValue"]), v["sValue"])
    for v in T("equipmentremodelingcost").values():
        row("rmc", v["nRarity"], v["nChance"], v["nCost"])
    for v in T("equipmentgetbackremodelingcost").values():
        row("rmb", v["nRarity"], v["sEquipPos"], v["sPayment"], v["nPrice"])
    for k, v in T("items").items():
        if v["sType"] == "RUNESTONE":
            row("run", k, v["nRarity"])
    for v in T("aofeitrainingtransfer").values():
        row("ttr", v["sKey"], v["petvalue"])
    for v in T("evolve").values():
        if v["sType"] == "bless":
            row("bev", v["nRarity"], v["nSoul"])
    for v in T("combatantsblessstone").values():
        row("bls", v["sCombatantBaseKey"], v["nRarity"], v["sKey"])
    # Main stat of an item and the elements behind the two "random resist" options
    for k, v in T("items").items():
        if v.get("sAofeiIntAttrType") and v["sType"] in ("WEAPON", "ARMOR", "ACCESSORY"):
            row("pst", k, v["sAofeiIntAttrType"], v["nAofeiIntAttrMin"], v["nAofeiIntAttrMax"])
    # 40 items of the last set have no main stat in the tables: take the best one of the same slot, rarity and hero
    IT = T("items")
    for k in T("equipment"):
        v = IT[k]
        if v.get("sAofeiIntAttrType"):
            continue
        same = [
            x
            for x in IT.values()
            if x.get("sAofeiIntAttrType")
            and x["sType"] == v["sType"]
            and x["sEquipPos"] == v["sEquipPos"]
            and x["nRarity"] == v["nRarity"]
        ]
        x = max([y for y in same if y["sOwnerClass"] == v["sOwnerClass"]] or same, key=lambda y: y["nAofeiIntAttrMax"])
        row("pst", k, x["sAofeiIntAttrType"], x["nAofeiIntAttrMin"], x["nAofeiIntAttrMax"])
    for v in T("equipmentresoption").values():
        row("rso", v["sResType"], v["sResId"])
    for v in T("strengthenequipmentstat").values():
        row("sst", v["sGroupId"], v["nStrengthen"], round(v["fValue"], 4))
    for v in T("equipment").values():
        row("esk", v["sKey"], v["sStrengthenStatKey"])
    # Equipment collection, costumes, pet destiny, exploration, fishing
    for v in T("defineheroequipmentbox").values():
        row("hbx", v["sKey"], v["sOwnerClass"], v["sOpenCondition"], v["nOpenValue"])
    for v in T("heroequipmentboxdetail").values():
        row("hbi", v["sGroupID"], v["sItemID"])
    SK = {v["sResourceId"]: k for k, v in T("items").items() if v["sType"] == "SKIN"}
    SE = {v["sId"]: v["sSkinId"] for v in T("equipmentsetoption").values() if v["sSkinId"]}
    BS = {}
    for v in T("heroequipmentboxdetail").values():
        BS.setdefault(v["sGroupID"], T("equipment")[v["sItemID"]]["sSetOptionKey"])
    for v in T("heroequipmentboxstat").values():
        row(
            "hbs",
            v["sGroupId"],
            v["sKey"],
            v["nStepValue"],
            v["sCostume"],
            SK.get(v["sCostume"]) or (lambda k: k if k in T("items") else "")(SE.get(BS.get(v["sGroupId"], ""), "")),
        )
    for v in T("costume").values():
        row("pcs", v["sOwnerKey"], v["sKey"], v["sUnlock"], v["nCost"])
    for k, v in T("items").items():
        if v["sType"] == "COSTUME":
            a = dict(zip(v["diclistStringAttr"]["keys"], v["diclistStringAttr"]["values"]))
            row("cos", k, a.get("owner", ""), a.get("key", ""))
        if v["sType"] == "SKIN":
            row("skn", k, v["sOwnerClass"])
        if v["sType"] == "FISH":
            row("fsh", k, v["nRarity"])
    for v in T("achievementcombatants").values():
        row(
            "dst",
            v["sCombatantBaseKey"],
            v["sKey"],
            v["sDestiny"],
            v["nIndex"],
            v["sAchievementKey"],
            ",".join(v["listTargets"]),
            min(v["nValue"], 50) if v["sAchievementKey"] == "A_pet_level" else v["nValue"],
        )
    for v in T("investigationreward").values():
        row("inv", v["sFieldKey"], v["sItemKey"], v["nValue"])
    for v in T("investigationrarereward").values():
        row("inr", v["sFieldKey"], v["sDifficulty"], v["sItemKey"])
    for v in T("fishingitemattr").values():
        row(
            "fia",
            v["sKey"],
            v["hook_time_reduce"],
            v["success_addition"],
            v["durability"],
            v["buy_payment"],
            v["buy_cost"],
            v["repair_payment"],
            v["repair_cost"],
        )
    for v in T("fishrate").values():
        if v["pack"].endswith("TEAM0"):
            row("frt", v["pack"], v["item"], v["rate"])
    # Content that opens by level or by cleared stages; modes missing from the offline build never open
    GONE = {"conquest", "freeforall", "ranking", "colosseum", "pvpshop", "clan", "clanshop", "tradeshop", "pvpbanpick"}
    for k, v in T("unlockcontents").items():
        if k not in GONE:
            row(
                "unl",
                k,
                20 if k in ("team_boss", "raid") else v["nMasterLevel"],
                ",".join(v["listStages"]),
                v["listDatas"][1] + ":" + v["listDatas"][2] if v["sType"] == "stage" and len(v["listDatas"]) > 2 else "",
            )
    for k, v in T("rktutorial").items():
        if k in ("PVPWeeklyArena", "RankingList", "FirstJoinClan", "PVPFreeForAlL", "BossRaid", "TradeShop", "PvPBanPick"):
            row("tutoff", k)
    # Mastery ("Nebula"): stars, stages, tasks. Tasks were tuned for years of online play, so counters are lowered here and in Tidy.Cap on the client
    MSL = {8: 10, 9: 10, 4: 2, 5: 2, 6: 2, 7: 2, 10: 2, 11: 2, 12: 5, 17: 2}
    for v in T("masterystat").values():
        row("mst", v["sGroup"], v["sStarGroup"], v["nLevel"], v["nReqPoint"])
    for v in T("definemasterygroup").values():
        row("mgr", v["sKey"], v["nStep"], v["nOpenCondition1"], min(v["nOpenCondition2"], 50))
    for v in sorted(T("masterypointacquisition").values(), key=lambda v: (v["nGroup"], v["nOrder"])):
        row(
            "mpa",
            v["nGroup"],
            v["sKey"],
            v["sAchievement"],
            ",".join(v["listTarget"]),
            max(1, v["nValue"] // MSL.get(v["nGroup"], 1)),
            v["bVolatile"],
            v["dicdicReward"]["values"][0],
        )
    for v in T("masterypointcharge").values():
        row("mpc", v["sKey"], v["nCount"], v["nNth"], v["nPrice"])
    row("unl", "mastery", 25, "", "")
    # Boss raid: parts (the head last), health by level, reward boxes
    for v in sorted(T("raidbosspart").values(), key=lambda v: (v["sBossKey"], v["sPart"] == "core", v["sKey"])):
        if "Intro" not in v["sKey"]:
            row("rbp", v["sBossKey"], v["sKey"], v["sPart"])
    for v in T("raidbosstraining").values():
        if v["nLevel"] in (20, 28, 35, 42, 47, 50):
            row("rbt", v["sCombatantBaseKey"], v["nLevel"], v["nHP"])
    for v in T("raidrewardbox").values():
        row("rbx", v["sBossKey"], v["sBoxType"], v["nLevel"], v["sItemKey"])
    return L
