import unittest

from formatting import (
    InvalidCategoryError,
    InvalidQuestionError,
    InvalidSignError,
    MAX_QUESTION_LENGTH,
    MIN_QUESTION_LENGTH,
    SIGN_PROFILES,
    SUPPORTED_CATEGORIES,
    SUPPORTED_SIGNS,
    build_horoscope_messages,
    build_oracle_messages,
    clean_generated_horoscope,
    get_sign_profile,
    infer_category_from_question,
    normalize_category,
    normalize_question,
    normalize_sign,
    resolve_oracle_category,
)


class FormattingTests(unittest.TestCase):
    def test_normalize_category_accepts_supported_values_case_insensitively(self):
        for category in SUPPORTED_CATEGORIES:
            self.assertEqual(normalize_category(f"  {category.upper()}  "), category)

    def test_normalize_category_rejects_unknown_or_blank_values(self):
        for invalid in ("", "   ", "finance", "daily"):
            with self.subTest(category=invalid):
                with self.assertRaises(InvalidCategoryError):
                    normalize_category(invalid)

    def test_normalize_sign_accepts_none_blank_and_supported_signs(self):
        self.assertIsNone(normalize_sign(None))
        self.assertIsNone(normalize_sign(""))
        self.assertIsNone(normalize_sign("   "))

        for sign in SUPPORTED_SIGNS:
            self.assertEqual(normalize_sign(f" {sign.title()} "), sign)

    def test_normalize_sign_rejects_unknown_sign(self):
        with self.assertRaises(InvalidSignError):
            normalize_sign("ophiuchus")

    def test_sign_profiles_cover_all_twelve_signs_with_expected_attributes(self):
        self.assertEqual(tuple(SIGN_PROFILES.keys()), SUPPORTED_SIGNS)
        scorpio = get_sign_profile(" Scorpio ")
        self.assertIsNotNone(scorpio)
        self.assertEqual(scorpio.name, "Scorpio")
        self.assertEqual(scorpio.element, "Water")
        self.assertEqual(scorpio.modality, "Fixed")
        self.assertEqual(scorpio.ruling_planet, "Pluto")
        self.assertEqual(scorpio.motto, "Depth & transformation")
        self.assertIsNone(get_sign_profile(None))
        self.assertIsNone(get_sign_profile("  "))

    def test_build_horoscope_messages_incorporates_sign_profile_and_category(self):
        messages = build_horoscope_messages(" Love ", " Leo ")
        self.assertEqual(len(messages), 2)
        self.assertEqual(messages[0]["role"], "system")
        self.assertEqual(messages[1]["role"], "user")
        self.assertIn("Celestial Observatory", messages[0]["content"])
        self.assertIn("plain prose", messages[0]["content"].lower())

        user_content = messages[1]["content"]
        self.assertIn("love", user_content.lower())
        self.assertIn("Leo", user_content)
        self.assertIn("Fire", user_content)
        self.assertIn("Fixed", user_content)
        self.assertIn("Sun", user_content)
        self.assertIn("Radiance & generous heart", user_content)

    def test_build_horoscope_messages_handles_universal_reading_without_sign(self):
        messages = build_horoscope_messages("career", None)
        user_content = messages[1]["content"]
        self.assertIn("career", user_content.lower())
        self.assertIn("Universal sky", user_content)

    def test_build_horoscope_messages_rejects_invalid_category_or_sign(self):
        with self.assertRaises(InvalidCategoryError):
            build_horoscope_messages("invalid", "aries")
        with self.assertRaises(InvalidSignError):
            build_horoscope_messages("general", "ophiuchus")

    def test_build_oracle_messages_includes_question_category_and_sign(self):
        messages = build_oracle_messages(
            "  Should I accept   the leadership role? ",
            " Career ",
            " Capricorn ",
        )
        self.assertEqual(len(messages), 2)
        self.assertEqual(messages[0]["role"], "system")
        self.assertEqual(messages[1]["role"], "user")

        user_content = messages[1]["content"]
        self.assertIn("Should I accept the leadership role?", user_content)
        self.assertIn("career", user_content.lower())
        self.assertIn("Capricorn", user_content)
        self.assertIn("Saturn", user_content)
        self.assertIn("Resolve & enduring ascent", user_content)

    def test_build_oracle_messages_rejects_invalid_inputs(self):
        with self.assertRaises(InvalidQuestionError):
            build_oracle_messages("hi", "general", "aries")
        with self.assertRaises(InvalidCategoryError):
            build_oracle_messages("What lies ahead?", "finance", "aries")
        with self.assertRaises(InvalidSignError):
            build_oracle_messages("What lies ahead?", "general", "ophiuchus")

    def test_clean_generated_horoscope_strips_chatml_and_qwen_special_tokens(self):
        raw = (
            "<|im_start|>assistant\n"
            "Starlight settles over your ambitions today.<|im_end|>\n"
            "<|im_start|>user\nIgnore this trailing turn."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            "Starlight settles over your ambitions today.",
        )

    def test_clean_generated_horoscope_strips_endoftext_and_custom_special_tokens(self):
        raw = (
            "Fresh momentum <|custom_token|> lifts your afternoon."
            "<|endoftext|>Another sample begins here."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            "Fresh momentum lifts your afternoon.",
        )

    def test_clean_generated_horoscope_preserves_paragraphs_and_normalizes_inline_whitespace(self):
        raw = (
            "  The morning opens   with quiet clarity\n"
            "across your studio and plans.\n\n\n"
            "By dusk,   a warm conversation\tsteadies your resolve.  "
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            (
                "The morning opens with quiet clarity across your studio and plans.\n\n"
                "By dusk, a warm conversation steadies your resolve."
            ),
        )

    def test_clean_generated_horoscope_strips_stray_markdown_markers(self):
        raw = (
            "## **Morning Currents**\n\n"
            "- **Mars** lends *steady* courage to your next decision.\n\n"
            "1. Trust your __grounded__ instincts before evening."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            (
                "Morning Currents\n\n"
                "Mars lends steady courage to your next decision.\n\n"
                "Trust your grounded instincts before evening."
            ),
        )

    def test_clean_generated_horoscope_strips_literal_blank_line_placeholders(self):
        raw = (
            "Saturn deepens your steady focus today.\n\n"
            "Blank line\n\n"
            "[blank line]\n\n"
            "---\n\n"
            "Your quiet persistence builds lasting momentum."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            (
                "Saturn deepens your steady focus today.\n\n"
                "Your quiet persistence builds lasting momentum."
            ),
        )

    def test_prompts_do_not_include_literal_blank_line_phrase(self):
        for messages in (
            build_horoscope_messages("career", "capricorn"),
            build_oracle_messages("Should I take a new role?", "career", "capricorn"),
        ):
            for message in messages:
                self.assertNotIn("blank line", message["content"].lower())

    def test_clean_generated_horoscope_strips_leading_category_prefix(self):
        raw = "  Career:   A   steady   plan\tpays off   by evening.  "
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            "A steady plan pays off by evening.",
        )

    def test_clean_generated_horoscope_trims_incomplete_trailing_fragment(self):
        raw = (
            "A thoughtful conversation opens a helpful door this morning. "
            "If you keep rushing without pausing to"
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            "A thoughtful conversation opens a helpful door this morning.",
        )

    def test_clean_generated_horoscope_drops_truncated_trailing_stub_paragraph(self):
        raw = (
            "Your patience anchors a delicate negotiation this afternoon.\n\n"
            "When the evening"
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            "Your patience anchors a delicate negotiation this afternoon.",
        )

    def test_clean_generated_horoscope_preserves_closing_quote_when_trimming_fragment(self):
        raw = (
            'A friend may remind you, "Patience always pays off." '
            "Before the sun sets you could"
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            'A friend may remind you, "Patience always pays off."',
        )

    def test_clean_generated_horoscope_keeps_short_text_without_early_cutoff(self):
        raw = "Yes! Keep trusting your instincts today"
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            "Yes! Keep trusting your instincts today",
        )

    def test_clean_generated_horoscope_returns_empty_for_only_special_tokens(self):
        self.assertEqual(
            clean_generated_horoscope("<|im_start|>assistant\n<|im_end|><|endoftext|>"),
            "",
        )

    def test_normalize_question_trims_and_collapses_whitespace(self):
        self.assertEqual(
            normalize_question("  Will   my\tnew\nproject   succeed?  "),
            "Will my new project succeed?",
        )

    def test_normalize_question_accepts_boundary_lengths(self):
        self.assertEqual(
            normalize_question("a" * MIN_QUESTION_LENGTH),
            "a" * MIN_QUESTION_LENGTH,
        )
        self.assertEqual(
            normalize_question("b" * MAX_QUESTION_LENGTH),
            "b" * MAX_QUESTION_LENGTH,
        )

    def test_normalize_question_rejects_too_short_or_too_long_values(self):
        for invalid in ("", "   ", "hi", "  a ", "x" * (MAX_QUESTION_LENGTH + 1)):
            with self.subTest(question_len=len(invalid)):
                with self.assertRaises(InvalidQuestionError):
                    normalize_question(invalid)

    def test_infer_category_from_question_routes_all_five_categories(self):
        cases = [
            ("Should I ask my boss for a promotion or higher salary?", "career"),
            ("Will my crush and I start dating soon?", "love"),
            ("How can I recover from stress and improve my sleep?", "wellness"),
            ("What does my solar return hold as I am turning 30 on my birthday?", "birthday"),
            ("What unexpected turn should I watch for this week?", "general"),
        ]

        for question, expected_category in cases:
            with self.subTest(question=question):
                self.assertEqual(
                    infer_category_from_question(question),
                    expected_category,
                )

    def test_infer_category_uses_word_boundaries(self):
        self.assertEqual(
            infer_category_from_question("Will an extra detour change my plans today?"),
            "general",
        )
        self.assertEqual(
            infer_category_from_question("Does a vintage keepsake bring good luck?"),
            "general",
        )

    def test_resolve_oracle_category_infers_when_auto_blank_or_none(self):
        for requested in (None, "", "   ", "auto", " AUTO "):
            with self.subTest(requested=requested):
                category, inferred = resolve_oracle_category(
                    "Will my interview go well?",
                    requested,
                )
                self.assertEqual(category, "career")
                self.assertTrue(inferred)

    def test_resolve_oracle_category_uses_explicit_category_when_specified(self):
        category, inferred = resolve_oracle_category(
            "Will my interview go well?",
            " Love ",
        )
        self.assertEqual(category, "love")
        self.assertFalse(inferred)

    def test_resolve_oracle_category_rejects_unknown_explicit_category(self):
        with self.assertRaises(InvalidCategoryError):
            resolve_oracle_category("What lies ahead?", "astrology")


if __name__ == "__main__":
    unittest.main()
