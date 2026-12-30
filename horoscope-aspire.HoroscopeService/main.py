from fastapi import FastAPI, HTTPException
from fastapi.responses import JSONResponse
from pydantic import BaseModel, ConfigDict, Field

from formatting import (
    InvalidCategoryError,
    InvalidQuestionError,
    InvalidSignError,
    normalize_category,
    normalize_question,
    normalize_sign,
    resolve_oracle_category,
)
from generator import (
    GenerationOptions,
    HoroscopeGenerator,
    OracleAskOptions,
    get_supported_categories,
)


generator = HoroscopeGenerator()
app = FastAPI(title="Horoscope Inference Service")


class GenerateHoroscopeRequest(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    category: str = Field(default="general")
    sign: str | None = Field(default=None)
    temperature: float = Field(default=0.8, ge=0.2, le=1.5)
    top_p: float = Field(default=0.95, alias="topP", ge=0.1, le=1.0)
    top_k: int = Field(default=40, alias="topK", ge=1, le=100)
    max_new_tokens: int = Field(default=320, alias="maxNewTokens", ge=80, le=512)
    seed: int | None = Field(default=None, ge=0, le=2_147_483_647)


class AskOracleRequest(BaseModel):
    model_config = ConfigDict(populate_by_name=True)

    question: str
    sign: str | None = Field(default=None)
    category: str | None = Field(default="auto")
    temperature: float = Field(default=0.8, ge=0.2, le=1.5)
    top_p: float = Field(default=0.95, alias="topP", ge=0.1, le=1.0)
    top_k: int = Field(default=40, alias="topK", ge=1, le=100)
    max_new_tokens: int = Field(default=300, alias="maxNewTokens", ge=80, le=512)
    seed: int | None = Field(default=None, ge=0, le=2_147_483_647)


@app.get("/health")
async def health() -> dict[str, str]:
    return {"status": "healthy"}


@app.get("/ready")
async def ready() -> JSONResponse:
    payload = {
        "ready": generator.is_ready,
        "loading": generator.is_loading,
        "model": generator.model_id,
        "device": generator.device,
        "categories": get_supported_categories(),
        "error": generator.load_error,
    }
    return JSONResponse(payload, status_code=200 if generator.is_ready else 503)


@app.post("/warmup", status_code=202)
async def warmup() -> dict[str, str]:
    generator.start_loading()
    return {"status": "ready" if generator.is_ready else "loading"}


@app.post("/generate")
async def generate(request: GenerateHoroscopeRequest) -> dict[str, object]:
    try:
        category = normalize_category(request.category)
        sign = normalize_sign(request.sign)
    except (InvalidCategoryError, InvalidSignError) as error:
        raise HTTPException(status_code=400, detail=str(error)) from error

    options = GenerationOptions(
        category=category,
        sign=sign,
        temperature=request.temperature,
        top_p=request.top_p,
        top_k=request.top_k,
        max_new_tokens=request.max_new_tokens,
        seed=request.seed,
    )

    try:
        return await generator.generate_async(options)
    except Exception as error:
        raise HTTPException(
            status_code=503,
            detail=f"Horoscope generation failed: {error}",
        ) from error


@app.post("/ask")
async def ask(request: AskOracleRequest) -> dict[str, object]:
    try:
        question = normalize_question(request.question)
        sign = normalize_sign(request.sign)
        resolved_category, category_inferred = resolve_oracle_category(
            question, request.category
        )
    except (InvalidQuestionError, InvalidCategoryError, InvalidSignError) as error:
        raise HTTPException(status_code=400, detail=str(error)) from error

    options = OracleAskOptions(
        question=question,
        sign=sign,
        category="auto" if category_inferred else resolved_category,
        temperature=request.temperature,
        top_p=request.top_p,
        top_k=request.top_k,
        max_new_tokens=request.max_new_tokens,
        seed=request.seed,
    )

    try:
        return await generator.ask_async(options)
    except Exception as error:
        raise HTTPException(
            status_code=503,
            detail=f"Horoscope oracle consultation failed: {error}",
        ) from error
