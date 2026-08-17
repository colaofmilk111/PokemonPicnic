"""Simulate business chunk submit jitter and fail on obvious submit spikes.

This is a lightweight planning/ops check. It does not call the API or touch the
database; it only verifies that client-side jitter spreads scheduled chunk times.
"""

from __future__ import annotations

import argparse
import math
import random
from collections import Counter


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Check business chunk jitter distribution.")
    parser.add_argument("--clients", type=int, default=2000)
    parser.add_argument("--target-seconds", type=float, default=10.0)
    parser.add_argument("--jitter-seconds", type=float, default=2.0)
    parser.add_argument("--minimum-delay-seconds", type=float, default=6.0)
    parser.add_argument("--duration-seconds", type=float, default=120.0)
    parser.add_argument("--bucket-seconds", type=float, default=1.0)
    parser.add_argument("--seed", type=int, default=5501)
    parser.add_argument("--max-bucket-multiple", type=float, default=3.0)
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if args.clients <= 0:
        raise SystemExit("--clients must be positive")
    if args.target_seconds <= 0 or args.bucket_seconds <= 0:
        raise SystemExit("--target-seconds and --bucket-seconds must be positive")

    rng = random.Random(args.seed)
    buckets: Counter[int] = Counter()

    for _ in range(args.clients):
        submit_at = rng.uniform(0.0, args.target_seconds)
        while submit_at <= args.duration_seconds:
            buckets[int(math.floor(submit_at / args.bucket_seconds))] += 1
            delay = args.target_seconds + rng.uniform(-args.jitter_seconds, args.jitter_seconds)
            submit_at += max(args.minimum_delay_seconds, delay)

    total_submits = sum(buckets.values())
    bucket_count = int(math.floor(args.duration_seconds / args.bucket_seconds)) + 1
    average = total_submits / max(1, bucket_count)
    max_bucket = max(buckets.values()) if buckets else 0
    allowed = average * args.max_bucket_multiple

    print(
        "business chunk jitter check: "
        f"clients={args.clients}, target={args.target_seconds:.1f}s, "
        f"jitter=+/-{args.jitter_seconds:.1f}s, duration={args.duration_seconds:.1f}s"
    )
    print(
        f"total_submits={total_submits}, bucket_seconds={args.bucket_seconds:.1f}, "
        f"average_per_bucket={average:.2f}, max_bucket={max_bucket}, allowed_max={allowed:.2f}"
    )
    if max_bucket > allowed:
        print("FAILED: submit distribution is too concentrated")
        return 1
    print("OK: submit distribution is spread across buckets")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
