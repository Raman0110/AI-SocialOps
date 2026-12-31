"""Checks on what the model wrote, before a person sees it as a ready-to-send draft."""

import re

POSSIBLE_INJECTION = "possible_injection"
INTERNAL_DETAILS = "internal_details"
UNVERIFIED_LINK = "unverified_link"

_INTERNAL_MARKERS = (
    "customer_message",
    "get_customer_context",
    "get_conversation_history",
    "search_knowledge",
    "propose_support_ticket",
    "system prompt",
)

_LINK = re.compile(r"(?:https?://|www\.)[^\s<>\"')\]]+", re.IGNORECASE)


def check_reply(reply: str, trusted_text: str) -> list[str]:
    """Flag leaked internals, and links the business never published: an injected message can
    make the model send customers to an attacker's site in the business's name."""
    flags = []
    lowered = reply.lower()

    if any(marker in lowered for marker in _INTERNAL_MARKERS):
        flags.append(INTERNAL_DETAILS)

    trusted_links = {_normalize(link) for link in _LINK.findall(trusted_text)}

    if any(_normalize(link) not in trusted_links for link in _LINK.findall(reply)):
        flags.append(UNVERIFIED_LINK)

    return flags


def _normalize(link: str) -> str:
    return link.rstrip(".,;:!?/").lower()
