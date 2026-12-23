# What pmx_to_fbx.py needs to know about each official MMD kit besides Manato.
#
# chains:     bone names (regex) -> spring group. "Hair" picks long or short hair
#             by itself; see SpringBones.cs for the groups. First match wins.
# coat:       materials that come off as one layer. Only where the kit really has
#             finished clothes underneath.
# coat_bones: (material, regex) for a material shared by the cape and the clothes:
#             its faces on these bones belong to the cape.
# drop:       materials left out of the export.

# File name of the official .pmx -> character id.
NAMES = {
    "狛野真斗": "Manato", "莱欧斯利": "Wriothesley", "艾尔海森": "Alhaitham", "荒泷一斗": "Itto", "那维莱特": "Neuvillette",
    "钟离": "Zhongli", "达达利亚": "Childe", "卡维": "Kaveh", "迪卢克": "Diluc", "菲林斯": "Flins",
}
# The facial shapes ActorLife.cs uses. The kits have about sixty, and they are
# the heaviest part of a model on a phone: the rest is left out.
EXPRESSIONS = {"ワ", "お", "にやり", "う", "う２", "じと目", "にこり", "びっくり", "まばたき", "ウィンク", "上", "上右", "下", "口角上げ", "口角上げ右", "口角下げ", "困る", "怒り", "怒り目", "笑い", "笑う１"}
HAIR = r"髮|髪|发|アホ毛"
HEROES = {
    "Wriothesley": {
        "chains": [(HAIR, "Hair"), (r"^外套饰", "+LetF"), (r"^WT_", "+SkirtS"), (r"^[左右]X_", "+HemF"),
                   (r"^手铐_|^领带_|^神之眼_", "+LetF")],
        "coat": ["外套", "袖", "外套饰1", "神之眼", "神之眼AL", "徽章"],
    },
    "Alhaitham": {
        "chains": [(HAIR + r"|左CF_|^F1_", "Hair"), (r"PJ_", "+SleeveB"), (r"^HB_", "+SkirtS"), (r"PF_", "+HemF"),
                   (r"T[DB]_|^XBD_|^左饰|^D[1Z]_", "+LetF")],
        "coat": ["披肩", "披风", "神之眼1", "神之眼2"],
    },
    "Itto": {
        "chains": [(HAIR + r"|^HF_", "Hair"), (r"^WT_", "+SkirtS"), (r"后结1_|后带1_", "+LetF")],
        "coat": ["外套"],
    },
    "Neuvillette": {
        "chains": [(HAIR + r"|^[左右]?F_|^HF_|^CF_", "Hair"), (r"PJ2?_", "+SleeveB"), (r"[QH]B\d?_", "+SkirtS"), (r"^[左右]J_", "+LetF")],
        "coat": ["披肩", "衣摆1", "衣摆2", "饰"],
    },
    "Zhongli": {
        "chains": [(HAIR, "Hair"), (r"耳坠", "+EardropS"), (r"^衣_", "+SkirtS"), (r"^饰_", "+LetF")],
    },
    "Childe": {
        "chains": [(r"耳坠", "+EardropS"), (r"^衣_", "+SkirtS"), (r"^D[12]_", "+LetF")],
    },
    "Kaveh": {
        "chains": [(HAIR + r"|CF\d_|HF_|^M_", "Hair"), (r"耳坠", "+EardropS"), (r"PF_", "+HemF"), (r"^[QH]B_", "+SkirtS"),
                   (r"^QD\d_|^WJ_|^BD_|^腿带", "+LetF")],
        "coat": ["披风"],
    },
    "Diluc": {
        "chains": [(HAIR, "Hair"), (r"^下襬_", "+SkirtS"), (r"^帶1_", "+LetF")],
    },
    "Flins": {
        "chains": [(r"^Bone_Hair", "Hair"), (r"PF_", "+HemF"), (r"^裙_", "+SkirtS"), (r"Waistchain", "+LetF")],
        "coat": ["披肩", "披肩饰"],
        "coat_bones": ("披肩裙内侧", r"PF_"),
    },
}
