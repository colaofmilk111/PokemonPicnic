"""Dish, recipe, and ingredient balance data shared by economy and P5 orders."""

from __future__ import annotations

from app.services.ingredient_names import canonical_ingredient_name, normalize_ingredient_counts

SECRET_INGREDIENT_PREFIX = "秘传："

DISHES_BY_TIER: dict[int, list[tuple[str, str]]] = {
    1: [
        ("boiled_egg", "极简水煮蛋"),
        ("lettuce_salad", "清爽生菜沙拉"),
        ("butter_potato", "黄油烤土豆"),
        ("jam_toast", "果酱吐司"),
        ("salt_noodle", "盐水煮面"),
        ("pan_fried_bacon", "香煎培根"),
        ("apple_slice", "苹果切片"),
        ("yogurt_cup", "原味酸奶杯"),
        ("butter_corn", "黄油玉米"),
        ("salt_grilled_meat", "粗盐烤肉"),
    ],
    2: [
        ("classic_sandwich", "经典三明治"),
        ("tomato_egg", "番茄炒蛋"),
        ("bacon_mash", "培根土豆泥"),
        ("veggie_macaroni", "蔬菜通心粉"),
        ("egg_sandwich", "煎蛋三明治"),
        ("avocado_toast", "牛油果吐司"),
        ("mushroom_soup", "奶油蘑菇汤"),
        ("spicy_sausage_noodle", "辣味香肠面"),
        ("fruit_yogurt_bowl", "水果酸奶碗"),
        ("cheese_baked_potato", "芝士焗土豆"),
    ],
    3: [
        ("caesar_salad", "凯撒沙拉"),
        ("meat_sauce_pasta", "肉酱意面"),
        ("smoked_salmon_toast", "烟熏三文鱼贝果"),
        ("curry_cutlet_rice", "咖喱肉排饭"),
        ("hamburg_steak_set", "汉堡排定食"),
        ("spanish_potato_omelet", "西班牙土豆饼"),
        ("crab_fried_rice", "鲜虾蟹棒炒饭"),
        ("thai_cucumber_salad", "泰式青木瓜沙拉"),
        ("cream_bacon_pasta", "奶油培根意面"),
        ("double_cheese_burger", "双层芝士汉堡"),
    ],
    4: [
        ("simple_wellington", "惠灵顿牛排"),
        ("seafood_chowder", "海鲜浓汤"),
        ("beef_curry_udon", "牛肉咖喱乌冬"),
        ("onion_soup", "法式洋葱汤"),
        ("bacon_leek_roll", "烟熏培根芦笋卷"),
        ("mexican_taco_toast", "墨西哥塔可"),
        ("oyakodon", "日式亲子丼"),
        ("toast_lasagna", "意式肉酱千层面"),
        ("smoked_platter", "烟熏拼盘"),
        ("luxury_instant_noodle", "满汉全席泡面"),
    ],
    5: [
        ("five_flavor_steak", "五味神户牛排"),
        ("hell_spicy_hotpot", "地狱辣味火锅"),
        ("bittersweet_stew", "苦尽甘来炖菜"),
        ("ultimate_curry_rice", "究极咖喱饭"),
        ("savory_cream_cake", "鲜鲜奶油蛋糕"),
        ("life_salad", "酸甜苦辣人生沙拉"),
        ("pink_pasta", "超级粉红意面"),
        ("five_element_soup", "五行蔬菜汤"),
        ("dark_fried_rice", "黑暗料理炒饭"),
        ("ultimate_feast", "终极满汉全席"),
    ],
}

