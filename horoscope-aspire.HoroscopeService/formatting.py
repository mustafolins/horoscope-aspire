from dataclasses import dataclass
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


@dataclass(frozen=True)
class SignProfile:
    id: str
    name: str
    element: str
    modality: str
    ruling_planet: str
    motto: str


SIGN_PROFILES: dict[str, SignProfile] = {
    "aries": SignProfile(
        id="aries",
        name="Aries",
        element="Fire",
        modality="Cardinal",
        ruling_planet="Mars",
        motto="Bold initiative & spark",
    ),
    "taurus": SignProfile(
        id="taurus",
        name="Taurus",
        element="Earth",
        modality="Fixed",
        ruling_planet="Venus",
        motto="Grounded devotion & craft",
    ),
    "gemini": SignProfile(
        id="gemini",
        name="Gemini",
        element="Air",
        modality="Mutable",
        ruling_planet="Mercury",
        motto="Curiosity & quick wit",
    ),
    "cancer": SignProfile(
        id="cancer",
        name="Cancer",
        element="Water",
        modality="Cardinal",
        ruling_planet="Moon",
        motto="Intuition & shelter",
    ),
    "leo": SignProfile(
        id="leo",
        name="Leo",
        element="Fire",
        modality="Fixed",
        ruling_planet="Sun",
        motto="Radiance & generous heart",
    ),
    "virgo": SignProfile(
        id="virgo",
        name="Virgo",
        element="Earth",
        modality="Mutable",
        ruling_planet="Mercury",
        motto="Clarity & quiet precision",
    ),
    "libra": SignProfile(
        id="libra",
        name="Libra",
        element="Air",
        modality="Cardinal",
        ruling_planet="Venus",
        motto="Harmony & discerning grace",
    ),
    "scorpio": SignProfile(
        id="scorpio",
        name="Scorpio",
        element="Water",
        modality="Fixed",
        ruling_planet="Pluto",
        motto="Depth & transformation",
    ),
    "sagittarius": SignProfile(
        id="sagittarius",
        name="Sagittarius",
        element="Fire",
        modality="Mutable",
        ruling_planet="Jupiter",
        motto="Horizon & candid spirit",
    ),
    "capricorn": SignProfile(
        id="capricorn",
        name="Capricorn",
        element="Earth",
        modality="Cardinal",
        ruling_planet="Saturn",
        motto="Resolve & enduring ascent",
    ),
    "aquarius": SignProfile(
        id="aquarius",
        name="Aquarius",
        element="Air",
        modality="Fixed",
        ruling_planet="Uranus",
        motto="Vision & original currents",
    ),
    "pisces": SignProfile(
        id="pisces",
        name="Pisces",
        element="Water",
        modality="Mutable",
        ruling_planet="Neptune",
        motto="Empathy & dreaming tides",
    ),
}

_CATEGORY_THEMES: dict[str, str] = {
    "general": "overall life currents, timing, perspective, and everyday choices",
    "career": "work, ambition, craft, leadership, collaboration, and financial momentum",
    "love": "romance, emotional intimacy, devotion, attraction, and heartfelt relationships",
    "wellness": "vitality, rest, nervous-system balance, grounding rituals, and physical energy",
    "birthday": "solar return renewal, personal milestones, and the unfolding year ahead",
}

_OBSERVATORY_SYSTEM_PROMPT = (
    "You are the resident astrologer of the Celestial Observatory. "
    "Write evocative, richly textured, insightful readings in a warm, literary, grounded voice. "
    "Always compose 2 to 3 complete paragraphs of plain prose. "
    "Never use markdown headings, bullet points, numbered lists, bold or italic formatting, "
    "category labels, emojis, meta-commentary, or disclaimers. "
    "End cleanly on a complete sentence."
)

_CHATML_ASSISTANT_PREFIX_PATTERN = re.compile(
    r"^(?:<\|im_start\|>\s*assistant\s*\n?)",
    re.IGNORECASE,
)
_SPECIAL_TOKEN_PATTERN = re.compile(r"<\|[^|>]+\|>")
_WHITESPACE_PATTERN = re.compile(r"\s+")
_INLINE_WHITESPACE_PATTERN = re.compile(r"[ \t]+")
_PARAGRAPH_SPLIT_PATTERN = re.compile(r"\n\s*\n+")
_MARKDOWN_HEADING_PATTERN = re.compile(r"^\s*#{1,6}\s+")
_MARKDOWN_LIST_PATTERN = re.compile(r"^\s*(?:[-*•]|\d+[.)])\s+")
_MARKDOWN_BLOCKQUOTE_PATTERN = re.compile(r"^\s*>\s*")
_MARKDOWN_BOLD_ITALIC_STAR_PATTERN = re.compile(r"\*{1,3}([^*\n]+?)\*{1,3}")
_MARKDOWN_BOLD_UNDER_PATTERN = re.compile(r"_{2}([^_\n]+?)_{2}")
_MARKDOWN_INLINE_CODE_PATTERN = re.compile(r"`([^`\n]+?)`")
_PLACEHOLDER_LINE_PATTERN = re.compile(
    r"^(?:\[\s*)?(?:blank\s+line|empty\s+line|new\s+paragraph)(?:\s*\])?[.:]?$|^[-*_]{3,}$",
    re.IGNORECASE,
)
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


def get_sign_profile(sign: str | None) -> SignProfile | None:
    normalized = normalize_sign(sign)
    if normalized is None:
        return None
    return SIGN_PROFILES[normalized]


