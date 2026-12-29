import unittest

from formatting import (
    InvalidCategoryError,
    InvalidQuestionError,
    InvalidSignError,
    MAX_QUESTION_LENGTH,
    MIN_QUESTION_LENGTH,
    SUPPORTED_CATEGORIES,
    SUPPORTED_SIGNS,
    build_prompt,
    clean_generated_horoscope,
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

    def test_build_prompt_uses_expected_template(self):
        self.assertEqual(
            build_prompt("  Love "),
            "<|category|> love <|horoscope|>",
        )

    def test_build_prompt_rejects_invalid_category(self):
        with self.assertRaises(InvalidCategoryError):
            build_prompt("invalid")

    def test_clean_generated_horoscope_strips_prompt_header_and_special_tokens(self):
        raw = "<|category|> general <|horoscope|> Today <|custom_token|> brings clarity and calm."
        self.assertEqual(
            clean_generated_horoscope(raw, category="general"),
            "Today brings clarity and calm.",
        )

    def test_clean_generated_horoscope_stops_at_endoftext_even_when_followed_by_next_sample(self):
        raw = (
            "Fresh momentum lifts your afternoon."
            "<|endoftext|><|category|> love <|horoscope|> Someone new appears."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="career"),
            "Fresh momentum lifts your afternoon.",
        )

    def test_clean_generated_horoscope_stops_at_next_category_delimiter(self):
        raw = (
            "<|category|> wellness <|horoscope|> Rest early tonight."
            "<|category|> love <|horoscope|> Romance blossoms tomorrow."
        )
        self.assertEqual(
            clean_generated_horoscope(raw, category="wellness"),
            "Rest early tonight.",
        )

    def test_clean_generated_horoscope_stops_at_next_category_in_completion_only_output(self):
        raw = "Rest early tonight.<|category|> love <|horoscope|> Romance blossoms."
        self.assertEqual(
            clean_generated_horoscope(raw, category="wellness"),
            "Rest early tonight.",
        )

    def test_clean_generated_horoscope_strips_leading_category_prefix_and_normalizes_whitespace(self):
        raw = "  Career:   A   steady   plan\n\tpays off   by evening.  "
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
            clean_generated_horoscope("<|endoftext|><|category|> general"),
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
        # "extra", "hearty", "managed", "workmanship", "bandage" should not trigger partial matches.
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
