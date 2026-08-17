"""Client IP extraction with explicit trusted proxy handling."""

from __future__ import annotations

from ipaddress import ip_address

from fastapi import Request

from app.config import settings


def _is_trusted_proxy(value: str) -> bool:
    try:
        address = ip_address(value)
    except ValueError:
        return False
    return any(address in network for network in settings.trusted_proxy_networks)


def _valid_ip(value: str) -> str | None:
    try:
        return str(ip_address(value))
    except ValueError:
        return None


def get_client_ip(request: Request) -> str:
    direct_ip = request.client.host if request.client else ""
    if _is_trusted_proxy(direct_ip):
        forwarded = request.headers.get("x-forwarded-for", "")
        if forwarded:
            first = _valid_ip(forwarded.split(",")[0].strip())
            if first:
                return first
        real_ip = _valid_ip(request.headers.get("x-real-ip", "").strip())
        if real_ip:
            return real_ip
    return _valid_ip(direct_ip) or "unknown"
