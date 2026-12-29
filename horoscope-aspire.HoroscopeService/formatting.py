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

MIN_QUESTION_LENGTH = 3
MAX_QUESTION_LENGTH = 280

_CATEGORY_KEYWORD_PATTERNS: tuple[tuple[str, re.Pattern[str]], ...] = (
    (
        "birthday",
        re.compile(
            r"\b(?:birthday|birthdays|bday|solar return|age|turning|year ahead|milestone)\b",
            re.IGNORECASE,
        ),
    ),
    (
        "career",
        re.compile(
            r"\b(?:job|jobs|career|work|working|workplace|boss|manager|promotion|salary|raise|interview|business|money|finance|finances|financial|colleague|coworker|office|startup|profession|income|hiring|freelance)\b",
            re.IGNORECASE,
        ),
    ),
    (
        "love",
        re.compile(
            r"\b(?:love|romance|romantic|partner|crush|dating|marriage|marry|married|relationship|relationships|heart|ex|boyfriend|girlfriend|spouse|husband|wife|soulmate|flirt|flirting|breakup|affection)\b",
            re.IGNORECASE,
        ),
    ),
    (
        "wellness",
        re.compile(
            r"\b(?:health|healthy|wellness|sleep|sleeping|stress|stressed|anxiety|anxious|energy|fitness|body|rest|diet|workout|exercise|mental|burnout|fatigue|healing|mindfulness|meditation|self-care|self care)\b",
            re.IGNORECASE,
        ),
    ),
)


class InvalidCategoryError(ValueError):
    pass


class InvalidSignError(ValueError):
    pass


class InvalidQuestionError(ValueError):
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


def normalize_question(question: str) -> str:
    normalized = _WHITESPACE_PATTERN.sub(" ", question).strip()
    if len(normalized) < MIN_QUESTION_LENGTH:
        raise InvalidQuestionError(
            f"Question must be at least {MIN_QUESTION_LENGTH} characters long."
        )
    if len(normalized) > MAX_QUESTION_LENGTH:
        raise InvalidQuestionError(
            f"Question must be {MAX_QUESTION_LENGTH} characters or fewer."
        )
    return normalized


def infer_category_from_question(question: str) -> str:
    normalized = _WHITESPACE_PATTERN.sub(" ", question).strip()
    if not normalized:
        return "general"

    best_category = "general"
    best_score = 0
    for category, pattern in _CATEGORY_KEYWORD_PATTERNS:
        matches = {match.group(0).lower() for match in pattern.finditer(normalized)}
        score = len(matches)
        if score > best_score:
            best_score = score
            best_category = category
    return best_category


def resolve_oracle_category(
    question: str, category: str | None
) -> tuple[str, bool]:
    if category is None:
        return infer_category_from_question(question), True
    cleaned = category.strip()
    if not cleaned or cleaned.lower() == "auto":
        return infer_category_from_question(question), True
    return normalize_category(cleaned), False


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
