import re

SUPPORTED_CATEGORIES: tuple[str, ...] = (
    "general",
    "career",
    "love",
    "wellness",
    "birthday",
)

SUPPORTED_SIGNS: tuple[str, ...] = (
    "aries",
    "taurus",
    "gemini",
    "cancer",
    "leo",
    "virgo",
    "libra",
    "scorpio",
    "sagittarius",
    "capricorn",
    "aquarius",
    "pisces",
)

_SPECIAL_TOKEN_PATTERN = re.compile(r"<\|[^|>]+\|>")
_WHITESPACE_PATTERN = re.compile(r"\s+")
_SENTENCE_END_PATTERN = re.compile(r"[.!?][\"'\u201d\u2019)]*$")


class InvalidCategoryError(ValueError):
    pass


class InvalidSignError(ValueError):
    pass


def normalize_category(category: str) -> str:
    normalized = category.strip().lower()
    if normalized not in SUPPORTED_CATEGORIES:
        allowed = ", ".join(SUPPORTED_CATEGORIES)
        raise InvalidCategoryError(
            f"Unsupported category '{category}'. Choose one of: {allowed}."
        )
    return normalized


def normalize_sign(sign: str | None) -> str | None:
    if sign is None:
        return None
    normalized = sign.strip().lower()
    if not normalized:
        return None
    if normalized not in SUPPORTED_SIGNS:
        allowed = ", ".join(SUPPORTED_SIGNS)
        raise InvalidSignError(
            f"Unsupported zodiac sign '{sign}'. Choose one of: {allowed}."
        )
    return normalized


def build_prompt(category: str) -> str:
    normalized = normalize_category(category)
    return f"<|category|> {normalized} <|horoscope|>"


def clean_generated_horoscope(raw_text: str, category: str | None = None) -> str:
    text = raw_text

    # If the decoded text starts with the prompt header, keep only what follows <|horoscope|>.
    stripped = text.lstrip()
    horoscope_marker = "<|horoscope|>"
    if stripped.startswith(horoscope_marker):
        text = stripped[len(horoscope_marker) :]
    elif stripped.startswith("<|category|>") and horoscope_marker in stripped:
        horoscope_index = stripped.find(horoscope_marker)
        eot_index = stripped.find("<|endoftext|>")
        next_category_index = stripped.find("<|category|>", len("<|category|>"))
        before_eot = eot_index == -1 or horoscope_index < eot_index
        before_next_category = (
            next_category_index == -1 or horoscope_index < next_category_index
        )
        if before_eot and before_next_category:
            text = stripped[horoscope_index + len(horoscope_marker) :]

    # Stop at the first end-of-text or next category delimiter if the model starts a new sample.
    for stop_token in ("<|endoftext|>", "<|category|>"):
        if stop_token in text:
            text = text.split(stop_token, 1)[0]

    text = _SPECIAL_TOKEN_PATTERN.sub(" ", text)
    text = _WHITESPACE_PATTERN.sub(" ", text).strip()

    if category:
        prefix = category.strip().lower()
        if text.lower().startswith(f"{prefix}:"):
            text = text[len(prefix) + 1 :].strip()

    if not text:
        return ""

    # Trim an incomplete trailing fragment when generation hits the token cap mid-sentence.
    if not _SENTENCE_END_PATTERN.search(text):
        last_boundary = max(text.rfind("."), text.rfind("!"), text.rfind("?"))
        if last_boundary >= 24:
            end_index = last_boundary + 1
            while end_index < len(text) and text[end_index] in "\"'\u201d\u2019)":
                end_index += 1
            text = text[:end_index].strip()

    return text
