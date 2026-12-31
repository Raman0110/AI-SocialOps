import hmac
from typing import Annotated

from fastapi import Header, HTTPException

from app.config.settings import settings


async def require_agent_key(x_agent_key: Annotated[str | None, Header()] = None) -> None:
    """Only the SocialOps API may run the agent: it spends money and reads customer data."""
    expected = settings.agent_api_key

    if not expected:
        raise HTTPException(status_code=503, detail="AGENT_API_KEY is not configured.")

    # Constant time, so response timing does not reveal how much of a guess was right.
    if not hmac.compare_digest((x_agent_key or "").encode(), expected.encode()):
        raise HTTPException(status_code=401, detail="Invalid agent key.")