RECIPES: dict[str, dict[str, int]] = {
    "boiled_egg": {"水煮蛋": 1, "盐": 1},
    "lettuce_salad": {"生菜": 1, "橄榄油": 1},
    "butter_potato": {"袋装土豆": 1, "黄油": 1},
    "jam_toast": {"吐司面包": 1, "莓果酱": 1},
    "salt_noodle": {"面条": 1, "盐": 1, "美味之水": 1},
    "pan_fried_bacon": {"煎培根": 1, "胡椒": 1},
    "apple_slice": {"特选苹果": 1, "鲜鲜奶油": 1},
    "yogurt_cup": {"酸奶": 1, "袋装果实": 1},
    "butter_corn": {"豆子罐头": 1, "黄油": 1},
    "salt_grilled_meat": {"即食肉排": 1, "盐": 1},
    "classic_sandwich": {"吐司面包": 1, "生菜": 1, "火腿片": 1, "蛋黄酱": 1},
    "tomato_egg": {"烘蛋": 1, "番茄片": 1, "盐": 1},
    "bacon_mash": {"土豆沙拉": 1, "煎培根": 1, "鲜奶油": 1},
    "veggie_macaroni": {"通心粉": 1, "袋装蔬菜": 1, "番茄酱": 1},
    "egg_sandwich": {"吐司面包": 1, "烘蛋": 1, "芝士片": 1},
    "avocado_toast": {"吐司面包": 1, "牛油果": 1, "盐": 1, "胡椒": 1},
    "mushroom_soup": {"袋装蕈菇": 1, "鲜鲜奶油": 1, "洋葱片": 1},
    "spicy_sausage_noodle": {"即食面": 1, "煎辣香肠": 1, "辣酱": 1},
    "fruit_yogurt_bowl": {"酸奶": 1, "香蕉片": 1, "草莓片": 1, "奇异果片": 1},
    "cheese_baked_potato": {"袋装土豆": 1, "芝士片": 1, "黄油": 1},
    "caesar_salad": {"生菜": 1, "煎培根": 1, "烘蛋": 1, "吐司面包": 1},
    "meat_sauce_pasta": {"通心粉": 1, "粗绞肉香肠": 1, "番茄酱": 1, "洋葱片": 1},
    "smoked_salmon_toast": {"吐司面包": 1, "烟熏鱼片": 1, "奶油芝士": 1, "酸黄瓜片": 1},
    "curry_cutlet_rice": {"即食咖喱": 1, "米饭": 1, "即食肉排": 1},
    "hamburg_steak_set": {"汉堡排": 1, "米饭": 1, "袋装蔬菜": 1, "黄芥末酱": 1},
    "spanish_potato_omelet": {"袋装土豆": 1, "烘蛋": 1, "洋葱片": 1, "橄榄油": 1},
    "crab_fried_rice": {"米饭": 1, "毛崖蟹棒": 1, "烘蛋": 1, "粗枝大葱": 1},
    "thai_cucumber_salad": {"小黄瓜片": 1, "花生酱": 1, "小辣椒": 1, "醋": 1},
    "cream_bacon_pasta": {"通心粉": 1, "煎培根": 1, "鲜鲜奶油": 1, "胡椒": 1},
    "double_cheese_burger": {"汉堡排": 1, "吐司面包": 1, "芝士片": 1, "番茄片": 1},
    "simple_wellington": {"即食肉排": 1, "吐司面包": 1, "袋装蕈菇": 1, "黄芥末酱": 1},
    "seafood_chowder": {"烟熏鱼片": 1, "毛崖蟹棒": 1, "袋装蔬菜": 1, "鲜鲜奶油": 1},
    "beef_curry_udon": {"即食咖喱": 1, "即食面": 1, "粗绞肉香肠": 1, "水煮蛋": 1},
    "onion_soup": {"红洋葱": 1, "吐司面包": 1, "芝士片": 1, "细骨": 1},
    "bacon_leek_roll": {"煎培根": 1, "粗枝大葱": 1, "黄芥末酱": 1},
    "mexican_taco_toast": {"吐司面包": 1, "粗绞肉香肠": 1, "番茄片": 1, "小辣椒": 1},
    "oyakodon": {"米饭": 1, "烘蛋": 1, "粗枝大葱": 1, "即食肉排": 1},
    "toast_lasagna": {"吐司面包": 1, "粗绞肉香肠": 1, "番茄酱": 1, "鲜鲜奶油": 1},
    "smoked_platter": {"烟熏尾巴": 1, "烟熏鱼片": 1, "酸黄瓜片": 1, "粗枝大葱": 1},
    "luxury_instant_noodle": {"即食面": 1, "即食肉排": 1, "水煮蛋": 1, "煎辣香肠": 1},
    "five_flavor_steak": {"即食肉排": 1, "秘传：咸味料": 1, "秘传：甜味料": 1, "秘传：酸味料": 1},
    "hell_spicy_hotpot": {"粗绞肉香肠": 1, "煎辣香肠": 1, "袋装蔬菜": 1, "秘传：辣味料": 1},
    "bittersweet_stew": {"袋装土豆": 1, "袋装蔬菜": 1, "巴哈罐头": 1, "秘传：苦味料": 1, "秘传：甜味料": 1},
    "ultimate_curry_rice": {"即食咖喱": 1, "米饭": 1, "巴哈罐头": 1, "饱伯罐头": 1, "秘传：咸味料": 1},
    "savory_cream_cake": {"吐司面包": 1, "鲜鲜奶油": 1, "芝士片": 1, "秘传：咸味料": 1},
    "life_salad": {"生菜": 1, "苹果片": 1, "酸黄瓜片": 1, "秘传：苦味料": 1, "秘传：辣味料": 1},
    "pink_pasta": {"通心粉": 1, "鲜鲜奶油": 1, "番茄酱": 1, "超极粉": 1, "秘传：酸味料": 1},
    "five_element_soup": {"袋装蔬菜": 1, "袋装土豆": 1, "细骨": 1, "秘传：甜味料": 1, "秘传：咸味料": 1},
    "dark_fried_rice": {"米饭": 1, "香蕉片": 1, "草莓片": 1, "秘传：苦味料": 1, "秘传：辣味料": 1},
    "ultimate_feast": {"巴哈罐头": 1, "饱伯罐头": 1, "即食肉排": 1, "即食咖喱": 1, "秘传：辣味料": 1, "秘传：咸味料": 1},
}

