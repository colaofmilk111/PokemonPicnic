#!/usr/bin/env python3
"""P5-5e/P5-5c business chunk concurrency and simulator checks.

The script prepares isolated test players directly in MySQL, then exercises the
public HTTP API with concurrent requests. It uses only Python's standard
library for HTTP/concurrency so it can run in the local server venv without
extra dependencies.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import copy
import json
import sys
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any
from urllib import error, request

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from sqlalchemy import delete, select  # noqa: E402

from app.core.security import hash_password  # noqa: E402
from app.database import SessionLocal  # noqa: E402
from app.models.account import Account  # noqa: E402
from app.models.business_session import PlayerBusinessChunk, PlayerBusinessSession  # noqa: E402
from app.models.customer_visit import PlayerCustomerVisit  # noqa: E402
from app.models.player import Player  # noqa: E402
from app.models.player_pokemon import PlayerPokedexSpecies, PlayerPokemon, PlayerSpeciesAffection  # noqa: E402
from app.services import dish_catalog, login_sessions, pokemon_progress  # noqa: E402


class CheckFailed(RuntimeError):
    pass


@dataclass
class ApiResponse:
    status: int
    body: dict[str, Any] | list[Any] | str | None

    @property
    def ok(self) -> bool:
        return 200 <= self.status < 300

    def detail(self) -> str:
        if isinstance(self.body, dict):
            return str(self.body.get("detail") or self.body)
        return str(self.body)


@dataclass
class TestPlayer:
    id: int
    username: str
    token: str


def main() -> int:
    parser = argparse.ArgumentParser(description="Run P5-5e-2 business concurrency checks.")
    parser.add_argument("--base-url", default="http://127.0.0.1:8000/api/v1")
    parser.add_argument("--workers", type=int, default=8, help="Concurrent client requests per case.")
    parser.add_argument(
        "--case",
        choices=("all", "same-chunk", "different-chunk", "chunk-finish", "legacy-guards", "simulator"),
        default="all",
    )
    parser.add_argument("--keep-data", action="store_true", help="Do not delete generated test players.")
    args = parser.parse_args()

    runner = Runner(args.base_url.rstrip("/"), max(2, args.workers), keep_data=args.keep_data)
    cases = {
        "same-chunk": runner.case_same_chunk_concurrency,
        "different-chunk": runner.case_different_chunk_concurrency,
        "chunk-finish": runner.case_chunk_finish_concurrency,
        "legacy-guards": runner.case_legacy_guard_concurrency,
        "simulator": runner.case_simulator_validation,
    }
    selected = cases.values() if args.case == "all" else (cases[args.case],)
    try:
        for fn in selected:
            fn()
    except CheckFailed as exc:
        print(f"[FAIL] {exc}", file=sys.stderr)
        return 1
    print("[PASS] business concurrency checks completed")
    return 0


class Runner:
    def __init__(self, base_url: str, workers: int, *, keep_data: bool) -> None:
        self.base_url = base_url
        self.workers = workers
        self.keep_data = keep_data
        self.created_player_ids: list[int] = []

    def case_same_chunk_concurrency(self) -> None:
        print("[case] same chunk concurrent replay")
        player = self.prepare_player("same")
        try:
            session = self.start_business(player)
            payload = self.build_served_chunk(session)
            before = self.player_state(player.id)
            responses = self.concurrent_posts("/game/business/chunk", player.token, [payload] * self.workers)
            accepted = [r for r in responses if r.status == 200]
            self.require(
                len(accepted) == self.workers,
                f"same chunk expected all 200, got {self.response_details(responses)}",
            )
            self.require(
                {json.dumps(r.body.get("customer_settlements") or [], ensure_ascii=False, sort_keys=True) for r in accepted}
                == {json.dumps(accepted[0].body.get("customer_settlements") or [], ensure_ascii=False, sort_keys=True)},
                "same chunk idempotent responses returned different customer_settlements",
            )
            self.assert_single_chunk_and_assets_once(player.id, session["session_id"], before, accepted[0].body)
        finally:
            self.cleanup_player(player.id)

    def case_different_chunk_concurrency(self) -> None:
        print("[case] different same-index chunk conflict")
        player = self.prepare_player("different")
        try:
            session = self.start_business(player)
            base_payload = self.build_served_chunk(session)
            variant = copy.deepcopy(base_payload)
            variant["cooked_dishes"][0]["cooked_game_hour"] = round(
                float(variant["cooked_dishes"][0]["cooked_game_hour"]) + 0.05,
                4,
            )
            before = self.player_state(player.id)
            responses = self.concurrent_posts(
                "/game/business/chunk",
                player.token,
                [base_payload, variant],
                max_workers=2,
            )
            self.require(
                any(r.status == 200 for r in responses),
                f"different chunk expected one 200, got {self.response_details(responses)}",
            )
            self.require(
                any(r.status == 409 for r in responses),
                f"different chunk expected one 409, got {self.response_details(responses)}",
            )
            accepted = next(r for r in responses if r.status == 200)
            after = self.player_state(player.id)
            chunk_rows = self.business_chunks(player.id, session["session_id"])
            session_row = self.business_session(session["session_id"])
            self.require(len(chunk_rows) == 1, f"different chunk created {len(chunk_rows)} chunk rows")
            self.assert_chunk_audit_exists(chunk_rows[0])
            self.require(session_row.status == "suspicious", f"session status should be suspicious, got {session_row.status}")
            self.assert_asset_delta_matches_summary(before, after, accepted.body["server_summary"])
        finally:
            self.cleanup_player(player.id)

    def case_chunk_finish_concurrency(self) -> None:
        print("[case] chunk and finish concurrent")
        player = self.prepare_player("finish")
        try:
            session = self.start_business(player)
            chunk_payload = self.build_served_chunk(session)
            finish_payload = {
                "session_id": session["session_id"],
                "final_game_hour": chunk_payload["to_game_hour"],
                "previous_server_checksum": session["checksum"],
            }
            before = self.player_state(player.id)
            with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
                futures = [
                    pool.submit(self.post, "/game/business/chunk", player.token, chunk_payload),
                    pool.submit(self.post, "/game/business/finish", player.token, finish_payload),
                ]
                responses = [future.result() for future in futures]
            self.require(
                all(r.status < 500 for r in responses),
                f"chunk/finish produced server error {self.response_details(responses)}",
            )
            current = self.get("/game/business/current", player.token)
            if isinstance(current.body, dict) and current.body.get("session"):
                current_session = current.body["session"]
                finish_retry = self.post(
                    "/game/business/finish",
                    player.token,
                    {
                        "session_id": current_session["session_id"],
                        "final_game_hour": current_session["last_confirmed_game_hour"],
                        "previous_server_checksum": current_session["checksum"],
                    },
                )
                self.require(finish_retry.status == 200, f"finish retry failed: {finish_retry.status} {finish_retry.detail()}")
            after = self.player_state(player.id)
            chunks = self.business_chunks(player.id, session["session_id"])
            self.require(len(chunks) <= 1, f"chunk/finish created duplicate chunks: {len(chunks)}")
            if chunks:
                self.assert_chunk_audit_exists(chunks[0])
                self.assert_asset_delta_matches_summary(before, after, chunks[0].server_summary or {})
            else:
                self.assert_asset_delta_matches_summary(before, after, {})
            final_session = self.business_session(session["session_id"])
            self.require(final_session.status == "finished", f"chunk/finish final status is {final_session.status}")
            self.assert_finish_audit_exists(final_session)
            if responses[0].status == 400:
                self.assert_rejected_chunk_audit_exists(final_session)
        finally:
            self.cleanup_player(player.id)

    def case_legacy_guard_concurrency(self) -> None:
        print("[case] legacy business-period guards")
        player = self.prepare_player("guards")
        try:
            session = self.start_business(player)
            active_ids = self.active_pokemon_ids(player.id)
            calls = [
                ("/game/buy-ingredient", {"ingredient": "盐", "qty": 1}),
                ("/game/buy-dish", {"dish_id": "boiled_egg", "qty": 1}),
                ("/game/cook-dish", {"dish_id": "boiled_egg"}),
                ("/game/sell-berries", {"berry": "橙橙果", "qty": 1}),
                ("/game/earn-berries", {"berry": "橙橙果", "qty": 1}),
                ("/game/customers/spawn", {"want_count": 1}),
                ("/game/customers/abandon", {"visit_id": "missing", "reason": "expired"}),
                ("/game/customers/settle", {"visit_id": "missing", "dish_id": "boiled_egg", "speed_score": 5}),
                ("/game/roster", {"active_pokemon_ids": active_ids, "staff_roles": {}}),
                ("/game/recruit", {"visit_id": "missing"}),
                ("/game/evolve", {"pokemon_id": active_ids[0] if active_ids else 1, "target_species_id": "0002"}),
            ]
            before = self.player_state(player.id)
            with concurrent.futures.ThreadPoolExecutor(max_workers=min(self.workers, len(calls))) as pool:
                responses = list(pool.map(lambda item: self.post(item[0], player.token, item[1]), calls))
            self.require(
                all(r.status == 400 for r in responses),
                f"legacy guard expected all 400, got {self.response_details(responses)}",
            )
            after = self.player_state(player.id)
            self.assert_asset_delta_matches_summary(before, after, {})
            finish = self.post(
                "/game/business/finish",
                player.token,
                {
                    "session_id": session["session_id"],
                    "final_game_hour": session["last_confirmed_game_hour"],
                    "previous_server_checksum": session["checksum"],
                },
            )
            self.require(finish.status == 200, f"guard finish failed: {finish.status} {finish.detail()}")
            self.assert_finish_audit_exists(self.business_session(session["session_id"]))
        finally:
            self.cleanup_player(player.id)

    def case_simulator_validation(self) -> None:
        print("[case] discrete simulator validation")
        self.simulator_cross_chunk_cook_then_serve()
        self.simulator_reject_not_arrived()
        self.simulator_reject_inventory_shortage()
        self.simulator_reject_chef_capacity()
        self.simulator_reject_waiter_capacity()
        self.simulator_reject_seat_capacity()
        self.simulator_accept_post_20_served()

    def simulator_cross_chunk_cook_then_serve(self) -> None:
        player = self.prepare_player("sim_cross")
        try:
            session = self.start_business(player)
            event = self.pending_events(session, 1)[0]
            want = event["wants"][0]
            arrival = float(event["arrival_game_hour"])
            cooked_at = round(arrival + 0.01, 4)
            first = self.build_chunk(
                session,
                to_hour=round(cooked_at + 0.05, 4),
                cooked=[{"customer_id": event["customer_id"], "dish_id": want["dish_id"], "cooked_game_hour": cooked_at}],
            )
            first_response = self.post("/game/business/chunk", player.token, first)
            self.require(first_response.status == 200, f"cross chunk cook failed: {first_response.status} {first_response.detail()}")
            first_session = first_response.body["session"]
            served_at = round(cooked_at + self.min_flow_game_hours() + 0.05, 4)
            second = self.build_chunk(
                first_session,
                to_hour=round(served_at + 0.05, 4),
                served=[
                    {
                        "customer_id": event["customer_id"],
                        "dish_id": want["dish_id"],
                        "served_game_hour": served_at,
                        "speed_score": 5,
                    }
                ],
            )
            second_response = self.post("/game/business/chunk", player.token, second)
            self.require(
                second_response.status == 200,
                f"cross chunk serve failed: {second_response.status} {second_response.detail()}",
            )
            chunks = self.business_chunks(player.id, session["session_id"])
            self.require(len(chunks) == 2, f"cross chunk expected 2 chunks, got {len(chunks)}")
            for chunk in chunks:
                self.assert_chunk_audit_exists(chunk)
        finally:
            self.cleanup_player(player.id)

    def simulator_reject_not_arrived(self) -> None:
        player = self.prepare_player("sim_not_arrived")
        try:
            session = self.start_business(player)
            event = self.pending_events(session, 1)[0]
            want = event["wants"][0]
            cooked_at = round(float(session["last_confirmed_game_hour"]) + 0.01, 4)
            payload = self.build_chunk(
                session,
                to_hour=round(cooked_at + 0.05, 4),
                cooked=[{"customer_id": event["customer_id"], "dish_id": want["dish_id"], "cooked_game_hour": cooked_at}],
            )
            self.expect_chunk_rejected(player, session, payload, "not-arrived")
        finally:
            self.cleanup_player(player.id)

    def simulator_reject_inventory_shortage(self) -> None:
        player = self.prepare_player("sim_inventory")
        try:
            session = self.start_business(player)
            payload = self.build_served_chunk(session)
            self.set_player_ingredients(player.id, {})
            self.expect_chunk_rejected(player, session, payload, "inventory")
        finally:
            self.cleanup_player(player.id)

    def simulator_reject_chef_capacity(self) -> None:
        player = self.prepare_player("sim_chef")
        try:
            session = self.start_business(player)
            events = self.pending_events(session, 2)
            cook_at = round(max(float(item["arrival_game_hour"]) for item in events) + 0.01, 4)
            cooked = [
                {"customer_id": event["customer_id"], "dish_id": event["wants"][0]["dish_id"], "cooked_game_hour": cook_at}
                for event in events
            ]
            payload = self.build_chunk(session, to_hour=round(cook_at + 0.2, 4), cooked=cooked)
            self.expect_chunk_accepted_with_warning(player, session, payload, "chef-capacity", "厨师数")
        finally:
            self.cleanup_player(player.id)

    def simulator_reject_waiter_capacity(self) -> None:
        player = self.prepare_player("sim_waiter")
        try:
            session = self.start_business(player)
            events = self.pending_events(session, 3)
            cursor = round(max(float(item["arrival_game_hour"]) for item in events) + 0.01, 4)
            cooked = []
            for event in events:
                cooked.append(
                    {
                        "customer_id": event["customer_id"],
                        "dish_id": event["wants"][0]["dish_id"],
                        "cooked_game_hour": cursor,
                    }
                )
                cursor = round(cursor + 0.18, 4)
            served_at = round(cursor + self.min_flow_game_hours() + 0.05, 4)
            served = [
                {
                    "customer_id": event["customer_id"],
                    "dish_id": event["wants"][0]["dish_id"],
                    "served_game_hour": served_at,
                    "speed_score": 5,
                }
                for event in events
            ]
            payload = self.build_chunk(session, to_hour=round(served_at + 0.05, 4), cooked=cooked, served=served)
            self.expect_chunk_accepted_with_warning(player, session, payload, "waiter-capacity", "服务生数")
        finally:
            self.cleanup_player(player.id)

    def simulator_reject_seat_capacity(self) -> None:
        player = self.prepare_player("sim_seat")
        try:
            session = self.start_business(player)
            self.set_session_seat_capacity(session["session_id"], 1)
            events = self.pending_events(session, 2)
            cursor = round(max(float(item["arrival_game_hour"]) for item in events) + 0.01, 4)
            cooked = []
            for event in events:
                cooked.append(
                    {
                        "customer_id": event["customer_id"],
                        "dish_id": event["wants"][0]["dish_id"],
                        "cooked_game_hour": cursor,
                    }
                )
                cursor = round(cursor + 0.18, 4)
            served_at = round(cursor + self.min_flow_game_hours() + 0.05, 4)
            served = [
                {
                    "customer_id": event["customer_id"],
                    "dish_id": event["wants"][0]["dish_id"],
                    "served_game_hour": served_at,
                    "speed_score": 5,
                }
                for event in events
            ]
            payload = self.build_chunk(session, to_hour=round(served_at + 0.05, 4), cooked=cooked, served=served)
            self.expect_chunk_accepted_with_warning(player, session, payload, "seat-capacity", "容量")
        finally:
            self.cleanup_player(player.id)

    def simulator_accept_post_20_served(self) -> None:
        player = self.prepare_player("sim_post20")
        try:
            session = self.start_business(player)
            event = self.pending_events(session, 1)[0]
            want = event["wants"][0]
            cooked_at = round(float(event["arrival_game_hour"]) + 0.01, 4)
            first = self.build_chunk(
                session,
                to_hour=20.0,
                cooked=[{"customer_id": event["customer_id"], "dish_id": want["dish_id"], "cooked_game_hour": cooked_at}],
            )
            first_response = self.post("/game/business/chunk", player.token, first)
            self.require(
                first_response.status == 200,
                f"post-20 setup chunk failed: {first_response.status} {first_response.detail()}",
            )
            closing_session = first_response.body["session"]
            self.require(closing_session["status"] == "closing", f"post-20 setup expected closing, got {closing_session['status']}")
            served_at = 20.25
            second = self.build_chunk(
                closing_session,
                to_hour=20.3,
                served=[
                    {
                        "customer_id": event["customer_id"],
                        "dish_id": want["dish_id"],
                        "served_game_hour": served_at,
                        "speed_score": 5,
                    }
                ],
            )
            before = self.player_state(player.id)
            second_response = self.post("/game/business/chunk", player.token, second)
            self.require(
                second_response.status == 200,
                f"post-20 served chunk failed: {second_response.status} {second_response.detail()}",
            )
            self.require(
                int(second_response.body["server_summary"].get("served_customers") or 0) == 1,
                f"post-20 served chunk did not settle customer: {second_response.body.get('server_summary')}",
            )
            after = self.player_state(player.id)
            self.assert_asset_delta_matches_summary(before, after, second_response.body["server_summary"])
            chunks = self.business_chunks(player.id, session["session_id"])
            self.require(len(chunks) == 2, f"post-20 expected 2 chunks, got {len(chunks)}")
            self.assert_chunk_audit_exists(chunks[-1])
        finally:
            self.cleanup_player(player.id)

    def prepare_player(self, label: str) -> TestPlayer:
        suffix = f"{int(time.time() * 1000)}_{label}"
        username = f"pp_concurrency_{suffix}"[:32]
        email = f"{username}@example.test"
        with SessionLocal() as db:
            password_hash = hash_password("P5-5e-test")
            account = Account(
                username=username,
                email=email,
                password_hash=password_hash,
            )
            db.add(account)
            db.flush()
            player = Player(
                account_id=account.id,
                slot_index=1,
                slot_name="存档 1",
                is_main=True,
                username=username,
                email=email,
                password_hash=password_hash,
                coins=999_999,
                berries={"橙橙果": 10},
                ingredients=self.all_ingredients(500),
            )
            db.add(player)
            db.flush()
            account.selected_player_id = player.id
            db.commit()
            db.refresh(player)
            pokemon_progress.ensure_starters(db, player)
            for row in db.scalars(select(PlayerPokemon).where(PlayerPokemon.player_id == player.id)):
                row.is_active = True
                if row.species_id == "0004":
                    row.staff_role = "chef"
                else:
                    row.staff_role = "waiter"
            db.commit()
            login_sessions.rotate_session(account)
            token = login_sessions.issue_save_token(account, player)
            db.commit()
            self.created_player_ids.append(player.id)
            return TestPlayer(id=player.id, username=username, token=token)

    def start_business(self, player: TestPlayer) -> dict[str, Any]:
        response = self.post("/game/business/start", player.token, {"day": 1, "start_game_hour": 8.0})
        self.require(response.status == 200, f"start business failed: {response.status} {response.detail()}")
        session = response.body.get("session") if isinstance(response.body, dict) else None
        self.require(isinstance(session, dict), "start business returned no session")
        self.require(session.get("snapshot", {}).get("customer_timeline"), "start business returned empty customer timeline")
        return session

    def build_served_chunk(self, session: dict[str, Any]) -> dict[str, Any]:
        event = next(item for item in session["snapshot"]["customer_timeline"] if item.get("status", "pending") == "pending")
        want = event["wants"][0]
        arrival = float(event["arrival_game_hour"])
        cooked_at = round(arrival + 0.01, 4)
        served_at = round(cooked_at + self.min_flow_game_hours() + 0.05, 4)
        to_hour = round(max(served_at + 0.05, float(session["last_confirmed_game_hour"]) + 0.1), 4)
        return self.build_chunk(
            session,
            to_hour=to_hour,
            cooked=[
                {"customer_id": event["customer_id"], "dish_id": want["dish_id"], "cooked_game_hour": cooked_at}
            ],
            served=[
                {
                    "customer_id": event["customer_id"],
                    "dish_id": want["dish_id"],
                    "served_game_hour": served_at,
                    "speed_score": 5,
                }
            ],
        )

    def build_chunk(
        self,
        session: dict[str, Any],
        *,
        to_hour: float,
        cooked: list[dict[str, Any]] | None = None,
        served: list[dict[str, Any]] | None = None,
        expired: list[dict[str, Any]] | None = None,
    ) -> dict[str, Any]:
        from_hour = float(session["last_confirmed_game_hour"])
        game_hours = round(float(to_hour) - from_hour, 4)
        self.require(game_hours > 0, f"invalid chunk game hours {game_hours}")
        real_seconds = round(game_hours * 30.0, 4)
        cooked_items = list(cooked or [])
        served_items = list(served or [])
        expired_items = list(expired or [])
        return {
            "session_id": session["session_id"],
            "chunk_index": int(session["last_confirmed_chunk"]) + 1,
            "from_game_hour": from_hour,
            "to_game_hour": float(to_hour),
            "real_elapsed_seconds": real_seconds,
            "speed_segments": [{"real_seconds": real_seconds, "speed": 1}],
            "previous_server_checksum": session["checksum"],
            "client_summary": {
                "served_customers": len(served_items),
                "dishes_cooked": len(cooked_items),
                "game_hours": game_hours,
            },
            "cooked_dishes": cooked_items,
            "served_customers": served_items,
            "expired_customers": expired_items,
        }

    def pending_events(self, session: dict[str, Any], count: int) -> list[dict[str, Any]]:
        events = [
            item
            for item in session["snapshot"]["customer_timeline"]
            if item and item.get("status", "pending") == "pending" and item.get("wants")
        ]
        self.require(len(events) >= count, f"expected at least {count} pending timeline events, got {len(events)}")
        return events[:count]

    def expect_chunk_rejected(
        self,
        player: TestPlayer,
        session: dict[str, Any],
        payload: dict[str, Any],
        label: str,
    ) -> None:
        before = self.player_state(player.id)
        response = self.post("/game/business/chunk", player.token, payload)
        self.require(response.status == 400, f"{label} expected 400, got {response.status} {response.detail()}")
        after = self.player_state(player.id)
        self.assert_asset_delta_matches_summary(before, after, {})
        self.assert_rejected_chunk_audit_exists(self.business_session(session["session_id"]))

    def expect_chunk_accepted_with_warning(
        self,
        player: TestPlayer,
        session: dict[str, Any],
        payload: dict[str, Any],
        label: str,
        warning_fragment: str,
    ) -> None:
        before = self.player_state(player.id)
        response = self.post("/game/business/chunk", player.token, payload)
        self.require(response.status == 200, f"{label} expected 200 warning, got {response.status} {response.detail()}")
        after = self.player_state(player.id)
        self.assert_asset_delta_matches_summary(before, after, response.body["server_summary"])
        chunks = self.business_chunks(player.id, session["session_id"])
        self.require(len(chunks) == 1, f"{label} expected one accepted chunk, got {len(chunks)}")
        self.assert_chunk_audit_exists(chunks[0])
        audit = dict(chunks[0].server_summary or {}).get("_audit") or {}
        simulation = audit.get("simulation") or {}
        warnings = simulation.get("warnings") or []
        self.require(
            any(warning_fragment in str(item) for item in warnings),
            f"{label} expected simulation warning containing {warning_fragment!r}, got {warnings}",
        )

    def set_player_ingredients(self, player_id: int, ingredients: dict[str, int]) -> None:
        with SessionLocal() as db:
            player = db.get(Player, player_id)
            self.require(player is not None, f"player {player_id} missing")
            player.ingredients = dict(ingredients)
            db.commit()

    def set_session_seat_capacity(self, session_id: str, seat_capacity: int) -> None:
        with SessionLocal() as db:
            row = db.get(PlayerBusinessSession, session_id)
            self.require(row is not None, f"business session {session_id} missing")
            snapshot = dict(row.snapshot or {})
            progress = dict(snapshot.get("restaurant_progress") or {})
            progress["seat_capacity"] = int(seat_capacity)
            snapshot["restaurant_progress"] = progress
            row.snapshot = snapshot
            db.commit()

    @staticmethod
    def min_flow_game_hours() -> float:
        return (5.0 + 2.0 + 8.0) / 30.0

    def concurrent_posts(
        self,
        path: str,
        token: str,
        payloads: list[dict[str, Any]],
        *,
        max_workers: int | None = None,
    ) -> list[ApiResponse]:
        with concurrent.futures.ThreadPoolExecutor(max_workers=max_workers or min(self.workers, len(payloads))) as pool:
            return list(pool.map(lambda payload: self.post(path, token, payload), payloads))

    def post(self, path: str, token: str, payload: dict[str, Any]) -> ApiResponse:
        return self.request_json("POST", path, token, payload)

    def get(self, path: str, token: str) -> ApiResponse:
        return self.request_json("GET", path, token, None)

    def request_json(self, method: str, path: str, token: str, payload: dict[str, Any] | None) -> ApiResponse:
        data = None if payload is None else json.dumps(payload, ensure_ascii=False).encode("utf-8")
        req = request.Request(
            f"{self.base_url}{path}",
            data=data,
            method=method,
            headers={
                "Authorization": f"Bearer {token}",
                "Content-Type": "application/json",
                "Accept": "application/json",
            },
        )
        try:
            with request.urlopen(req, timeout=30) as resp:
                return ApiResponse(resp.status, self.decode_body(resp.read()))
        except error.HTTPError as exc:
            return ApiResponse(exc.code, self.decode_body(exc.read()))
        except error.URLError as exc:
            raise CheckFailed(f"request {method} {path} failed: {exc}") from exc

    @staticmethod
    def decode_body(raw: bytes) -> dict[str, Any] | list[Any] | str | None:
        if not raw:
            return None
        text = raw.decode("utf-8")
        try:
            return json.loads(text)
        except json.JSONDecodeError:
            return text

    def player_state(self, player_id: int) -> dict[str, Any]:
        with SessionLocal() as db:
            player = db.get(Player, player_id)
            self.require(player is not None, f"player {player_id} missing")
            affections = {
                row.species_id: int(row.current_affection)
                for row in db.scalars(select(PlayerSpeciesAffection).where(PlayerSpeciesAffection.player_id == player_id))
            }
            evolutions = {
                int(row.id): int(row.evolution_affection_current)
                for row in db.scalars(select(PlayerPokemon).where(PlayerPokemon.player_id == player_id))
            }
            return {
                "ingredients": dict(player.ingredients or {}),
                "berries": dict(player.berries or {}),
                "affections": affections,
                "evolutions": evolutions,
            }

    def business_chunks(self, player_id: int, session_id: str) -> list[PlayerBusinessChunk]:
        with SessionLocal() as db:
            return list(
                db.scalars(
                    select(PlayerBusinessChunk).where(
                        PlayerBusinessChunk.player_id == player_id,
                        PlayerBusinessChunk.session_id == session_id,
                    )
                )
            )

    def business_session(self, session_id: str) -> PlayerBusinessSession:
        with SessionLocal() as db:
            row = db.get(PlayerBusinessSession, session_id)
            self.require(row is not None, f"business session {session_id} missing")
            db.expunge(row)
            return row

    def active_pokemon_ids(self, player_id: int) -> list[int]:
        with SessionLocal() as db:
            return [
                int(row.id)
                for row in db.scalars(
                    select(PlayerPokemon).where(PlayerPokemon.player_id == player_id, PlayerPokemon.is_active == True)  # noqa: E712
                )
            ]

    def assert_single_chunk_and_assets_once(
        self,
        player_id: int,
        session_id: str,
        before: dict[str, Any],
        response_body: dict[str, Any],
    ) -> None:
        after = self.player_state(player_id)
        chunks = self.business_chunks(player_id, session_id)
        self.require(len(chunks) == 1, f"expected one chunk row, got {len(chunks)}")
        self.assert_chunk_audit_exists(chunks[0])
        self.assert_asset_delta_matches_summary(before, after, response_body["server_summary"])

    def assert_chunk_audit_exists(self, chunk: PlayerBusinessChunk) -> None:
        summary = dict(chunk.server_summary or {})
        audit = summary.get("_audit")
        self.require(isinstance(audit, dict), f"chunk {chunk.chunk_index} missing server_summary._audit")
        self.require(audit.get("status") == "accepted", f"chunk {chunk.chunk_index} audit status is {audit.get('status')}")
        self.require(isinstance(audit.get("capacity"), dict), f"chunk {chunk.chunk_index} audit missing capacity")
        self.require(isinstance(audit.get("submitted"), dict), f"chunk {chunk.chunk_index} audit missing submitted")
        simulation = audit.get("simulation")
        self.require(isinstance(simulation, dict), f"chunk {chunk.chunk_index} audit missing simulation")
        self.require(
            simulation.get("status") == "accepted",
            f"chunk {chunk.chunk_index} simulation status is {simulation.get('status')}",
        )

    def assert_finish_audit_exists(self, session: PlayerBusinessSession) -> None:
        server_state = dict(session.server_state or {})
        audit = server_state.get("_finish_audit")
        self.require(isinstance(audit, dict), f"session {session.id} missing server_state._finish_audit")
        self.require("expired_pending_count" in audit, f"session {session.id} finish audit missing expired count")

    def assert_rejected_chunk_audit_exists(self, session: PlayerBusinessSession) -> None:
        server_state = dict(session.server_state or {})
        audit = server_state.get("_last_rejected_chunk_audit")
        self.require(isinstance(audit, dict), f"session {session.id} missing rejected chunk audit")
        self.require(audit.get("status") == "rejected", f"session {session.id} rejected audit status is {audit.get('status')}")
        simulation = audit.get("simulation")
        self.require(isinstance(simulation, dict), f"session {session.id} rejected audit missing simulation")
        self.require(
            simulation.get("status") == "rejected",
            f"session {session.id} rejected simulation status is {simulation.get('status')}",
        )

    def assert_asset_delta_matches_summary(
        self,
        before: dict[str, Any],
        after: dict[str, Any],
        summary: dict[str, Any],
    ) -> None:
        expected_berries = dict(summary.get("berries_earned") or {})
        expected_spent = dict(summary.get("ingredients_spent") or {})
        for berry, amount in expected_berries.items():
            delta = int(after["berries"].get(berry, 0)) - int(before["berries"].get(berry, 0))
            self.require(delta == int(amount), f"berry {berry} delta {delta}, expected {amount}")
        for berry in set(before["berries"]) | set(after["berries"]):
            if berry in expected_berries:
                continue
            delta = int(after["berries"].get(berry, 0)) - int(before["berries"].get(berry, 0))
            self.require(delta == 0, f"unexpected berry {berry} delta {delta}")
        for ingredient, amount in expected_spent.items():
            delta = int(before["ingredients"].get(ingredient, 0)) - int(after["ingredients"].get(ingredient, 0))
            self.require(delta == int(amount), f"ingredient {ingredient} spent {delta}, expected {amount}")
        for ingredient in set(before["ingredients"]) | set(after["ingredients"]):
            if ingredient in expected_spent:
                continue
            delta = int(before["ingredients"].get(ingredient, 0)) - int(after["ingredients"].get(ingredient, 0))
            self.require(delta == 0, f"unexpected ingredient {ingredient} delta {delta}")

    def cleanup_player(self, player_id: int) -> None:
        if self.keep_data:
            return
        with SessionLocal() as db:
            player = db.get(Player, player_id)
            account_id = int(player.account_id) if player is not None else None
            db.execute(delete(PlayerBusinessChunk).where(PlayerBusinessChunk.player_id == player_id))
            db.execute(delete(PlayerBusinessSession).where(PlayerBusinessSession.player_id == player_id))
            db.execute(delete(PlayerCustomerVisit).where(PlayerCustomerVisit.player_id == player_id))
            db.execute(delete(PlayerSpeciesAffection).where(PlayerSpeciesAffection.player_id == player_id))
            db.execute(delete(PlayerPokemon).where(PlayerPokemon.player_id == player_id))
            db.execute(delete(PlayerPokedexSpecies).where(PlayerPokedexSpecies.player_id == player_id))
            db.execute(delete(Player).where(Player.id == player_id))
            if account_id is not None:
                db.execute(delete(Account).where(Account.id == account_id))
            db.commit()

    @staticmethod
    def all_ingredients(qty: int) -> dict[str, int]:
        ingredients: set[str] = set()
        for recipe in dish_catalog.RECIPES.values():
            ingredients.update(recipe.keys())
        return {ingredient: qty for ingredient in ingredients}

    @staticmethod
    def statuses(responses: list[ApiResponse]) -> list[int]:
        return [r.status for r in responses]

    @staticmethod
    def response_details(responses: list[ApiResponse]) -> list[str]:
        return [f"{r.status}:{r.detail()}" for r in responses]

    @staticmethod
    def require(condition: bool, message: str) -> None:
        if not condition:
            raise CheckFailed(message)


if __name__ == "__main__":
    raise SystemExit(main())
