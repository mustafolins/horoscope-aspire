import unittest
from unittest.mock import AsyncMock, patch

import httpx

from formatting import SUPPORTED_CATEGORIES
from generator import GenerationOptions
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


if __name__ == "__main__":
    unittest.main()
