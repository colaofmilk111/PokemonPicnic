"""玩家 / 认证相关 DTO。"""

from __future__ import annotations

from datetime import datetime
from typing import Literal

from pydantic import BaseModel, ConfigDict, EmailStr, Field, model_validator

from app.schemas.common import BerryMap, IngredientMap
from app.schemas.game_p5 import PlayerP5State


class LoginRequest(BaseModel):
    username: str = Field(min_length=3, max_length=128)  # 用户名或邮箱
    password: str = Field(min_length=6, max_length=128)
    risk_ticket: str | None = None


class RegisterRequest(BaseModel):
    username: str = Field(min_length=3, max_length=32)
    email: EmailStr
    password: str = Field(min_length=6, max_length=128)
    code: str = Field(min_length=6, max_length=6)


class SendCodeRequest(BaseModel):
    email: EmailStr | None = None
    purpose: Literal["register", "reset"] = "register"
    username: str | None = None  # register: 提前校验用户名唯一；reset: 可用用户名找回
    risk_ticket: str | None = None

    @model_validator(mode="after")
    def validate_identifier(self):
        if self.purpose == "register":
            if self.email is None:
                raise ValueError("注册需要邮箱")
        elif self.email is None and not self.username:
            raise ValueError("请输入用户名或邮箱")
        return self


class SendCodeResult(BaseModel):
    ok: bool = True
    detail: str = "验证码已发送，5 分钟内有效"
    dev_code: str | None = None  # 仅 mail_dev_mode 时返回，便于开发测试


class CaptchaSessionRequest(BaseModel):
    email: EmailStr | None = None
    purpose: Literal["register", "reset", "login"] = "register"
    username: str | None = None

    @model_validator(mode="after")
    def validate_identifier(self):
        if self.purpose == "register":
            if self.email is None:
                raise ValueError("注册需要邮箱")
        elif self.email is None and not self.username:
            raise ValueError("请输入用户名或邮箱")
        return self


class CaptchaSessionResult(BaseModel):
    enabled: bool
    session_id: str | None = None
    verify_url: str | None = None
    expires_in_seconds: int = 0


class CaptchaVerifyRequest(BaseModel):
    captcha_session_id: str
    captcha_verify_param: str


class CaptchaVerifyResult(BaseModel):
    ok: bool = True
    risk_ticket: str


class CaptchaSessionStatusResult(BaseModel):
    status: Literal["pending", "verified", "expired", "mismatch"]
    risk_ticket: str | None = None


class ResetPasswordRequest(BaseModel):
    email: EmailStr | None = None
    username: str | None = None
    code: str = Field(min_length=6, max_length=6)
    new_password: str = Field(min_length=6, max_length=128)

    @model_validator(mode="after")
    def validate_identifier(self):
        if self.email is None and not self.username:
            raise ValueError("请输入用户名或邮箱")
        return self


class MessageResult(BaseModel):
    ok: bool = True
    detail: str = ""


class PlayerCapabilities(BaseModel):
    can_view_business_debug: bool = False


class PlayerOut(BaseModel):
    id: int
    username: str
    email: str
    coins: int
    berries: BerryMap
    ingredients: IngredientMap
    session_state: dict | None = None  # 会话/进度存档
    capabilities: PlayerCapabilities = Field(default_factory=PlayerCapabilities)
    p5: PlayerP5State | None = None
    created_at: datetime

    model_config = {"from_attributes": True}


class SaveSlotSummary(BaseModel):
    id: int
    slot_index: int
    slot_name: str
    is_main: bool
    pokedex_count: int
    restaurant_level: int
    coins: int
    game_day: int
    updated_at: datetime


class PlayerWithToken(PlayerOut):
    access_token: str
    token_type: str = "bearer"
    account_token: str | None = None
    save_slots: list[SaveSlotSummary] = Field(default_factory=list)
    requires_slot_selection: bool = False


class MultiSlotLoginResult(BaseModel):
    account_token: str
    save_slots: list[SaveSlotSummary]
    requires_slot_selection: Literal[True] = True
    token_type: str = "bearer"


class SaveSlotListResult(BaseModel):
    save_slots: list[SaveSlotSummary]


class SaveSlotRequest(BaseModel):
    slot_id: int = Field(gt=0)


class SaveSlotSelectResult(PlayerWithToken):
    pass


class SessionState(BaseModel):
    model_config = ConfigDict(extra="forbid")

    day: int = Field(ge=1)
    phase: Literal["Ready", "Business", "Closed", "Sleeping"]
    hour: float = Field(ge=0, le=24)
    isClosing: bool = False


class ProgressSync(BaseModel):
    """客户端上传的会话存档。P4 起经济只能由买/卖/做菜/得果动作维护。"""

    model_config = ConfigDict(extra="forbid")

    session_state: SessionState | None = None


class SyncResult(BaseModel):
    ok: bool = True