INGREDIENT_BUY_PRICE: dict[str, int | None] = {
    "吐司面包": 4, "盐": 3, "水煮蛋": 3, "生菜": 3, "橄榄油": 2, "袋装土豆": 3, "黄油": 3, "莓果酱": 2,
    "面条": 2, "美味之水": 2, "煎培根": 3, "胡椒": 3, "特选苹果": 2, "鲜鲜奶油": 4, "酸奶": 2,
    "袋装果实": 2, "豆子罐头": 2, "即食肉排": 4,
    "火腿片": 4, "蛋黄酱": 4, "烘蛋": 6, "番茄片": 5, "土豆沙拉": 4, "鲜奶油": 4, "通心粉": 5,
    "袋装蔬菜": 6, "番茄酱": 5, "芝士片": 5, "牛油果": 4, "袋装蕈菇": 4, "洋葱片": 5, "即食面": 5,
    "煎辣香肠": 5, "辣酱": 4, "香蕉片": 4, "草莓片": 4, "奇异果片": 4,
    "粗绞肉香肠": 8, "烟熏鱼片": 8, "奶油芝士": 7, "酸黄瓜片": 8, "即食咖喱": 8,
    "米饭": 9, "汉堡排": 7, "黄芥末酱": 8, "毛崖蟹棒": 7, "小黄瓜片": 7, "花生酱": 7, "小辣椒": 7,
    "醋": 7, "粗枝大葱": 8,
    "红洋葱": 11, "细骨": 11, "烟熏尾巴": 11,
    "巴哈罐头": 18, "饱伯罐头": 17, "苹果片": 17, "超极粉": 17,
    "秘传：咸味料": 60, "秘传：甜味料": 60, "秘传：酸味料": 60, "秘传：辣味料": 60,
    "秘传：苦味料": 60,
}

