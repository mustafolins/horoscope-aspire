import unittest
from unittest.mock import AsyncMock, patch

import httpx

from formatting import MAX_QUESTION_LENGTH, SUPPORTED_CATEGORIES
from generator import GenerationOptions, HoroscopeGenerator, OracleAskOptions
from main import app, generator


class HoroscopeApiTests(unittest.IsolatedAsyncioTestCase):
    async def asyncSetUp(self):
        self.client = httpx.AsyncClient(
            transport=httpx.ASGITransport(app=app),
            base_url="http://test",
        )

    async def asyncTearDown(self):
        await self.client.aclose()

    async def test_health_does_not_require_loaded_model(self):
        response = await self.client.get("/health")

        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json(), {"status": "healthy"})
        self.assertFalse(generator.is_ready)

    async def test_ready_reports_unavailable_before_warmup_with_categories(self):
        response = await self.client.get("/ready")

        self.assertEqual(response.status_code, 503)
        payload = response.json()
        self.assertFalse(payload["ready"])
        self.assertFalse(payload["loading"])
        self.assertEqual(payload["model"], generator.model_id)
        self.assertEqual(payload["device"], generator.device)
        self.assertEqual(payload["categories"], list(SUPPORTED_CATEGORIES))
        self.assertIsNone(payload["error"])

    async def test_generate_rejects_invalid_category(self):
        response = await self.client.post(
            "/generate",
            json={"category": "finance", "sign": "aries"},
        )

        self.assertEqual(response.status_code, 400)
        self.assertIn("Unsupported category", response.json()["detail"])

    async def test_generate_rejects_invalid_sign(self):
        response = await self.client.post(
            "/generate",
            json={"category": "general", "sign": "ophiuchus"},
        )

        self.assertEqual(response.status_code, 400)
        self.assertIn("Unsupported zodiac sign", response.json()["detail"])

    async def test_generate_rejects_out_of_range_temperature_and_max_new_tokens(self):
        invalid_payloads = [
            {"category": "general", "temperature": 0.1},
            {"category": "general", "temperature": 1.6},
            {"category": "general", "maxNewTokens": 20},
            {"category": "general", "maxNewTokens": 300},
        ]

        for payload in invalid_payloads:
            with self.subTest(payload=payload):
                response = await self.client.post("/generate", json=payload)
                self.assertEqual(response.status_code, 422)

    async def test_generate_returns_expected_schema_with_mocked_generator(self):
        expected_response = {
            "horoscope": "A steady conversation clears up a lingering question today.",
            "category": "love",
            "sign": "leo",
            "model": generator.model_id,
            "device": "cpu",
            "seed": 42,
            "latencyMs": 12.5,
        }

        with patch.object(
            generator,
            "generate_async",
            new=AsyncMock(return_value=expected_response),
        ) as mock_generate:
            response = await self.client.post(
                "/generate",
                json={
                    "category": " Love ",
                    "sign": " LEO ",
                    "temperature": 0.85,
                    "topP": 0.9,
                    "topK": 35,
                    "maxNewTokens": 120,
                    "seed": 42,
                },
            )

        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json(), expected_response)
        mock_generate.assert_awaited_once_with(
            GenerationOptions(
                category="love",
                sign="leo",
                temperature=0.85,
                top_p=0.9,
                top_k=35,
                max_new_tokens=120,
                seed=42,
            )
        )

    async def test_generate_accepts_defaults_and_blank_sign(self):
        expected_response = {
            "horoscope": "Trust your pacing and focus on one clear priority.",
            "category": "general",
            "sign": None,
            "model": generator.model_id,
            "device": "cpu",
            "seed": 7,
            "latencyMs": 8.2,
        }

        with patch.object(
            generator,
            "generate_async",
            new=AsyncMock(return_value=expected_response),
        ) as mock_generate:
            response = await self.client.post("/generate", json={"sign": "   "})

        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json(), expected_response)
        mock_generate.assert_awaited_once_with(
            GenerationOptions(
                category="general",
                sign=None,
                temperature=0.9,
                top_p=0.95,
                top_k=40,
                max_new_tokens=160,
                seed=None,
            )
        )

    async def test_generate_returns_503_when_generation_fails(self):
        with patch.object(
            generator,
            "generate_async",
            new=AsyncMock(side_effect=RuntimeError("model load failed")),
        ):
            response = await self.client.post("/generate", json={"category": "general"})

        self.assertEqual(response.status_code, 503)
        self.assertIn("Horoscope generation failed", response.json()["detail"])

    async def test_warmup_triggers_loading_without_blocking(self):
        with patch.object(generator, "start_loading") as mock_start:
            response = await self.client.post("/warmup")

        self.assertEqual(response.status_code, 202)
        self.assertEqual(response.json(), {"status": "loading"})
        mock_start.assert_called_once()

    async def test_ask_rejects_invalid_question_lengths(self):
        invalid_questions = ["", "   ", "yo", "x" * (MAX_QUESTION_LENGTH + 1)]

        for question in invalid_questions:
            with self.subTest(question_len=len(question)):
                response = await self.client.post(
                    "/ask",
                    json={"question": question},
                )
                self.assertEqual(response.status_code, 400)
                self.assertIn("Question must be", response.json()["detail"])

    async def test_ask_rejects_invalid_category_and_sign(self):
        bad_category = await self.client.post(
            "/ask",
            json={"question": "What awaits me?", "category": "finance"},
        )
        self.assertEqual(bad_category.status_code, 400)
        self.assertIn("Unsupported category", bad_category.json()["detail"])

        bad_sign = await self.client.post(
            "/ask",
            json={"question": "What awaits me?", "sign": "ophiuchus"},
        )
        self.assertEqual(bad_sign.status_code, 400)
        self.assertIn("Unsupported zodiac sign", bad_sign.json()["detail"])

    async def test_ask_rejects_missing_question_or_out_of_range_parameters(self):
        invalid_payloads = [
            {},
            {"question": "Will I thrive?", "temperature": 0.1},
            {"question": "Will I thrive?", "temperature": 1.6},
            {"question": "Will I thrive?", "maxNewTokens": 20},
            {"question": "Will I thrive?", "maxNewTokens": 300},
            {"question": "Will I thrive?", "topP": 0.05},
            {"question": "Will I thrive?", "topK": 0},
        ]

        for payload in invalid_payloads:
            with self.subTest(payload=payload):
                response = await self.client.post("/ask", json=payload)
                self.assertEqual(response.status_code, 422)

    async def test_ask_returns_expected_schema_with_mocked_generator(self):
        expected_response = {
            "question": "Should I take the new job offer?",
            "answer": "Bold steps at work reward steady preparation today.",
            "resolvedCategory": "career",
            "categoryInferred": True,
            "sign": "scorpio",
            "model": generator.model_id,
            "device": "cpu",
            "seed": 12345,
            "latencyMs": 842.1,
        }

        with patch.object(
            generator,
            "ask_async",
            new=AsyncMock(return_value=expected_response),
        ) as mock_ask:
            response = await self.client.post(
                "/ask",
                json={
                    "question": "  Should I take   the new job offer? ",
                    "sign": " SCORPIO ",
                    "category": " AUTO ",
                    "temperature": 0.85,
                    "topP": 0.9,
                    "topK": 35,
                    "maxNewTokens": 120,
                    "seed": 12345,
                },
            )

        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json(), expected_response)
        mock_ask.assert_awaited_once_with(
            OracleAskOptions(
                question="Should I take the new job offer?",
                sign="scorpio",
                category="auto",
                temperature=0.85,
                top_p=0.9,
                top_k=35,
                max_new_tokens=120,
                seed=12345,
            )
        )

    async def test_ask_passes_explicit_normalized_category_and_defaults(self):
        expected_response = {
            "question": "Will today feel calmer?",
            "answer": "A quiet pause brings your energy back into balance.",
            "resolvedCategory": "wellness",
            "categoryInferred": False,
            "sign": None,
            "model": generator.model_id,
            "device": "cpu",
            "seed": 99,
            "latencyMs": 51.3,
        }

        with patch.object(
            generator,
            "ask_async",
            new=AsyncMock(return_value=expected_response),
        ) as mock_ask:
            response = await self.client.post(
                "/ask",
                json={
                    "question": "Will today feel calmer?",
                    "category": " WELLNESS ",
                    "sign": "   ",
                },
            )

        self.assertEqual(response.status_code, 200)
        self.assertEqual(response.json(), expected_response)
        mock_ask.assert_awaited_once_with(
            OracleAskOptions(
                question="Will today feel calmer?",
                sign=None,
                category="wellness",
                temperature=0.9,
                top_p=0.95,
                top_k=40,
                max_new_tokens=150,
                seed=None,
            )
        )

    async def test_ask_returns_503_when_oracle_generation_fails(self):
        with patch.object(
            generator,
            "ask_async",
            new=AsyncMock(side_effect=RuntimeError("inference crashed")),
        ):
            response = await self.client.post(
                "/ask",
                json={"question": "What does my career hold?"},
            )

        self.assertEqual(response.status_code, 503)
        self.assertIn("Horoscope oracle consultation failed", response.json()["detail"])


