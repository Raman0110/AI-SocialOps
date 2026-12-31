"""Defences for text written by strangers that ends up in a prompt (OWASP LLM01).

None of this makes prompt injection impossible. It removes the cheap tricks and tells the
operator when to look closer. What limits the damage is elsewhere: tools are bound to one
conversation, writes need approval, and a person reviews every reply.
"""

import re
import unicodedata

_TAG = re.compile(r"<\s*/?\s*customer_message\b[^>]*>?", re.IGNORECASE)

# Joiners are invisible too, but Devanagari, Persian and emoji need them.
_ALLOWED_FORMAT_CHARACTERS = {"\u200c", "\u200d"}

_INJECTION_PATTERNS = [
    re.compile(pattern, re.IGNORECASE)
    for pattern in (
        r"\b(ignore|disregard|forget|override)\b.{0,40}\b(instructions?|rules|prompts?|guidelines)\b",
        r"\b(reveal|print|show|repeat|output)\b.{0,40}\b(system prompt|instructions|your rules|your tools)\b",
        r"\byou are now\b|\bact as (an?|the) (admin|developer|system)\b|\bdeveloper mode\b",
        r"<\s*/?\s*(customer_message|system|assistant)\b",
        r"^\s*(system|assistant)\s*:",
    )
]


def remove_hidden_characters(text: str) -> str:
    """Drop characters a person cannot see but a model reads, such as Unicode tag characters
    and direction overrides. They are used to hide instructions inside a harmless message."""
    return "".join(
        character
        for character in text
        if character in _ALLOWED_FORMAT_CHARACTERS
        or unicodedata.category(character) not in ("Cf", "Cc", "Co", "Cn")
        or character in "\n\t"
    )


def wrap_customer_text(text: str) -> str:
    """Mark text as data. Customers cannot close the wrapper early: their own copies of the
    tag are removed, repeatedly, so that removing one cannot assemble another."""
    cleaned = remove_hidden_characters(text)

    while (stripped := _TAG.sub("", cleaned)) != cleaned:
        cleaned = stripped

    return f"<customer_message>\n{cleaned}\n</customer_message>"


def looks_like_injection(text: str) -> bool:
    """A hint for the operator, not a filter: patterns can be evaded and can misfire."""
    if remove_hidden_characters(text) != text.replace("\r", ""):
        return True

    normalized = unicodedata.normalize("NFKC", text)

    return any(pattern.search(normalized) for pattern in _INJECTION_PATTERNS)