INGREDIENT_TIERS: dict[str, int] = {
    "吐司面包": 1, "即食肉排": 1, "鲜鲜奶油": 1, "煎培根": 1, "袋装土豆": 1, "盐": 1,
    "生菜": 1, "胡椒": 1, "水煮蛋": 1, "黄油": 1, "橄榄油": 1, "酸奶": 1,
    "特选苹果": 1, "莓果酱": 1, "豆子罐头": 1, "袋装果实": 1, "面条": 1, "美味之水": 1,
    "烘蛋": 2, "袋装蔬菜": 2, "芝士片": 2, "番茄酱": 2, "通心粉": 2, "即食面": 2,
    "煎辣香肠": 2, "番茄片": 2, "洋葱片": 2, "袋装蕈菇": 2, "草莓片": 2, "香蕉片": 2,
    "奇异果片": 2, "蛋黄酱": 2, "辣酱": 2, "鲜奶油": 2, "火腿片": 2, "牛油果": 2, "土豆沙拉": 2,
    "米饭": 3, "粗绞肉香肠": 3, "即食咖喱": 3, "粗枝大葱": 3, "烟熏鱼片": 3,
    "酸黄瓜片": 3, "黄芥末酱": 3, "汉堡排": 3, "毛崖蟹棒": 3, "小辣椒": 3,
    "奶油芝士": 3, "小黄瓜片": 3, "醋": 3, "花生酱": 3,
    "细骨": 4, "烟熏尾巴": 4, "红洋葱": 4,
    "秘传：咸味料": 5, "秘传：辣味料": 5, "巴哈罐头": 5, "秘传：苦味料": 5, "秘传：甜味料": 5,
    "秘传：酸味料": 5, "饱伯罐头": 5, "苹果片": 5, "超极粉": 5,
}


def dish_tier(dish_id: str) -> int | None:
    for tier, dishes in DISHES_BY_TIER.items():
        if any(item_id == dish_id for item_id, _ in dishes):
            return tier
    return None


def ingredient_tier(ingredient: str) -> int | None:
    return INGREDIENT_TIERS.get(canonical_ingredient_name(ingredient))


def is_secret_ingredient(ingredient: str) -> bool:
    canonical = canonical_ingredient_name(ingredient)
    return bool(canonical and canonical.startswith(SECRET_INGREDIENT_PREFIX))


def dish_has_secret_ingredient(dish_id: str) -> bool:
    recipe = RECIPES.get(dish_id)
    return recipe is not None and any(is_secret_ingredient(ingredient) for ingredient in recipe)


def orderable_dishes_for_tier(tier: int, *, allow_secret: bool = False) -> list[tuple[str, str]]:
    dishes = list(DISHES_BY_TIER.get(tier) or [])
    if allow_secret:
        return dishes
    return [(dish_id, name) for dish_id, name in dishes if not dish_has_secret_ingredient(dish_id)]


def can_craft_dish(dish_id: str, ingredients: dict | None) -> bool:
    recipe = RECIPES.get(dish_id)
    if recipe is None:
        return False
    stock = normalize_ingredient_counts(ingredients)
    return all(int(stock.get(ingredient, 0)) >= count for ingredient, count in recipe.items())


def craftable_orderable_dishes_for_tier(
    tier: int,
    ingredients: dict | None,
    *,
    allow_secret: bool = False,
) -> list[tuple[str, str]]:
    return [
        (dish_id, name)
        for dish_id, name in orderable_dishes_for_tier(tier, allow_secret=allow_secret)
        if can_craft_dish(dish_id, ingredients)
    ]


def best_orderable_tier(requested_tier: int, max_tier: int, *, allow_secret: bool = False) -> int:
    upper = max(1, min(5, int(requested_tier or 1), int(max_tier or 1)))
    for tier in range(upper, 0, -1):
        if orderable_dishes_for_tier(tier, allow_secret=allow_secret):
            return tier
    return 1
