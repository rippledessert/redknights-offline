"""Makes a rich save for checking the late modes: master level 29, four chapters done, money, materials, pets and items.

  python tools/make_test_save.py offline-save.json test-save.json

The first file is any save of the offline game with the tutorial done. Unpack the game first (build.py test).
"""

import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
from rk.tables import load

if len(sys.argv) != 3:
    sys.exit(__doc__)
T = load().__getitem__
d = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8"))
ex = {v["nLevel"]: v["nExp"] for v in T("masterlevel").values()}
hx = {v["nLevel"]: v["nExp"] for v in T("herolevel").values()}
d["exp"] = ex[29]
d["ap"] = 500
d.pop("seen_level", None)
d.pop("unlocked", None)
d["name"] = "Tester"
d["asset"].update(Item_Mon_Adena=5000000, Item_Mon_Diamond=50000, Item_Mon_SoulSculpture=5000, Item_Mon_Crystal=5000)
for h in d["heroes"].values():
    h["exp"] = hx[30]
F = d["fields"]
for f in (1, 2, 3, 4):
    o = F.setdefault(
        f"Field_0{f}",
        {
            "easy": {},
            "norm": {},
            "hard": {},
            "star_reward_info": {},
            "first_clear_reward": [],
            "difficulty": "easy",
            "cleared_difficulty": "",
        },
    )
    for n in range(1, 11):
        o["easy"][f"Stage_0{f}_{n:02d}_E"] = dict(
            star=3, xth=1, story_clear=True, try_count=0, try_timestamp=0, recharge_count=0, recharge_time=0
        )


def st(k, n):
    d["stack"][k] = {"count": n, "time_add": d["ap_time"]}


items = T("items")
for k, v in items.items():
    if v["sType"] in ("MATERIAL", "SCROLL", "RUNESTONE", "SWEEP", "POTION", "BLESSSTONE"):
        st(k, 60)
for k in (
    list(k for k, v in items.items() if v["sType"] == "BOX")[:4]
    + list(k for k, v in items.items() if v["sType"] == "MULTIBOX")[:2]
):
    st(k, 5)
for p in ("CH_S_Golem", "CH_S_Yeti", "CH_S_Medusa", "CH_S_Darkelder", "CH_S_Mermaid"):
    d["pets"][p] = {
        **next(iter(d["pets"].values())),
        "class_key": p + "_3",
        "training_key": p + "_T3",
        "exp": 30000,
        "skill": {},
        "bless_exp": 0,
        "bless_key": "",
    }
for p in ("CH_S_IceGolem", "CH_S_LavaGolem", "CH_S_IronGolem", "CH_S_BoneDragon", "CH_S_Bugbear"):
    d["pets"][p] = {
        **next(iter(d["pets"].values())),
        "class_key": p + "_6",
        "training_key": p + "_T15",
        "exp": 90000000,
        "skill": {},
        "bless_exp": 0,
        "bless_key": "",
        "costume": "",
    }
d["pets"]["CH_S_Golem"].update({"class_key": "CH_S_Golem_5", "training_key": "CH_S_Golem_T15", "exp": 90000000})
d["stack"]["Item_Stn_Golem"] = {"count": 900, "time_add": d["ap_time"]}
n = d["next_id"]
eq = T("equipment")
want = (
    [("Item_Wea_TwoHanded_003", 5)] * 5
    + [("Item_Wea_TwoHanded_007", 0)] * 2
    + [("Item_Arm_Body_a520", 0)]
    + [(v["sItemID"], 0) for v in T("heroequipmentboxdetail").values() if v["sGroupID"] == "EquipmentBox_Vashu_001"]
)
for k, l in want:
    d["equip"][f"eq{n}"] = dict(
        class_key=k,
        key=f"eq{n}",
        strengthen=l,
        remodeling_chance=0,
        remodeling_slot=0,
        remodeling_type="",
        lock=False,
        equipped="",
        equipped_preset_key=[],
        primary_option=[{"p_atk": 50}] if "Wea" in k else [{"p_def": 90}],
        sub_option=[{"str": 10}],
        skill_option="",
        curse=False,
        bless=False,
        time_add=d["ap_time"],
        time_tradable=0,
    )
    n += 1
d["next_id"] = n
d["tutorial"] = [k for k in T("rktutorial")]
d["heroes"]["CH_H_Vashu"]["costumes"] = ["Cos_Vashu_001"]
d["heroes"]["CH_H_Vashu"]["equip_costumes"] = {"Item_Skin_Vashu_a406": 1}
Path(sys.argv[2]).write_text(json.dumps(d), encoding="utf-8")
