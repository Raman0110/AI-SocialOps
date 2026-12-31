from fastapi import Depends, FastAPI

from app.features.message_analysis.router import (router as message_analysis_router)
from app.features.suggested_reply.router import (router as suggested_reply_router)
from app.features.conversation_agent.router import (router as conversation_agent_router)


from app.security.auth import require_agent_key


app = FastAPI(
    title="SocialOps AI Agent",
    version="0.1.0",
)


@app.get("/health")
async def health():
    return {
        "service": "socialops-agent",
        "status": "healthy",
    }


protected = [Depends(require_agent_key)]

app.include_router(message_analysis_router, dependencies=protected)
app.include_router(suggested_reply_router, dependencies=protected)
app.include_router(conversation_agent_router, dependencies=protected)
