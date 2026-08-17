#!/usr/bin/env python3
"""Fetch Pokemon Picnic berry sprites from 52Poke's MediaWiki API.

The project uses the 160x160 Scarlet/Violet bag sprites for its ten berry
inventory keys. File titles are mapped explicitly so an upstream page edit or
search result cannot silently select a different generation's art.
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import http.client
import json
import os
import re
import shutil
import struct
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass
from pathlib import Path
from typing import Iterable


API_URL = "https://wiki.52poke.com/api.php"
SITE_URL = "https://wiki.52poke.com"
USER_AGENT = "PokemonPicnic-berry-fetcher/1.0 (non-commercial fan project)"

REPO_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT_DIR = REPO_ROOT / "unity-client/Assets/Resources/Berries"
DEFAULT_MANIFEST = REPO_ROOT / "docs/third-party-assets/52poke-berry-sprites.json"
CATALOG_PATH = REPO_ROOT / "unity-client/Assets/_Project/Scripts/Data/BerryCatalog.cs"
SOURCE_PAGE = "树果"
EXPECTED_SIZE = (160, 160)
NETWORK_ATTEMPTS = 3


@dataclass(frozen=True)
class AssetSpec:
    game_key: str
    wiki_name: str

    @property
    def file_title(self) -> str:
        return f"File:Bag_{self.wiki_name}_SV_Sprite.png"

    @property
    def output_name(self) -> str:
        return f"berry_{self.game_key}.png"


# Keep this in BerryCatalog.Prices order. These are exact 52Poke file labels.
ASSETS: tuple[AssetSpec, ...] = (
    AssetSpec("橙橙果", "橙橙果"),
    AssetSpec("苹野果", "苹野果"),
    AssetSpec("樱子果", "樱子果"),
    AssetSpec("零余果", "零余果"),
    AssetSpec("桃桃果", "桃桃果"),
    AssetSpec("莓莓果", "莓莓果"),
    AssetSpec("利木果", "利木果"),
    AssetSpec("柿仔果", "柿仔果"),
    AssetSpec("木子果", "木子果"),
    AssetSpec("文柚果", "文柚果"),
)


class FetchError(RuntimeError):
    pass


def api_request(params: dict[str, str]) -> dict:
    query = {"format": "json", "formatversion": "2", **params}
    url = f"{API_URL}?{urllib.parse.urlencode(query)}"
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    for attempt in range(1, NETWORK_ATTEMPTS + 1):
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                return json.load(response)
        except (
            urllib.error.URLError,
            TimeoutError,
            http.client.HTTPException,
            json.JSONDecodeError,
            OSError,
        ) as exc:
            if attempt == NETWORK_ATTEMPTS:
                raise FetchError(f"MediaWiki API request failed: {exc}") from exc
            time.sleep(0.5 * attempt)
    raise AssertionError("unreachable")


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
    for attempt in range(1, NETWORK_ATTEMPTS + 1):
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                return response.read(), response.headers.get_content_type()
        except (
            urllib.error.URLError,
            TimeoutError,
            http.client.HTTPException,
            OSError,
        ) as exc:
            if attempt == NETWORK_ATTEMPTS:
                raise FetchError(f"Image download failed for {url}: {exc}") from exc
            time.sleep(0.5 * attempt)
    raise AssertionError("unreachable")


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

    # RGBA/greyscale-alpha carry alpha directly; indexed/RGB may use tRNS.
    has_alpha = color_type in (4, 6) or b"tRNS" in data
    return width, height, has_alpha


def read_catalog_keys() -> list[str]:
    source = CATALOG_PATH.read_text(encoding="utf-8")
    match = re.search(
        r"Prices\s*=\s*new\(\)\s*\{(.*?)\};",
        source,
        flags=re.DOTALL,
    )
    if not match:
        raise FetchError(f"Cannot locate BerryCatalog.Prices in {CATALOG_PATH}")
    return re.findall(r'\{\s*"([^"]+)"\s*,', match.group(1))


def validate_mapping() -> None:
    mapped = [spec.game_key for spec in ASSETS]
    catalog = read_catalog_keys()
    if len(mapped) != len(set(mapped)):
        raise FetchError("The sprite mapping contains duplicate game keys")
    if mapped != catalog:
        missing = [key for key in catalog if key not in mapped]
        extra = [key for key in mapped if key not in catalog]
        raise FetchError(
            "Sprite mapping no longer matches BerryCatalog.Prices order; "
            f"missing={missing}, extra={extra}"
        )


def validate_png(data: bytes, label: str) -> tuple[int, int, bool]:
    width, height, has_alpha = png_dimensions(data)
    if (width, height) != EXPECTED_SIZE:
        raise FetchError(
            f"{label} is {width}x{height}; expected {EXPECTED_SIZE[0]}x{EXPECTED_SIZE[1]}"
        )
    if not has_alpha:
        raise FetchError(f"{label} has no alpha channel or tRNS chunk")
    return width, height, has_alpha


def read_manifest_hashes(manifest_path: Path) -> dict[str, str]:
    try:
        manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    except (OSError, UnicodeError, json.JSONDecodeError) as exc:
        raise FetchError(f"Cannot read a valid source manifest at {manifest_path}: {exc}") from exc

    if not isinstance(manifest, dict) or manifest.get("schema_version") != 1:
        raise FetchError(f"Invalid source manifest schema at {manifest_path}")
    if manifest.get("source_site") != SITE_URL or manifest.get("mediawiki_api") != API_URL:
        raise FetchError(f"Unexpected source site in manifest at {manifest_path}")

    records = manifest.get("assets")
    if not isinstance(records, list):
        raise FetchError(f"Manifest assets must be a list at {manifest_path}")

    expected_by_key = {spec.game_key: spec for spec in ASSETS}
    source_page_url = f"{SITE_URL}/wiki/{urllib.parse.quote(SOURCE_PAGE)}"
    hashes: dict[str, str] = {}
    for index, record in enumerate(records):
        if not isinstance(record, dict):
            raise FetchError(f"Manifest asset #{index + 1} is not an object")
        key = record.get("game_key")
        if not isinstance(key, str) or key not in expected_by_key:
            raise FetchError(f"Manifest contains an unexpected game key: {key!r}")
        if key in hashes:
            raise FetchError(f"Manifest contains a duplicate game key: {key}")

        spec = expected_by_key[key]
        expected_fields = {
            "wiki_name": spec.wiki_name,
            "generation": "SV",
            "mapping_kind": "exact",
            "source_page": source_page_url,
            "wiki_file_title": spec.file_title,
            "mime": "image/png",
            "width": EXPECTED_SIZE[0],
            "height": EXPECTED_SIZE[1],
            "has_transparency": True,
        }
        for field, expected in expected_fields.items():
            if record.get(field) != expected:
                raise FetchError(
                    f"Manifest field mismatch for {key}.{field}: "
                    f"{record.get(field)!r} != {expected!r}"
                )

        wiki_sha1 = record.get("wiki_sha1")
        if not isinstance(wiki_sha1, str) or not re.fullmatch(r"[0-9a-f]{40}", wiki_sha1):
            raise FetchError(f"Manifest has an invalid Wiki SHA-1 for {key}")
        hashes[key] = wiki_sha1

    expected_keys = set(expected_by_key)
    actual_keys = set(hashes)
    if actual_keys != expected_keys or len(records) != len(ASSETS):
        missing = sorted(expected_keys - actual_keys)
        extra = sorted(actual_keys - expected_keys)
        raise FetchError(
            "Manifest does not cover exactly the berry catalog; "
            f"missing={missing}, extra={extra}, records={len(records)}"
        )
    return hashes


def verify_local(output_dir: Path, manifest_path: Path) -> None:
    manifest_hashes = read_manifest_hashes(manifest_path)
    failures: list[str] = []
    expected_paths = {output_dir / spec.output_name for spec in ASSETS}
    for spec in ASSETS:
        path = output_dir / spec.output_name
        try:
            data = path.read_bytes()
            width, height, _ = validate_png(data, str(path))
            actual_sha1 = hashlib.sha1(data).hexdigest()
            expected_sha1 = manifest_hashes[spec.game_key]
            if actual_sha1 != expected_sha1:
                raise FetchError(
                    f"SHA-1 mismatch: {actual_sha1} != manifest {expected_sha1}"
                )
            print(f"OK {spec.game_key}: {width}x{height} {path}")
        except (OSError, FetchError) as exc:
            failures.append(f"{spec.game_key}: {exc}")

    unexpected = sorted(output_dir.glob("berry_*.png")) if output_dir.exists() else []
    unexpected = [path for path in unexpected if path not in expected_paths]
    if unexpected:
        failures.append(
            "unexpected berry PNG files: " + ", ".join(str(path) for path in unexpected)
        )
    if failures:
        raise FetchError("Local verification failed:\n  " + "\n  ".join(failures))


def commit_bundle(
    output_dir: Path,
    manifest_path: Path,
    staged_assets_dir: Path,
    staged_manifest_path: Path,
    asset_backup_dir: Path,
    manifest_backup_path: Path,
) -> None:
    """Commit the expected PNGs and manifest, restoring originals on OSError."""
    asset_backups: dict[Path, Path] = {}
    committed_assets: list[Path] = []
    manifest_backed_up = False
    manifest_committed = False

    try:
        asset_backup_dir.mkdir(parents=True, exist_ok=True)
        for spec in ASSETS:
            target = output_dir / spec.output_name
            backup = asset_backup_dir / spec.output_name
            try:
                shutil.copy2(target, backup)
            except FileNotFoundError:
                pass
            else:
                asset_backups[target] = backup

        try:
            shutil.copy2(manifest_path, manifest_backup_path)
        except FileNotFoundError:
            pass
        else:
            manifest_backed_up = True

        for spec in ASSETS:
            target = output_dir / spec.output_name
            os.replace(staged_assets_dir / spec.output_name, target)
            committed_assets.append(target)

        os.replace(staged_manifest_path, manifest_path)
        manifest_committed = True
    except OSError as exc:
        rollback_errors: list[str] = []

        if manifest_backed_up:
            try:
                os.replace(manifest_backup_path, manifest_path)
            except OSError as rollback_exc:
                rollback_errors.append(f"manifest: {rollback_exc}")
        elif manifest_committed:
            try:
                manifest_path.unlink(missing_ok=True)
            except OSError as rollback_exc:
                rollback_errors.append(f"new manifest: {rollback_exc}")

        for target, backup in reversed(list(asset_backups.items())):
            try:
                os.replace(backup, target)
            except OSError as rollback_exc:
                rollback_errors.append(f"{target}: {rollback_exc}")

        for target in reversed(committed_assets):
            if target in asset_backups:
                continue
            try:
                target.unlink(missing_ok=True)
            except OSError as rollback_exc:
                rollback_errors.append(f"new asset {target}: {rollback_exc}")

        if rollback_errors:
            raise FetchError(
                f"Bundle commit failed: {exc}; rollback was incomplete: "
                + "; ".join(rollback_errors)
            ) from exc
        raise FetchError(f"Bundle commit failed and was rolled back: {exc}") from exc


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
        prefix="berry-sprites-", dir=output_dir.parent
    ) as asset_temporary, tempfile.TemporaryDirectory(
        prefix="berry-manifest-", dir=manifest_path.parent
    ) as manifest_temporary:
        asset_workspace = Path(asset_temporary)
        staged_assets_dir = asset_workspace / "staged"
        asset_backup_dir = asset_workspace / "backup"
        staged_assets_dir.mkdir()
        manifest_workspace = Path(manifest_temporary)
        staged_manifest_path = manifest_workspace / "staged.json"
        manifest_backup_path = manifest_workspace / "backup.json"

        for index, spec in enumerate(ASSETS, start=1):
            target = output_dir / spec.output_name
            info = imageinfo[spec.file_title]
            original_url = urllib.parse.urljoin(SITE_URL, info["url"])
            data, content_type = download(original_url)
            width, height, has_alpha = validate_png(data, spec.file_title)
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
            downloaded_sha1 = hashlib.sha1(data).hexdigest()
            if downloaded_sha1 != info.get("sha1"):
                raise FetchError(
                    f"PNG/API SHA-1 mismatch for {spec.file_title}: "
                    f"{downloaded_sha1} vs {info.get('sha1')}"
                )

            (staged_assets_dir / spec.output_name).write_bytes(data)
            source_page_url = f"{SITE_URL}/wiki/{urllib.parse.quote(SOURCE_PAGE)}"
            records.append(
                {
                    "game_key": spec.game_key,
                    "wiki_name": spec.wiki_name,
                    "generation": "SV",
                    "mapping_kind": "exact",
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
        staged_manifest_path.write_text(
            json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )

        output_dir.mkdir(parents=True, exist_ok=True)
        commit_bundle(
            output_dir,
            manifest_path,
            staged_assets_dir,
            staged_manifest_path,
            asset_backup_dir,
            manifest_backup_path,
        )

    print(f"Wrote {len(records)} sprites to {output_dir}")
    print(f"Wrote source manifest to {manifest_path}")


def print_mapping() -> None:
    for spec in ASSETS:
        print(f"{spec.game_key}\t{spec.file_title}\t{SOURCE_PAGE}")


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
            verify_local(args.output_dir.resolve(), args.manifest.resolve())
        else:
            fetch_assets(
                args.output_dir.resolve(), args.manifest.resolve(), args.overwrite
            )
        return 0
    except (FetchError, OSError) as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
