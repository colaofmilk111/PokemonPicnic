"""应用配置：从环境变量 / .env 读取。"""

from __future__ import annotations

from functools import lru_cache
from ipaddress import IPv4Network, IPv6Network, ip_network

from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", env_file_encoding="utf-8", extra="ignore")

    app_name: str = "PokemonPicnic API"
    debug: bool = False

    # 数据库
    database_url: str = "mysql+pymysql://picnic:picnic@localhost:3306/pokemon_picnic?charset=utf8mb4"

    # Redis：只用于验证码、risk_ticket、限流等短期状态；玩家资产仍以 MySQL 为准。
    redis_url: str = ""
    redis_required_for_risk_control: bool = False

    # JWT
    jwt_secret: str = "change-me-in-production"
    jwt_alg: str = "HS256"
    jwt_exp_minutes: int = 60 * 24 * 7  # 7 天

    # CORS：逗号分隔的来源列表
    cors_origins: str = "http://localhost:8080,http://127.0.0.1:8080"

    # ===== 邮件 / 验证码 =====
    smtp_host: str = ""                 # 留空 = 不真发邮件（开发模式）
    smtp_port: int = 465
    smtp_username: str = ""             # 发件账号（多为邮箱地址）
    smtp_password: str = ""             # SMTP 密码或授权码，非登录密码时以邮箱服务商说明为准
    smtp_from: str = ""                 # 发件人地址（缺省时用 smtp_username）
    smtp_use_ssl: bool = True
    smtp_use_tls: bool = False
    mail_from_name: str = "PokemonPicnic"
    mail_dev_mode: bool = True          # True=验证码打印到日志、并在响应里返回（仅开发）
    code_expire_minutes: int = 5
    code_send_cooldown_seconds: int = 60
    code_max_attempts: int = 5

    # ===== 风控 / 阿里云验证码 2.0 =====
    trusted_proxy_ips: str = "127.0.0.1,::1"
    aliyun_captcha_enabled: bool = False
    aliyun_captcha_scene_id: str = ""
    aliyun_captcha_prefix: str = ""
    aliyun_captcha_access_key_id: str = ""
    aliyun_captcha_access_key_secret: str = ""
    aliyun_captcha_endpoint: str = "captcha.cn-shanghai.aliyuncs.com"
    risk_ticket_expire_minutes: int = 5
    risk_ip_minute_limit: int = 6
    risk_ip_hour_limit: int = 30
    risk_identifier_day_limit: int = 10

    # ===== P5-5 批量营业会话 =====
    business_batch_mode_enabled: bool = True
    business_chunk_target_real_seconds: int = 10
    business_max_speed: int = 3
    business_session_timeout_seconds: int = 30 * 60
    business_rules_version: str = "p5-5g-3"

    # ===== 部署 =====
    web_concurrency: int = 1
    risk_login_failure_ttl_seconds: int = 15 * 60

    @property
    def cors_origin_list(self) -> list[str]:
        return [o.strip() for o in self.cors_origins.split(",") if o.strip()]

    @property
    def trusted_proxy_networks(self) -> tuple[IPv4Network | IPv6Network, ...]:
        return tuple(
            ip_network(item.strip(), strict=False)
            for item in self.trusted_proxy_ips.split(",")
            if item.strip()
        )


@lru_cache
def get_settings() -> Settings:
    return Settings()


settings = get_settings()
