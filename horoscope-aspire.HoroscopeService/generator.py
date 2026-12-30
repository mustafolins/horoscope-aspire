import asyncio
import ctypes
import importlib
import logging
import os
from pathlib import Path
import secrets
import sys
import time
from dataclasses import dataclass
from typing import Any

from formatting import (
    SUPPORTED_CATEGORIES,
    build_horoscope_messages,
    build_oracle_messages,
    clean_generated_horoscope,
    normalize_category,
    normalize_question,
    normalize_sign,
    resolve_oracle_category,
)


MODEL_ID = "Qwen/Qwen2.5-3B-Instruct-GGUF"
MODEL_FILENAME = "qwen2.5-3b-instruct-q4_k_m.gguf"

logger = logging.getLogger(__name__)

_CUDA_PRELOAD_LIBS: tuple[tuple[str, tuple[str, ...]], ...] = (
    ("nvidia.cuda_runtime", ("libcudart.so.12",)),
    ("nvidia.cublas", ("libcublasLt.so.12", "libcublas.so.12")),
)
_PRELOADED_CUDA_HANDLES: list[ctypes.CDLL] = []


def _preload_cuda_libraries() -> None:
    """Preload pip-installed NVIDIA CUDA shared libraries on Linux so llama_cpp resolves them."""
    if sys.platform != "linux" or _PRELOADED_CUDA_HANDLES:
        return

    for package_name, lib_names in _CUDA_PRELOAD_LIBS:
        try:
            package = importlib.import_module(package_name)
        except ImportError:
            continue

        package_paths = getattr(package, "__path__", None)
        if not package_paths:
            continue

        for base_path in package_paths:
            lib_dir = Path(base_path) / "lib"
            if not lib_dir.is_dir():
                continue
            for lib_name in lib_names:
                candidate = lib_dir / lib_name
                if candidate.is_file():
                    try:
                        handle = ctypes.CDLL(str(candidate), mode=ctypes.RTLD_GLOBAL)
                        _PRELOADED_CUDA_HANDLES.append(handle)
                    except OSError as error:
                        logger.debug("Could not preload %s: %s", candidate, error)


@dataclass(frozen=True)
class GenerationOptions:
    category: str = "general"
    sign: str | None = None
    temperature: float = 0.8
    top_p: float = 0.95
    top_k: int = 40
    max_new_tokens: int = 320
    seed: int | None = None


@dataclass(frozen=True)
class OracleAskOptions:
    question: str
    sign: str | None = None
    category: str | None = "auto"
    temperature: float = 0.8
    top_p: float = 0.95
    top_k: int = 40
    max_new_tokens: int = 300
    seed: int | None = None


class HoroscopeGenerator:
    def __init__(
        self,
        model_id: str | None = None,
        model_filename: str | None = None,
    ) -> None:
        self._model_id = model_id or os.getenv("HOROSCOPE_MODEL_ID", MODEL_ID)
        self._model_filename = model_filename or os.getenv(
            "HOROSCOPE_MODEL_FILE", MODEL_FILENAME
        )
        self._llm: Any | None = None
        self._device = "cpu"
        self._load_lock = asyncio.Lock()
        self._inference_lock = asyncio.Lock()
        self._load_task: asyncio.Task[None] | None = None
        self._load_error: str | None = None

    @property
    def model_id(self) -> str:
        return self._model_id

    @property
    def model_filename(self) -> str:
        return self._model_filename

    @property
    def is_ready(self) -> bool:
        return self._llm is not None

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
        _preload_cuda_libraries()

        from huggingface_hub import hf_hub_download
        import llama_cpp

        requested_device = os.getenv("HOROSCOPE_DEVICE", "auto").strip().lower()
        want_gpu = requested_device in ("auto", "cuda")
        gpu_supported = bool(
            want_gpu and llama_cpp.llama_supports_gpu_offload()
        )

        logger.info(
            "Resolving GGUF model %s (%s)", self._model_id, self._model_filename
        )
        model_path = hf_hub_download(
            repo_id=self._model_id,
            filename=self._model_filename,
        )

        if gpu_supported:
            try:
                logger.info(
                    "Loading %s (%s) with GPU offload",
                    self._model_id,
                    self._model_filename,
                )
                self._llm = llama_cpp.Llama(
                    model_path=model_path,
                    n_ctx=2048,
                    n_gpu_layers=-1,
                    seed=-1,
                    verbose=False,
                )
                self._device = "cuda"
                logger.info("Horoscope model ready on %s", self._device)
                return
            except Exception as error:
                logger.warning(
                    "GPU offload initialization failed (%s); falling back to CPU.",
                    error,
                )

        logger.info(
            "Loading %s (%s) on cpu",
            self._model_id,
            self._model_filename,
        )
        self._llm = llama_cpp.Llama(
            model_path=model_path,
            n_ctx=2048,
            n_gpu_layers=0,
            seed=-1,
            verbose=False,
        )
        self._device = "cpu"
        logger.info("Horoscope model ready on %s", self._device)

    async def generate_async(self, options: GenerationOptions) -> dict[str, object]:
        started_at = time.perf_counter()
        category = normalize_category(options.category)
        sign = normalize_sign(options.sign)
        effective_seed = (
            options.seed if options.seed is not None else secrets.randbelow(2**31 - 1)
        )
        messages = build_horoscope_messages(category, sign)

        await self.load_async()
        async with self._inference_lock:
            horoscope_text = await asyncio.to_thread(
                self._generate_sync,
                messages,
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
        messages = build_oracle_messages(question, resolved_category, sign)

        await self.load_async()
        async with self._inference_lock:
            answer_text = await asyncio.to_thread(
                self._generate_sync,
                messages,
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
        messages: list[dict[str, str]],
        category: str,
        temperature: float,
        top_p: float,
        top_k: int,
        max_new_tokens: int,
        seed: int,
    ) -> str:
        completion = self._llm.create_chat_completion(
            messages=messages,
            temperature=temperature,
            top_p=top_p,
            top_k=top_k,
            max_tokens=max_new_tokens,
            repeat_penalty=1.1,
            seed=seed,
        )
        choices = completion.get("choices") or []
        raw_text = ""
        if choices:
            message = choices[0].get("message") or {}
            raw_text = message.get("content") or ""
        return clean_generated_horoscope(raw_text, category=category)


def get_supported_categories() -> list[str]:
    return list(SUPPORTED_CATEGORIES)
