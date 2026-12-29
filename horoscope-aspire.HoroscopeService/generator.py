import asyncio
import logging
import os
import secrets
import time
from dataclasses import dataclass
from typing import Any

from formatting import (
    SUPPORTED_CATEGORIES,
    build_prompt,
    clean_generated_horoscope,
    normalize_category,
    normalize_question,
    normalize_sign,
    resolve_oracle_category,
)


MODEL_ID = "shahp7575/gpt2-horoscopes"

logger = logging.getLogger(__name__)


@dataclass(frozen=True)
class GenerationOptions:
    category: str = "general"
    sign: str | None = None
    temperature: float = 0.9
    top_p: float = 0.95
    top_k: int = 40
    max_new_tokens: int = 160
    seed: int | None = None


@dataclass(frozen=True)
class OracleAskOptions:
    question: str
    sign: str | None = None
    category: str | None = "auto"
    temperature: float = 0.9
    top_p: float = 0.95
    top_k: int = 40
    max_new_tokens: int = 150
    seed: int | None = None


class HoroscopeGenerator:
    def __init__(self, model_id: str | None = None) -> None:
        self._model_id = model_id or os.getenv("HOROSCOPE_MODEL_ID", MODEL_ID)
        self._tokenizer: Any | None = None
        self._model: Any | None = None
        self._torch: Any | None = None
        self._device = "cpu"
        self._load_lock = asyncio.Lock()
        self._inference_lock = asyncio.Lock()
        self._load_task: asyncio.Task[None] | None = None
        self._load_error: str | None = None

    @property
    def model_id(self) -> str:
        return self._model_id

    @property
    def is_ready(self) -> bool:
        return self._tokenizer is not None and self._model is not None

    @property
    def is_loading(self) -> bool:
        return self._load_task is not None and not self._load_task.done()

    @property
    def load_error(self) -> str | None:
        return self._load_error

    @property
    def device(self) -> str:
        return self._device

    def start_loading(self) -> None:
        if self.is_ready:
            return
        if self._load_task is None or self._load_task.done():
            self._load_task = asyncio.create_task(self._load_background())

    async def _load_background(self) -> None:
        try:
            await self.load_async()
        except Exception:
            # Error state is captured in self._load_error and logged inside load_async.
            pass

    async def load_async(self) -> None:
        if self.is_ready:
            return

        async with self._load_lock:
            if self.is_ready:
                return

            self._load_error = None
            try:
                await asyncio.to_thread(self._load_sync)
            except Exception as error:
                self._load_error = str(error)
                logger.exception("Failed to load horoscope model %s", self._model_id)
                raise

    def _load_sync(self) -> None:
        import torch
        from transformers import AutoModelForCausalLM, AutoTokenizer

        requested_device = os.getenv("HOROSCOPE_DEVICE", "cpu").lower()
        if requested_device == "auto":
            self._device = "cuda" if torch.cuda.is_available() else "cpu"
        elif requested_device == "cuda" and torch.cuda.is_available():
            self._device = "cuda"
        else:
            self._device = "cpu"

        logger.info("Loading %s on %s", self._model_id, self._device)

        tokenizer = AutoTokenizer.from_pretrained(self._model_id)
        if tokenizer.pad_token is None and tokenizer.eos_token is not None:
            tokenizer.pad_token = tokenizer.eos_token

        model = AutoModelForCausalLM.from_pretrained(self._model_id)
        model.to(self._device)
        model.eval()

        self._torch = torch
        self._tokenizer = tokenizer
        self._model = model
        logger.info("Horoscope model ready on %s", self._device)

    async def generate_async(self, options: GenerationOptions) -> dict[str, object]:
        started_at = time.perf_counter()
        category = normalize_category(options.category)
        sign = normalize_sign(options.sign)
        effective_seed = (
            options.seed if options.seed is not None else secrets.randbelow(2**31 - 1)
        )

        await self.load_async()
        async with self._inference_lock:
            horoscope_text = await asyncio.to_thread(
                self._generate_sync,
                category,
                options.temperature,
                options.top_p,
                options.top_k,
                options.max_new_tokens,
                effective_seed,
            )

        return {
            "horoscope": horoscope_text,
            "category": category,
            "sign": sign,
            "model": self._model_id,
            "device": self._device,
            "seed": effective_seed,
            "latencyMs": round((time.perf_counter() - started_at) * 1000, 1),
        }

    async def ask_async(self, options: OracleAskOptions) -> dict[str, object]:
        started_at = time.perf_counter()
        question = normalize_question(options.question)
        sign = normalize_sign(options.sign)
        resolved_category, category_inferred = resolve_oracle_category(
            question, options.category
        )
        effective_seed = (
            options.seed if options.seed is not None else secrets.randbelow(2**31 - 1)
        )

        await self.load_async()
        async with self._inference_lock:
            answer_text = await asyncio.to_thread(
                self._generate_sync,
                resolved_category,
                options.temperature,
                options.top_p,
                options.top_k,
                options.max_new_tokens,
                effective_seed,
            )

        return {
            "question": question,
            "answer": answer_text,
            "resolvedCategory": resolved_category,
            "categoryInferred": category_inferred,
            "sign": sign,
            "model": self._model_id,
            "device": self._device,
            "seed": effective_seed,
            "latencyMs": round((time.perf_counter() - started_at) * 1000, 1),
        }

    def _generate_sync(
        self,
        category: str,
        temperature: float,
        top_p: float,
        top_k: int,
        max_new_tokens: int,
        seed: int,
    ) -> str:
        prompt = build_prompt(category)
        encoded = self._tokenizer(prompt, return_tensors="pt")
        input_ids = encoded["input_ids"].to(self._device)
        attention_mask = encoded["attention_mask"].to(self._device)
        prompt_length = input_ids.shape[-1]

        self._torch.manual_seed(seed)
        if self._device == "cuda":
            self._torch.cuda.manual_seed_all(seed)

        pad_token_id = (
            self._tokenizer.pad_token_id
            if self._tokenizer.pad_token_id is not None
            else self._tokenizer.eos_token_id
        )

        with self._torch.inference_mode():
            outputs = self._model.generate(
                input_ids=input_ids,
                attention_mask=attention_mask,
                do_sample=True,
                temperature=temperature,
                top_p=top_p,
                top_k=top_k,
                max_new_tokens=max_new_tokens,
                min_new_tokens=min(32, max_new_tokens),
                repetition_penalty=1.12,
                no_repeat_ngram_size=3,
                pad_token_id=pad_token_id,
                eos_token_id=self._tokenizer.eos_token_id,
                num_return_sequences=1,
            )

        generated_tokens = outputs[0][prompt_length:]
        decoded = self._tokenizer.decode(generated_tokens, skip_special_tokens=False)
        cleaned = clean_generated_horoscope(decoded, category=category)
        if not cleaned:
            fallback = self._tokenizer.decode(
                generated_tokens, skip_special_tokens=True
            )
            cleaned = clean_generated_horoscope(fallback, category=category)
        return cleaned


def get_supported_categories() -> list[str]:
    return list(SUPPORTED_CATEGORIES)