def _format_sign_context(profile: SignProfile | None) -> str:
    if profile is None:
        return (
            "Zodiac Sign: Universal sky (no specific sign selected — speak to the "
            "broader celestial weather without naming a single zodiac sign)."
        )
    return (
        f"Zodiac Sign: {profile.name} ({profile.modality} {profile.element}, "
        f"ruled by {profile.ruling_planet}; essence: {profile.motto}). "
        f"Weave {profile.name}'s {profile.element.lower()} nature, {profile.ruling_planet} "
        f"influence, and core spirit naturally into the reading."
    )


def build_horoscope_messages(
    category: str,
    sign: str | None = None,
) -> list[dict[str, str]]:
    normalized_category = normalize_category(category)
    profile = get_sign_profile(sign)
    theme = _CATEGORY_THEMES[normalized_category]
    sign_context = _format_sign_context(profile)

    user_prompt = (
        f"Compose a Celestial Observatory {normalized_category} horoscope reading "
        f"centered on {theme}.\n"
        f"{sign_context}\n"
        "Write 2 to 3 evocative plain-prose paragraphs. "
        "Offer vivid imagery and concrete, thoughtful guidance without headings, lists, "
        "markdown formatting, or disclaimers."
    )

    return [
        {"role": "system", "content": _OBSERVATORY_SYSTEM_PROMPT},
        {"role": "user", "content": user_prompt},
    ]


def build_oracle_messages(
    question: str,
    category: str,
    sign: str | None = None,
) -> list[dict[str, str]]:
    normalized_question = normalize_question(question)
    normalized_category = normalize_category(category)
    profile = get_sign_profile(sign)
    theme = _CATEGORY_THEMES[normalized_category]
    sign_context = _format_sign_context(profile)

    user_prompt = (
        "A seeker approaches the Celestial Observatory Oracle with a personal question.\n"
        f'Seeker Question: "{normalized_question}"\n'
        f"Focus Lens: {normalized_category} ({theme}).\n"
        f"{sign_context}\n"
        "Directly and thoughtfully answer the seeker's specific question in 2 to 3 "
        "evocative plain-prose paragraphs. "
        "Blend celestial symbolism with grounded, actionable reflection tailored to "
        "their question and sign. Do not use headings, bullet lists, markdown syntax, "
        "or meta-commentary."
    )

    return [
        {"role": "system", "content": _OBSERVATORY_SYSTEM_PROMPT},
        {"role": "user", "content": user_prompt},
    ]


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


def _clean_markdown_line(line: str) -> str:
    cleaned = _MARKDOWN_HEADING_PATTERN.sub("", line)
    cleaned = _MARKDOWN_BLOCKQUOTE_PATTERN.sub("", cleaned)
    cleaned = _MARKDOWN_LIST_PATTERN.sub("", cleaned)
    cleaned = _MARKDOWN_BOLD_ITALIC_STAR_PATTERN.sub(r"\1", cleaned)
    cleaned = _MARKDOWN_BOLD_UNDER_PATTERN.sub(r"\1", cleaned)
    cleaned = _MARKDOWN_INLINE_CODE_PATTERN.sub(r"\1", cleaned)
    cleaned = cleaned.replace("**", "").replace("__", "")
    cleaned = _INLINE_WHITESPACE_PATTERN.sub(" ", cleaned).strip()
    if _PLACEHOLDER_LINE_PATTERN.match(cleaned):
        return ""
    return cleaned


def clean_generated_horoscope(raw_text: str, category: str | None = None) -> str:
    text = raw_text.replace("\r\n", "\n").replace("\r", "\n")

    # Strip any leaked leading ChatML assistant header or legacy prompt header.
    stripped = text.lstrip()
    stripped = _CHATML_ASSISTANT_PREFIX_PATTERN.sub("", stripped)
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
        else:
            text = stripped
    else:
        text = stripped

    # Stop at the first ChatML/Qwen end-of-turn or next-sample delimiter.
    for stop_token in ("<|im_end|>", "<|im_start|>", "<|endoftext|>", "<|category|>"):
        if stop_token in text:
            text = text.split(stop_token, 1)[0]

    text = _SPECIAL_TOKEN_PATTERN.sub(" ", text)

    raw_paragraphs = _PARAGRAPH_SPLIT_PATTERN.split(text.strip())
    paragraphs: list[str] = []
    for block in raw_paragraphs:
        cleaned_lines = [
            cleaned
            for line in block.split("\n")
            if (cleaned := _clean_markdown_line(line))
        ]
        if cleaned_lines:
            paragraphs.append(" ".join(cleaned_lines))

    if not paragraphs:
        return ""

    if category:
        prefix = category.strip().lower()
        if paragraphs[0].lower().startswith(f"{prefix}:"):
            remainder = paragraphs[0][len(prefix) + 1 :].strip()
            if remainder:
                paragraphs[0] = remainder
            else:
                paragraphs.pop(0)

    if not paragraphs:
        return ""

    # Trim an incomplete trailing fragment when generation hits the token cap mid-sentence.
    last_paragraph = paragraphs[-1]
    if not _SENTENCE_END_PATTERN.search(last_paragraph):
        last_boundary = max(
            last_paragraph.rfind("."),
            last_paragraph.rfind("!"),
            last_paragraph.rfind("?"),
        )
        if last_boundary >= 24:
            end_index = last_boundary + 1
            while (
                end_index < len(last_paragraph)
                and last_paragraph[end_index] in "\"'\u201d\u2019)"
            ):
                end_index += 1
            paragraphs[-1] = last_paragraph[:end_index].strip()
        elif len(paragraphs) > 1:
            paragraphs.pop()

    return "\n\n".join(paragraphs)
