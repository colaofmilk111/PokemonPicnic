# 食材定价（按 档次 + 使用次数）

> 单价 = 档次基础价[T1=2/T2=4/T3=7/T4=11/T5=17] + 使用次数加成(times≤2→0, 3-5→+1, 6-12→+2)。P5-5g-3 后五种秘传调味料 Master 后可买，固定 60 金币/个，每种按游戏内天数每日限购 3 个。数据来自 docs/食材.xlsx + 食谱.xlsx。


| id | 中文 | 英文 | 档次 | 使用次数 | 买入价(币) |
|---|---|---|---|---|---|
| 1 | 吐司面包 | Bread | T1 | 12 | 4 |
| 2 | 即食肉排 | Precooked Burger | T1 | 7 | 4 |
| 3 | 鲜鲜奶油 | Fresh Cream | T1 | 7 | 4 |
| 7 | 煎培根 | Bacon | T1 | 5 | 3 |
| 10 | 袋装土豆 | Packaged Potatoes | T1 | 5 | 3 |
| 12 | 盐 | Salt | T1 | 5 | 3 |
| 14 | 生菜 | Lettuce | T1 | 4 | 3 |
| 26 | 胡椒 | Pepper | T1 | 3 | 3 |
| 29 | 水煮蛋 | Boiled Egg | T1 | 3 | 3 |
| 31 | 黄油 | Butter | T1 | 3 | 3 |
| 35 | 橄榄油 | Olive Oil | T1 | 2 | 2 |
| 40 | 酸奶 | Yogurt | T1 | 2 | 2 |
| 47 | 特选苹果 | Fancy Apple | T1 | 1 | 2 |
| 49 | 莓果酱 | Berry Jam | T1 | 1 | 2 |
| 51 | 豆子罐头 | Tin of Beans | T1 | 1 | 2 |
| 59 | 袋装果实 | Packaged Fruit | T1 | 1 | 2 |
| 60 | 面条 | Noodles | T1 | 1 | 2 |
| 63 | 美味之水 | Fresh Water | T1 | 1 | 2 |
| 4 | 烘蛋 | Tortilla | T2 | 6 | 6 |
| 6 | 袋装蔬菜 | Packaged Veggies | T2 | 6 | 6 |
| 11 | 芝士片 | Cheese | T2 | 5 | 5 |
| 17 | 番茄酱 | Ketchup | T2 | 4 | 5 |
| 18 | 通心粉 | Pasta | T2 | 4 | 5 |
| 20 | 即食面 | Instant Noodles | T2 | 3 | 5 |
| 22 | 煎辣香肠 | Chorizo | T2 | 3 | 5 |
| 23 | 番茄片 | Tomato | T2 | 3 | 5 |
| 28 | 洋葱片 | Onion | T2 | 3 | 5 |
| 38 | 袋装蕈菇 | Packaged Mushrooms | T2 | 2 | 4 |
| 41 | 草莓片 | Strawberry | T2 | 2 | 4 |
| 42 | 香蕉片 | Banana | T2 | 2 | 4 |
| 43 | 奇异果片 | Kiwi | T2 | 1 | 4 |
| 50 | 蛋黄酱 | Mayonnaise | T2 | 1 | 4 |
| 53 | 辣酱 | Chili Sauce | T2 | 1 | 4 |
| 55 | 鲜奶油 | Whipped Cream | T2 | 1 | 4 |
| 56 | 火腿片 | Ham | T2 | 1 | 4 |
| 57 | 牛油果 | Avocado | T2 | 1 | 4 |
| 62 | 土豆沙拉 | Potato Salad | T2 | 1 | 4 |
| 5 | 米饭 | Rice | T3 | 6 | 9 |
| 9 | 粗绞肉香肠 | Sausages | T3 | 5 | 8 |
| 13 | 即食咖喱 | Packaged Curry | T3 | 4 | 8 |
| 16 | 粗枝大葱 | Large Leek | T3 | 4 | 8 |
| 21 | 烟熏鱼片 | Smoked Fillet | T3 | 3 | 8 |
| 27 | 酸黄瓜片 | Pickle | T3 | 3 | 8 |
| 30 | 黄芥末酱 | Mustard | T3 | 3 | 8 |
| 36 | 汉堡排 | Hamburger | T3 | 2 | 7 |
| 37 | 毛崖蟹棒 | Klawf Stick | T3 | 2 | 7 |
| 39 | 小辣椒 | Jalapeño | T3 | 2 | 7 |
| 44 | 奶油芝士 | Cream Cheese | T3 | 1 | 7 |
| 45 | 小黄瓜片 | Cucumber | T3 | 1 | 7 |
| 54 | 醋 | Vinegar | T3 | 1 | 7 |
| 58 | 花生酱 | Peanut Butter | T3 | 1 | 7 |
| 32 | 细骨 | Brittle Bones | T4 | 2 | 11 |
| 46 | 烟熏尾巴 | Smoke-Poke Tail | T4 | 1 | 11 |
| 61 | 红洋葱 | Red Onion | T4 | 1 | 11 |
| 8 | 秘传：咸味料 | Salty Herba Mystica | T5 | 5 | 60(Master 每日限购3) |
| 15 | 秘传：辣味料 | Spicy Herba Mystica | T5 | 4 | 60(Master 每日限购3) |
| 19 | 巴哈罐头 | Bach's Food Tin | T5 | 3 | 18 |
| 24 | 秘传：苦味料 | Bitter Herba Mystica | T5 | 3 | 60(Master 每日限购3) |
| 25 | 秘传：甜味料 | Sweet Herba Mystica | T5 | 3 | 60(Master 每日限购3) |
| 33 | 秘传：酸味料 | Sour Herba Mystica | T5 | 2 | 60(Master 每日限购3) |
| 34 | 饱伯罐头 | Bob's Food Tin | T5 | 2 | 17 |
| 48 | 苹果片 | Apple | T5 | 1 | 17 |
| 52 | 超极粉 | Gigantamix | T5 | 1 | 17 |
