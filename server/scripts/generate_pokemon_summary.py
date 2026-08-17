"""Generate current runtime Pokemon species summary tables."""

from __future__ import annotations

import csv
import argparse
import io
import sys
from pathlib import Path
from typing import Any


SERVER_DIR = Path(__file__).resolve().parents[1]
REPO_DIR = SERVER_DIR.parent
DOCS_DIR = REPO_DIR / "docs"

if str(SERVER_DIR) not in sys.path:
    sys.path.insert(0, str(SERVER_DIR))

from app.services import (  # noqa: E402
    customer_difficulty,
    dish_catalog,
    dish_economy,
    pokemon_bonds,
    pokemon_catalog,
    pokemon_progress,
    pokemon_species_stats,
)


CSV_PATH = DOCS_DIR / "pokemon-species-summary.csv"
MD_PATH = DOCS_DIR / "pokemon-species-summary.md"


CSV_COLUMNS = [
    "id",
    "name_cn",
    "name_en",
    "type1",
    "type2",
    "types",
    "stage",
    "is_special",
    "p_stage_id",
    "n_stage_ids",
    "hp",
    "max_stamina",
    "attack",
    "defense",
    "special_attack",
    "special_defense",
    "speed",
    "base_stat_total",
    "affection_max",
    "affection_full_days",
    "recruitment_action",
    "recruitment_requires_species_id",
    "payment_berry",
    "bulk_stat",
    "offense_stat",
    "patience_seconds",
    "rating_green_threshold",
    "rating_yellow_threshold",
    "chef_score",
    "waiter_score",
    "chef_efficiency",
    "waiter_efficiency",
    "recommended_staff_role",
    "preferred_tags",
    "top_dishes_t1",
    "top_dishes_t3",
    "top_dishes_t4_orderable",
    "top_secret_dishes_t5",
]


MD_COLUMNS = [
    "id",
    "宝可梦",
    "属性",
    "阶段",
    "总和",
    "体力上限",
    "树果",
    "耐心",
    "好评线",
    "中评线",
    "推荐职责",
    "厨师/服务",
    "偏好标签",
    "T1推荐菜",
    "T3推荐菜",
    "普通全菜推荐",
]


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate current runtime Pokemon species summary tables.")
    parser.add_argument("--check", action="store_true", help="Fail if generated docs are stale.")
    args = parser.parse_args()
    rows = [_row_for_species(species) for species in pokemon_catalog.list_species()]
    csv_text = _render_csv(rows)
    markdown_text = _render_markdown(rows)
    if args.check:
        stale = []
        if not CSV_PATH.exists() or CSV_PATH.read_text(encoding="utf-8") != csv_text:
            stale.append(CSV_PATH.relative_to(REPO_DIR))
        if not MD_PATH.exists() or MD_PATH.read_text(encoding="utf-8") != markdown_text:
            stale.append(MD_PATH.relative_to(REPO_DIR))
        if stale:
            print("stale generated files:")
            for path in stale:
                print(f"  {path}")
            print("run: cd server && ./.venv/bin/python scripts/generate_pokemon_summary.py")
            return 1
        print("pokemon summary tables are up to date")
        return 0
    _write_text(CSV_PATH, csv_text)
    _write_text(MD_PATH, markdown_text)
    print(f"wrote {CSV_PATH.relative_to(REPO_DIR)}")
    print(f"wrote {MD_PATH.relative_to(REPO_DIR)}")
    return 0


def _row_for_species(species: Any) -> dict[str, str]:
    difficulty = customer_difficulty.build_customer_difficulty(species)
    chef_score, waiter_score = pokemon_bonds.staff_role_scores(species)
    chef_efficiency = pokemon_species_stats.staff_role_efficiency(chef_score)
    waiter_efficiency = pokemon_species_stats.staff_role_efficiency(waiter_score)
    preferred_tags = sorted(dish_economy.preferred_tags_for_species(species))
    bulk_stat = max(int(species.defense), int(species.special_defense))
    offense_stat = max(int(species.attack), int(species.special_attack))
    row = {
        "id": species.id,
        "name_cn": species.name_cn,
        "name_en": species.name_en,
        "type1": species.type1,
        "type2": species.type2 or "",
        "types": "/".join(species.types or []),
        "stage": str(species.stage),
        "is_special": "Y" if species.is_special else "N",
        "p_stage_id": species.p_stage_id or "",
        "n_stage_ids": "/".join(species.n_stage_ids or []),
        "hp": str(species.hp),
        "max_stamina": str(pokemon_progress.pokemon_max_stamina(species)),
        "attack": str(species.attack),
        "defense": str(species.defense),
        "special_attack": str(species.special_attack),
        "special_defense": str(species.special_defense),
        "speed": str(species.speed),
        "base_stat_total": str(species.base_stat_total),
        "affection_max": str(species.affection_max),
        "affection_full_days": f"{species.affection_full_days_min}-{species.affection_full_days_max}",
        "recruitment_action": species.recruitment_action,
        "recruitment_requires_species_id": species.recruitment_requires_species_id or "",
        "payment_berry": pokemon_progress.STAGE_BERRY.get(species.stage, "橙橙果"),
        "bulk_stat": str(bulk_stat),
        "offense_stat": str(offense_stat),
        "patience_seconds": f"{difficulty.patience_seconds:.2f}",
        "rating_green_threshold": f"{difficulty.rating_green_threshold:.4f}",
        "rating_yellow_threshold": f"{difficulty.rating_yellow_threshold:.4f}",
        "chef_score": f"{chef_score:.1f}",
        "waiter_score": f"{waiter_score:.1f}",
        "chef_efficiency": f"{chef_efficiency:.4f}",
        "waiter_efficiency": f"{waiter_efficiency:.4f}",
        "recommended_staff_role": pokemon_bonds.recommended_staff_role(species),
        "preferred_tags": "/".join(preferred_tags),
        "top_dishes_t1": _format_ranked_dishes(species, max_tier=1),
        "top_dishes_t3": _format_ranked_dishes(species, max_tier=3),
        "top_dishes_t4_orderable": _format_ranked_dishes(species, max_tier=4),
        "top_secret_dishes_t5": _format_ranked_dishes(species, max_tier=5, only_secret=True),
    }
    return row


