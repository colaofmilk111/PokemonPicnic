"""Shared Redis client helpers for short-lived runtime state."""

from __future__ import annotations

import logging
from functools import lru_cache
from typing import Any

from fastapi import HTTPException, status

from app.config import settings

logger = logging.getLogger(__name__)


class RedisUnavailable(RuntimeError):
    """Raised when Redis is required but cannot be used."""


@lru_cache
def _client() -> Any | None:
    if not settings.redis_url:
        return None
    try:
        import redis
    except ImportError as exc:
        logger.warning("redis_package_missing")
        if settings.redis_required_for_risk_control:
            raise RedisUnavailable("Redis Python 依赖未安装") from exc
        return None

    client = redis.Redis.from_url(settings.redis_url, decode_responses=True)
    try:
        client.ping()
    except Exception as exc:
        logger.warning("redis_unavailable error=%s", type(exc).__name__)
        if settings.redis_required_for_risk_control:
            raise RedisUnavailable("Redis 不可用") from exc
        return None
    return client


def risk_redis() -> Any | None:
    """Return a Redis client for risk-control state, or None for memory fallback."""
    try:
        return _client()
    except RedisUnavailable as exc:
        raise HTTPException(
            status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="风控缓存服务不可用，请稍后再试",
        ) from exc


def clear_cached_client() -> None:
    """Testing helper: drop cached Redis connection."""
    _client.cache_clear()
