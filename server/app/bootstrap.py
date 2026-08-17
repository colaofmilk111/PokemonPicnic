"""启动前确保数据库表存在（开发环境用 create_all，幂等安全）。

正式环境建议改用 alembic 管理 schema 演进：
    alembic revision --autogenerate -m "describe change"
    alembic upgrade head

首次从 create_all 切换到 alembic 时，先「盖章」当前状态，避免重复建表：
    alembic stamp head
"""

from __future__ import annotations

from app import models  # noqa: F401  导入即注册所有模型到 metadata
from app.database import Base, engine


def init_db() -> None:
    Base.metadata.create_all(bind=engine)


if __name__ == "__main__":
    init_db()
    print("[bootstrap] tables ensured")
