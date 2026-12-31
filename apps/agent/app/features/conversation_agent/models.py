from datetime import datetime

from pydantic import BaseModel, Field


class RunConversationAgentRequest(BaseModel):
    conversation_id: str
    message: str = Field(max_length=10_000)


class ToolExecutionResult(BaseModel):
    toolName: str
    argumentsJson: str
    resultJson: str | None = None
    success: bool
    error: str | None = None
    startedAt: datetime
    completedAt: datetime


class RunConversationAgentResponse(BaseModel):
    reply: str

    toolsUsed: list[str] = Field(default_factory=list)

    pendingActionIds: list[str] = Field(default_factory=list)

    toolExecutions: list[ToolExecutionResult] = Field(default_factory=list)

    # Reasons for the operator to look closer before sending; see app/security/reply_guard.py.
    safetyFlags: list[str] = Field(default_factory=list)

    model: str
