#!/usr/bin/env python3
"""Fetch Pokemon Picnic ingredient sprites from 52Poke's MediaWiki API.

The mapping is intentionally explicit. Several ingredients exist in more than one
generation, and choosing an image by fuzzy search can silently select the wrong
sprite. The API is used to resolve each File title through ``imageinfo``; page
thumbnails are never downloaded.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import os
import re
import struct
import sys
import tempfile
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable


API_URL = "https://wiki.52poke.com/api.php"
SITE_URL = "https://wiki.52poke.com"
USER_AGENT = "PokemonPicnic-ingredient-fetcher/1.0 (non-commercial fan project)"

REPO_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT_DIR = REPO_ROOT / "unity-client/Assets/Resources/Ingredients"
DEFAULT_MANIFEST = REPO_ROOT / "docs/third-party-assets/52poke-ingredient-sprites.json"
CATALOG_PATH = (
    REPO_ROOT
    / "unity-client/Assets/_Project/Scripts/Data/IngredientCatalog.cs"
)

INGREDIENT_PAGE = "食材"
PICNIC_PAGE = "野餐道具"


@dataclass(frozen=True)
class AssetSpec:
    game_key: str
    wiki_name: str
    generation: str
    source_page: str
    mapping_kind: str = "exact"

    @property
    def file_title(self) -> str:
        suffix = "_SV_Sprite.png" if self.generation == "SV" else "_Sprite.png"
        return f"File:Bag_{self.wiki_name}{suffix}"

    @property
    def output_name(self) -> str:
        return f"ingredient_{self.game_key}.png"


def swsh(game_key: str, wiki_name: str | None = None) -> AssetSpec:
    return AssetSpec(
        game_key,
        wiki_name or game_key,
        "SWSH",
        INGREDIENT_PAGE,
        "name_alias" if wiki_name else "exact",
    )


def sv_food(game_key: str, wiki_name: str | None = None) -> AssetSpec:
    return AssetSpec(
        game_key,
        wiki_name or game_key,
        "SV",
        INGREDIENT_PAGE,
        "name_alias" if wiki_name else "exact",
    )


def sv_picnic(game_key: str, wiki_name: str | None = None) -> AssetSpec:
    return AssetSpec(
        game_key,
        wiki_name or game_key,
        "SV",
        PICNIC_PAGE,
        "name_alias" if wiki_name else "exact",
    )


# Keep this in IngredientCatalog.Buyable order. Names on the right are the exact
# 52Poke file-name labels, including the project's intentional aliases.
ASSETS: tuple[AssetSpec, ...] = (
    swsh("吐司面包"),
    swsh("即食肉排"),
    swsh("鲜鲜奶油"),
    sv_food("煎培根"),
    swsh("袋装土豆"),
    sv_picnic("盐"),
    sv_food("生菜"),
    sv_picnic("胡椒"),
    swsh("水煮蛋"),
    sv_picnic("黄油"),
    sv_picnic("橄榄油"),
    sv_picnic("酸奶"),
    swsh("特选苹果"),
    sv_picnic("莓果酱"),
    swsh("豆子罐头"),
    swsh("袋装果实"),
    sv_food("面条"),
    # The project uses the healing-item icon and Wiki name as its water ingredient.
    AssetSpec("美味之水", "美味之水", "SV", "美味之水", "semantic_substitute"),
    sv_food("烘蛋"),
    swsh("袋装蔬菜"),
    sv_food("芝士片"),
    sv_picnic("番茄酱"),
    swsh("通心粉"),
    swsh("即食面"),
    sv_food("煎辣香肠"),
    sv_food("番茄片"),
    sv_food("洋葱片"),
    swsh("袋装蕈菇"),
    sv_food("草莓片"),
    sv_food("香蕉片"),
    sv_food("奇异果片"),
    sv_picnic("蛋黄酱"),
    sv_picnic("辣酱"),
    sv_picnic("鲜奶油"),
    sv_food("火腿片"),
    sv_food("牛油果"),
    sv_food("土豆沙拉"),
    sv_food("米饭"),
    swsh("粗绞肉香肠"),
    swsh("即食咖喱"),
    swsh("粗枝大葱"),
    sv_food("烟熏鱼片"),
    sv_food("酸黄瓜片"),
    sv_picnic("黄芥末酱"),
    sv_food("汉堡排"),
    sv_food("毛崖蟹棒"),
    sv_food("小辣椒"),
    sv_picnic("奶油芝士"),
    sv_food("小黄瓜片"),
    sv_picnic("醋"),
    sv_picnic("花生酱"),
    swsh("细骨"),
    swsh("烟熏尾巴"),
    sv_food("红洋葱"),
    swsh("巴哈罐头"),
    swsh("饱伯罐头"),
    sv_food("苹果片"),
    swsh("超极粉"),
    sv_picnic("秘传：咸味料"),
    sv_picnic("秘传：甜味料"),
    sv_picnic("秘传：酸味料"),
    sv_picnic("秘传：辣味料"),
    sv_picnic("秘传：苦味料"),
)


class FetchError(RuntimeError):
    pass


def api_request(params: dict[str, str]) -> dict:
    query = {"format": "json", "formatversion": "2", **params}
    url = f"{API_URL}?{urllib.parse.urlencode(query)}"
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return json.load(response)
    except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as exc:
        raise FetchError(f"MediaWiki API request failed: {exc}") from exc


def chunks(values: tuple[AssetSpec, ...], size: int) -> Iterable[tuple[AssetSpec, ...]]:
    for offset in range(0, len(values), size):
        yield values[offset : offset + size]


def resolve_imageinfo() -> dict[str, dict]:
    resolved: dict[str, dict] = {}
    for batch in chunks(ASSETS, 25):
        result = api_request(
            {
                "action": "query",
                "prop": "imageinfo",
                "iiprop": "url|size|sha1|mime|timestamp",
                "titles": "|".join(spec.file_title for spec in batch),
            }
        )
        query = result.get("query", {})
        normalized = {
            item["to"]: item["from"] for item in query.get("normalized", [])
        }
        for page in query.get("pages", []):
            response_title = page.get("title", "")
            requested_title = normalized.get(response_title, response_title)
            if page.get("missing") or not page.get("imageinfo"):
                raise FetchError(f"52Poke file is missing: {requested_title}")
            resolved[requested_title] = page["imageinfo"][0]

    missing = [spec.file_title for spec in ASSETS if spec.file_title not in resolved]
    if missing:
        raise FetchError("API omitted imageinfo for: " + ", ".join(missing))
    return resolved


def download(url: str) -> tuple[bytes, str]:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            return response.read(), response.headers.get_content_type()
    except (urllib.error.URLError, TimeoutError) as exc:
        raise FetchError(f"Image download failed for {url}: {exc}") from exc


def png_dimensions(data: bytes) -> tuple[int, int, bool]:
    signature = b"\x89PNG\r\n\x1a\n"
    if not data.startswith(signature) or len(data) < 33:
        raise FetchError("response is not a complete PNG")
    if data[12:16] != b"IHDR":
        raise FetchError("PNG does not start with an IHDR chunk")

    width, height, bit_depth, color_type = struct.unpack(">IIBB", data[16:26])
    if width <= 0 or height <= 0 or width > 4096 or height > 4096:
        raise FetchError(f"invalid PNG dimensions: {width}x{height}")
    if bit_depth not in (1, 2, 4, 8, 16):
        raise FetchError(f"invalid PNG bit depth: {bit_depth}")

    # RGBA/greyscale-alpha carry alpha directly; indexed/RGB images may use tRNS.
    has_alpha = color_type in (4, 6) or b"tRNS" in data
    return width, height, has_alpha


def read_buyable_keys() -> list[str]:
    source = CATALOG_PATH.read_text(encoding="utf-8")
    match = re.search(
        r"public static readonly string\[\] Buyable\s*=\s*new\[\]\s*\{(.*?)\};",
        source,
        flags=re.DOTALL,
    )
    if not match:
        raise FetchError(f"Cannot locate IngredientCatalog.Buyable in {CATALOG_PATH}")
    return re.findall(r'"([^"]+)"', match.group(1))


def validate_mapping() -> None:
    mapped = [spec.game_key for spec in ASSETS]
    catalog = read_buyable_keys()
    if len(mapped) != len(set(mapped)):
        raise FetchError("The sprite mapping contains duplicate game keys")
    if mapped != catalog:
        missing = [key for key in catalog if key not in mapped]
        extra = [key for key in mapped if key not in catalog]
        raise FetchError(
            "Sprite mapping no longer matches IngredientCatalog.Buyable order; "
            f"missing={missing}, extra={extra}"
        )


def verify_local(output_dir: Path) -> None:
    failures: list[str] = []
    expected_paths = {output_dir / spec.output_name for spec in ASSETS}
    for spec in ASSETS:
        path = output_dir / spec.output_name
        try:
            data = path.read_bytes()
            width, height, has_alpha = png_dimensions(data)
            if not has_alpha:
                raise FetchError("PNG has no alpha channel or tRNS chunk")
            print(f"OK {spec.game_key}: {width}x{height} {path}")
        except (OSError, FetchError) as exc:
            failures.append(f"{spec.game_key}: {exc}")

    unexpected = sorted(output_dir.glob("ingredient_*.png")) if output_dir.exists() else []
    unexpected = [path for path in unexpected if path not in expected_paths]
    if unexpected:
        failures.append(
            "unexpected ingredient PNG files: " + ", ".join(str(path) for path in unexpected)
        )
    if failures:
        raise FetchError("Local verification failed:\n  " + "\n  ".join(failures))


def fetch_assets(output_dir: Path, manifest_path: Path, overwrite: bool) -> None:
    existing = [output_dir / spec.output_name for spec in ASSETS]
    existing = [path for path in existing if path.exists()]
    if existing and not overwrite:
        raise FetchError(
            "Refusing to overwrite existing assets; pass --overwrite after review: "
            + ", ".join(str(path) for path in existing[:3])
            + (" ..." if len(existing) > 3 else "")
        )

    imageinfo = resolve_imageinfo()
    output_dir.parent.mkdir(parents=True, exist_ok=True)
    manifest_path.parent.mkdir(parents=True, exist_ok=True)
    records: list[dict] = []

    with tempfile.TemporaryDirectory(
        prefix="ingredient-sprites-", dir=output_dir.parent
    ) as temporary:
        temporary_dir = Path(temporary)
        for index, spec in enumerate(ASSETS, start=1):
            target = output_dir / spec.output_name
            info = imageinfo[spec.file_title]
            original_url = urllib.parse.urljoin(SITE_URL, info["url"])
            data, content_type = download(original_url)
            width, height, has_alpha = png_dimensions(data)
            if info.get("mime") != "image/png":
                raise FetchError(f"API reports non-PNG MIME for {spec.file_title}")
            if content_type not in ("image/png", "application/octet-stream"):
                raise FetchError(
                    f"HTTP response is not PNG for {spec.file_title}: {content_type}"
                )
            if (width, height) != (info.get("width"), info.get("height")):
                raise FetchError(
                    f"PNG/API size mismatch for {spec.file_title}: "
                    f"{width}x{height} vs {info.get('width')}x{info.get('height')}"
                )
            if not has_alpha:
                raise FetchError(f"PNG has no transparency data: {spec.file_title}")

            (temporary_dir / spec.output_name).write_bytes(data)
            source_page_url = f"{SITE_URL}/wiki/{urllib.parse.quote(spec.source_page)}"
            records.append(
                {
                    "game_key": spec.game_key,
                    "wiki_name": spec.wiki_name,
                    "generation": spec.generation,
                    "mapping_kind": spec.mapping_kind,
                    "source_page": source_page_url,
                    "wiki_file_title": spec.file_title,
                    "file_description_url": info.get("descriptionurl"),
                    "original_png_url": original_url,
                    "wiki_sha1": info.get("sha1"),
                    "wiki_timestamp": info.get("timestamp"),
                    "mime": info.get("mime"),
                    "width": width,
                    "height": height,
                    "has_transparency": has_alpha,
                    "output": display_path(target),
                }
            )
            print(f"[{index:02d}/{len(ASSETS)}] {spec.game_key}: {width}x{height}")

        output_dir.mkdir(parents=True, exist_ok=True)
        for spec in ASSETS:
            os.replace(temporary_dir / spec.output_name, output_dir / spec.output_name)

    manifest = {
        "schema_version": 1,
        "generated_at_utc": dt.datetime.now(dt.timezone.utc).isoformat(),
        "source_site": SITE_URL,
        "mediawiki_api": API_URL,
        "usage_note": (
            "Pokemon game images; retained for a free non-commercial fan project. "
            "52Poke's page license does not grant redistribution rights to game art."
        ),
        "assets": records,
    }
    manifest_path.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8"
    )
    print(f"Wrote {len(records)} sprites to {output_dir}")
    print(f"Wrote source manifest to {manifest_path}")


def print_mapping() -> None:
    for spec in ASSETS:
        print(f"{spec.game_key}\t{spec.file_title}\t{spec.source_page}")


def display_path(path: Path) -> str:
    try:
        return path.relative_to(REPO_ROOT).as_posix()
    except ValueError:
        return str(path)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR)
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST)
    parser.add_argument(
        "--overwrite", action="store_true", help="replace already-downloaded PNG files"
    )
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument(
        "--list", action="store_true", help="print the mapping without network access"
    )
    mode.add_argument(
        "--verify-local",
        action="store_true",
        help="validate existing PNG files without network access",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    try:
        validate_mapping()
        if args.list:
            print_mapping()
        elif args.verify_local:
            verify_local(args.output_dir.resolve())
        else:
            fetch_assets(
                args.output_dir.resolve(), args.manifest.resolve(), args.overwrite
            )
        return 0
    except FetchError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