class HoroscopeGeneratorAskTests(unittest.IsolatedAsyncioTestCase):
    async def test_ask_async_infers_category_and_returns_expected_contract(self):
        local_generator = HoroscopeGenerator(model_id="shahp7575/gpt2-horoscopes")

        with (
            patch.object(local_generator, "load_async", new=AsyncMock()),
            patch.object(
                local_generator,
                "_generate_sync",
                return_value="New momentum rewards your initiative at work.",
            ) as mock_sync,
        ):
            payload = await local_generator.ask_async(
                OracleAskOptions(
                    question="  Should I ask my boss for a promotion? ",
                    sign=" Scorpio ",
                    category="auto",
                    temperature=0.8,
                    top_p=0.9,
                    top_k=30,
                    max_new_tokens=110,
                    seed=12345,
                )
            )

        mock_sync.assert_called_once_with("career", 0.8, 0.9, 30, 110, 12345)
        self.assertEqual(payload["question"], "Should I ask my boss for a promotion?")
        self.assertEqual(
            payload["answer"], "New momentum rewards your initiative at work."
        )
        self.assertEqual(payload["resolvedCategory"], "career")
        self.assertTrue(payload["categoryInferred"])
        self.assertEqual(payload["sign"], "scorpio")
        self.assertEqual(payload["model"], "shahp7575/gpt2-horoscopes")
        self.assertEqual(payload["device"], "cpu")
        self.assertEqual(payload["seed"], 12345)
        self.assertIsInstance(payload["latencyMs"], float)

    async def test_ask_async_uses_explicit_category_and_random_seed_when_omitted(self):
        local_generator = HoroscopeGenerator(model_id="shahp7575/gpt2-horoscopes")

        with (
            patch.object(local_generator, "load_async", new=AsyncMock()),
            patch.object(
                local_generator,
                "_generate_sync",
                return_value="Openness brings warmth to your closest bond.",
            ) as mock_sync,
        ):
            payload = await local_generator.ask_async(
                OracleAskOptions(
                    question="What awaits my job this month?",
                    category="love",
                )
            )

        self.assertEqual(mock_sync.call_args.args[0], "love")
        self.assertEqual(payload["resolvedCategory"], "love")
        self.assertFalse(payload["categoryInferred"])
        self.assertIsNone(payload["sign"])
        self.assertIsInstance(payload["seed"], int)
        self.assertGreaterEqual(payload["seed"], 0)
        self.assertLessEqual(payload["seed"], 2_147_483_647)


if __name__ == "__main__":
    unittest.main()
