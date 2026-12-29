import unittest

from formatting import (
    InvalidCategoryError,
    InvalidSignError,
    SUPPORTED_CATEGORIES,
    SUPPORTED_SIGNS,
    build_prompt,
    clean_generated_horoscope,
    normalize_category,
    normalize_sign,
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


if __name__ == "__main__":
    unittest.main()
