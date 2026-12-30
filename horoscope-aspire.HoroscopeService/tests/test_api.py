import os
import sys
import types
import unittest
from unittest.mock import AsyncMock, MagicMock, patch

import httpx

from formatting import MAX_QUESTION_LENGTH, SUPPORTED_CATEGORIES
from generator import (
    MODEL_FILENAME,
    MODEL_ID,
    GenerationOptions,
    HoroscopeGenerator,
    OracleAskOptions,
)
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
            {"category": "general", "maxNewTokens": 79},
            {"category": "general", "maxNewTokens": 513},
        ]

        for payload in invalid_payloads:
            with self.subTest(payload=payload):
                response = await self.client.post("/generate", json=payload)
                self.assertEqual(response.status_code, 422)

    async def test_generate_accepts_token_bounds_and_returns_expected_schema(self):
        expected_response = {
            "horoscope": (
                "A steady conversation clears up a lingering question today.\n\n"
                "By evening, radiant confidence returns to your closest bond."
            ),
            "category": "love",
            "sign": "leo",
            "model": MODEL_ID,
            "device": "cuda",
            "seed": 42,
            "latencyMs": 12.5,
        }

        for token_bound in (80, 512):
            with self.subTest(max_new_tokens=token_bound):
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
                            "maxNewTokens": token_bound,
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
                        max_new_tokens=token_bound,
                        seed=42,
                    )
                )

    async def test_generate_accepts_defaults_and_blank_sign(self):
        expected_response = {
            "horoscope": "Trust your pacing and focus on one clear priority.",
            "category": "general",
            "sign": None,
            "model": MODEL_ID,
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
                temperature=0.8,
                top_p=0.95,
                top_k=40,
                max_new_tokens=320,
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
            {"question": "Will I thrive?", "maxNewTokens": 79},
            {"question": "Will I thrive?", "maxNewTokens": 513},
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
            "model": MODEL_ID,
            "device": "cuda",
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
                    "maxNewTokens": 512,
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
                max_new_tokens=512,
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
            "model": MODEL_ID,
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
                temperature=0.8,
                top_p=0.95,
                top_k=40,
                max_new_tokens=300,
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


class HoroscopeGeneratorTests(unittest.IsolatedAsyncioTestCase):
    def test_defaults_and_env_overrides(self):
        with patch.dict(os.environ, {}, clear=False):
            os.environ.pop("HOROSCOPE_MODEL_ID", None)
            os.environ.pop("HOROSCOPE_MODEL_FILE", None)
            default_gen = HoroscopeGenerator()
            self.assertEqual(default_gen.model_id, MODEL_ID)
            self.assertEqual(default_gen.model_filename, MODEL_FILENAME)

        with patch.dict(
            os.environ,
            {
                "HOROSCOPE_MODEL_ID": "custom/repo-gguf",
                "HOROSCOPE_MODEL_FILE": "custom-q4.gguf",
            },
            clear=False,
        ):
            custom_gen = HoroscopeGenerator()
            self.assertEqual(custom_gen.model_id, "custom/repo-gguf")
            self.assertEqual(custom_gen.model_filename, "custom-q4.gguf")

    async def test_generate_async_passes_sign_messages_to_chat_completion(self):
        local_generator = HoroscopeGenerator()
        fake_llm = MagicMock()
        fake_llm.create_chat_completion.return_value = {
            "choices": [
                {
                    "message": {
                        "content": (
                            "Mars ignites your initiative today.\n\n"
                            "Follow the bold opening before evening settles.<|im_end|>"
                        )
                    }
                }
            ]
        }
        local_generator._llm = fake_llm
        local_generator._device = "cuda"

        payload = await local_generator.generate_async(
            GenerationOptions(
                category="career",
                sign="aries",
                temperature=0.75,
                top_p=0.9,
                top_k=32,
                max_new_tokens=280,
                seed=777,
            )
        )

        self.assertEqual(
            payload["horoscope"],
            (
                "Mars ignites your initiative today.\n\n"
                "Follow the bold opening before evening settles."
            ),
        )
        self.assertEqual(payload["category"], "career")
        self.assertEqual(payload["sign"], "aries")
        self.assertEqual(payload["model"], MODEL_ID)
        self.assertEqual(payload["device"], "cuda")
        self.assertEqual(payload["seed"], 777)
        self.assertIsInstance(payload["latencyMs"], float)

        call_kwargs = fake_llm.create_chat_completion.call_args.kwargs
        self.assertEqual(call_kwargs["temperature"], 0.75)
        self.assertEqual(call_kwargs["top_p"], 0.9)
        self.assertEqual(call_kwargs["top_k"], 32)
        self.assertEqual(call_kwargs["max_tokens"], 280)
        self.assertEqual(call_kwargs["repeat_penalty"], 1.1)
        self.assertEqual(call_kwargs["seed"], 777)
        user_message = call_kwargs["messages"][1]["content"]
        self.assertIn("Aries", user_message)
        self.assertIn("Mars", user_message)

    async def test_ask_async_infers_category_and_passes_question_and_sign(self):
        local_generator = HoroscopeGenerator()
        fake_llm = MagicMock()
        fake_llm.create_chat_completion.return_value = {
            "choices": [
                {
                    "message": {
                        "content": (
                            "Pluto steadies your voice as you advocate for your craft.\n\n"
                            "Prepare concrete milestones before opening the promotion talk."
                        )
                    }
                }
            ]
        }
        local_generator._llm = fake_llm
        local_generator._device = "cpu"

        payload = await local_generator.ask_async(
            OracleAskOptions(
                question="  Should I ask my boss for a promotion? ",
                sign=" Scorpio ",
                category="auto",
                temperature=0.8,
                top_p=0.9,
                top_k=30,
                max_new_tokens=260,
                seed=12345,
            )
        )

        self.assertEqual(payload["question"], "Should I ask my boss for a promotion?")
        self.assertEqual(
            payload["answer"],
            (
                "Pluto steadies your voice as you advocate for your craft.\n\n"
                "Prepare concrete milestones before opening the promotion talk."
            ),
        )
        self.assertEqual(payload["resolvedCategory"], "career")
        self.assertTrue(payload["categoryInferred"])
        self.assertEqual(payload["sign"], "scorpio")
        self.assertEqual(payload["model"], MODEL_ID)
        self.assertEqual(payload["device"], "cpu")
        self.assertEqual(payload["seed"], 12345)
        self.assertIsInstance(payload["latencyMs"], float)

        call_kwargs = fake_llm.create_chat_completion.call_args.kwargs
        user_message = call_kwargs["messages"][1]["content"]
        self.assertIn("Should I ask my boss for a promotion?", user_message)
        self.assertIn("Scorpio", user_message)
        self.assertIn("Pluto", user_message)

    async def test_ask_async_uses_explicit_category_and_random_seed_when_omitted(self):
        local_generator = HoroscopeGenerator()
        fake_llm = MagicMock()
        fake_llm.create_chat_completion.return_value = {
            "choices": [
                {"message": {"content": "Openness brings warmth to your closest bond."}}
            ]
        }
        local_generator._llm = fake_llm

        payload = await local_generator.ask_async(
            OracleAskOptions(
                question="What awaits my job this month?",
                category="love",
            )
        )

        self.assertEqual(payload["resolvedCategory"], "love")
        self.assertFalse(payload["categoryInferred"])
        self.assertIsNone(payload["sign"])
        self.assertIsInstance(payload["seed"], int)
        self.assertGreaterEqual(payload["seed"], 0)
        self.assertLessEqual(payload["seed"], 2_147_483_647)

    def _run_load_sync_with_mocks(
        self,
        *,
        env_device: str | None,
        gpu_supported: bool,
        llama_side_effect=None,
    ) -> tuple[HoroscopeGenerator, MagicMock, MagicMock]:
        fake_hf = types.ModuleType("huggingface_hub")
        mock_download = MagicMock(return_value="/tmp/fake-model.gguf")
        fake_hf.hf_hub_download = mock_download

        fake_llama_cpp = types.ModuleType("llama_cpp")
        fake_llama_cpp.llama_supports_gpu_offload = MagicMock(return_value=gpu_supported)
        mock_llama_cls = MagicMock(side_effect=llama_side_effect)
        fake_llama_cpp.Llama = mock_llama_cls

        local_generator = HoroscopeGenerator()
        env_patch = {} if env_device is None else {"HOROSCOPE_DEVICE": env_device}

        with (
            patch.dict(
                sys.modules,
                {"huggingface_hub": fake_hf, "llama_cpp": fake_llama_cpp},
            ),
            patch.dict(os.environ, env_patch, clear=False),
            patch("generator._preload_cuda_libraries"),
        ):
            if env_device is None:
                os.environ.pop("HOROSCOPE_DEVICE", None)
            local_generator._load_sync()

        return local_generator, mock_download, mock_llama_cls

    def test_load_sync_uses_gpu_offload_when_auto_and_supported(self):
        fake_instance = MagicMock()
        local_gen, mock_download, mock_llama = self._run_load_sync_with_mocks(
            env_device=None,
            gpu_supported=True,
            llama_side_effect=[fake_instance],
        )

        mock_download.assert_called_once_with(
            repo_id=MODEL_ID,
            filename=MODEL_FILENAME,
        )
        mock_llama.assert_called_once_with(
            model_path="/tmp/fake-model.gguf",
            n_ctx=2048,
            n_gpu_layers=-1,
            seed=-1,
            verbose=False,
        )
        self.assertTrue(local_gen.is_ready)
        self.assertEqual(local_gen.device, "cuda")

    def test_load_sync_falls_back_to_cpu_when_gpu_init_raises(self):
        cpu_instance = MagicMock()
        local_gen, _, mock_llama = self._run_load_sync_with_mocks(
            env_device="auto",
            gpu_supported=True,
            llama_side_effect=[RuntimeError("CUDA out of memory"), cpu_instance],
        )

        self.assertEqual(mock_llama.call_count, 2)
        self.assertEqual(mock_llama.call_args_list[0].kwargs["n_gpu_layers"], -1)
        self.assertEqual(mock_llama.call_args_list[1].kwargs["n_gpu_layers"], 0)
        self.assertTrue(local_gen.is_ready)
        self.assertEqual(local_gen.device, "cpu")

    def test_load_sync_respects_explicit_cpu_device_override(self):
        cpu_instance = MagicMock()
        local_gen, _, mock_llama = self._run_load_sync_with_mocks(
            env_device="cpu",
            gpu_supported=True,
            llama_side_effect=[cpu_instance],
        )

        mock_llama.assert_called_once_with(
            model_path="/tmp/fake-model.gguf",
            n_ctx=2048,
            n_gpu_layers=0,
            seed=-1,
            verbose=False,
        )
        self.assertEqual(local_gen.device, "cpu")

    def test_load_sync_uses_cpu_when_gpu_offload_not_supported(self):
        cpu_instance = MagicMock()
        local_gen, _, mock_llama = self._run_load_sync_with_mocks(
            env_device="cuda",
            gpu_supported=False,
            llama_side_effect=[cpu_instance],
        )

        mock_llama.assert_called_once_with(
            model_path="/tmp/fake-model.gguf",
            n_ctx=2048,
            n_gpu_layers=0,
            seed=-1,
            verbose=False,
        )
        self.assertEqual(local_gen.device, "cpu")


if __name__ == "__main__":
    unittest.main()