def _render_csv(rows: list[dict[str, str]]) -> str:
    handle = io.StringIO(newline="")
    writer = csv.DictWriter(handle, fieldnames=CSV_COLUMNS, lineterminator="\n")
    writer.writeheader()
    writer.writerows(rows)
    return handle.getvalue()


def _render_markdown(rows: list[dict[str, str]]) -> str:
    lines = [
        "# 宝可梦当前实际数据总表",
        "",
        "> 自动生成文件，请勿手工编辑。生成命令：`cd server && ./.venv/bin/python scripts/generate_pokemon_summary.py`。",
        "> 数据来自当前后端运行时 helper：`pokemon_catalog`、`pokemon_bonds`、`customer_difficulty`、`dish_economy`、`pokemon_progress.STAGE_BERRY`，不是从旧文档手抄。",
        "",
        "## 字段说明",
        "",
        "- `耐心/好评线/中评线`：P5-5j 当前公式输出；好评线和中评线为剩余耐心比例。",
        "- `体力上限`：P5-5k 当前公式输出，取当前 species HP 派生。",
        "- `推荐职责/厨师/服务`：当前员工推荐分和实际任务效率输出；效率限制在 0.8x-1.2x。",
        "- `T1推荐菜/T3推荐菜/普通全菜推荐`：当前菜品偏好 helper 按 affinity 排序得到；普通全菜不含秘传调味料菜。",
        "- `top_secret_dishes_t5` 只在 CSV 中输出，用于后续 P5-5l 秘传菜参考。",
        "",
        "## 总表",
        "",
        "| " + " | ".join(MD_COLUMNS) + " |",
        "| " + " | ".join("---" for _ in MD_COLUMNS) + " |",
    ]
    for row in rows:
        md_row = [
            row["id"],
            row["name_cn"],
            row["types"],
            row["stage"],
            row["base_stat_total"],
            row["max_stamina"],
            row["payment_berry"],
            _trim_number(row["patience_seconds"]),
            _percent(row["rating_green_threshold"]),
            _percent(row["rating_yellow_threshold"]),
            _role_name(row["recommended_staff_role"]),
            f"{row['chef_score']}({float(row['chef_efficiency']):.2f}x)/{row['waiter_score']}({float(row['waiter_efficiency']):.2f}x)",
            row["preferred_tags"],
            _short_dish_list(row["top_dishes_t1"]),
            _short_dish_list(row["top_dishes_t3"]),
            _short_dish_list(row["top_dishes_t4_orderable"]),
        ]
        lines.append("| " + " | ".join(_escape_md(item) for item in md_row) + " |")
    lines.append("")
    return "\n".join(lines)


def _write_text(path: Path, value: str) -> None:
    path.write_text(value, encoding="utf-8")


def _format_ranked_dishes(
    species: Any,
    *,
    max_tier: int,
    limit: int = 5,
    only_secret: bool = False,
) -> str:
    dishes: list[tuple[str, str]] = []
    if only_secret:
        for dish_id, display_name in dish_catalog.DISHES_BY_TIER.get(5, []):
            if dish_catalog.dish_has_secret_ingredient(dish_id):
                dishes.append((dish_id, display_name))
    else:
        for tier in range(1, max(1, min(5, int(max_tier))) + 1):
            dishes.extend(dish_catalog.orderable_dishes_for_tier(tier))
    ranked = sorted(
        dishes,
        key=lambda item: (
            -dish_economy.species_dish_affinity(species, item[0], max_tier=max_tier),
            -(dish_catalog.dish_tier(item[0]) or 1),
            item[0],
        ),
    )
    result = []
    for dish_id, display_name in ranked[:limit]:
        score = dish_economy.species_dish_affinity(species, dish_id, max_tier=max_tier)
        result.append(f"{display_name}({dish_id}:{score:.1f})")
    return "; ".join(result)


def _short_dish_list(value: str) -> str:
    parts = [item.split(":", 1)[0] + ")" if ":" in item else item for item in value.split("; ") if item]
    return "；".join(parts[:3])


def _percent(value: str) -> str:
    return f"{float(value) * 100:.0f}%"


def _trim_number(value: str) -> str:
    return f"{float(value):.1f}s"


def _role_name(value: str) -> str:
    return "厨师" if value == "chef" else "服务生"


def _escape_md(value: str) -> str:
    return str(value).replace("|", "\\|")


if __name__ == "__main__":
    raise SystemExit(main())
