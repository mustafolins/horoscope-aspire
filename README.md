# Horoscope Aspire

A distributed horoscope generator built with .NET Aspire, Blazor Interactive Server, and a local Python FastAPI inference sidecar running [`Qwen/Qwen2.5-3B-Instruct-GGUF`](https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF) (`qwen2.5-3b-instruct-q4_k_m.gguf`) via [`llama-cpp-python`](https://github.com/abetlen/llama-cpp-python).

Select any of the 12 zodiac signs (or look up your sign by birth date), choose a reading category, and generate deterministic daily readings, fresh creative horoscopes, or direct oracle answers completely locally with automatic GPU acceleration and CPU fallback.

## Features

- Responsive Celestial Observatory Blazor Interactive Server UI for all 12 zodiac signs
- Birth-date quick-finder with accurate zodiac boundary handling (including Capricorn year-wrap and Feb 29 leap day)
- **Sign-aware multi-paragraph readings**: prompts incorporate each zodiac sign's astrological profile (element, modality, ruling planet, and motto) across five categories (`general`, `career`, `love`, `wellness`, and `birthday`)
- **Ask the Horoscope Oracle**: true question-answering for free-form questions (3–280 characters) with suggested starter prompts, automatic keyword-based category routing (`auto`) or manual focus override, sign-aware guidance, and recent Q&A consultation history
- Deterministic daily readings via SHA-256 seeded generation (`DailySeedCalculator`) alongside fresh unseeded summonings
- Collapsible Oracle Tuning controls (temperature `0.40–1.30`, max token length `120–480`) plus a Session Reading Journal with copy-to-clipboard support
- Background model warm-up and readiness status reporting without blocking initial app startup
- Chat-instruct prompt formatting and post-processing cleanup for ChatML tokens, stray markdown, preserved multi-paragraph breaks, and truncated endings
- Same-origin Web API proxy endpoints with generous HTTP resilience timeouts for first-run downloads and local inference
- Aspire health checks, service discovery, structured logs, traces, and local Python (`uv`) resource orchestration

## Architecture

```mermaid
flowchart LR
	Browser["Browser"] --> Web["webfrontend\nBlazor Interactive Server"]
	Web --> Horoscope["horoscopeservice\nFastAPI + llama.cpp (Qwen2.5-3B-Instruct)"]
	Horoscope --> HF["Hugging Face model cache"]
```

| Resource | Technology | Responsibility |
| --- | --- | --- |
| `horoscope-aspire.AppHost` | .NET Aspire | Resource graph and local orchestration (`AddUvicornApp` + `WithUv`) |
| `horoscope-aspire.Web` | Blazor Interactive Server (MVVM) | Modular Celestial Observatory UI, `INotifyPropertyChanged` ViewModels, daily seed calculation, and same-origin `/api/horoscope/*` proxies |
| `horoscope-aspire.HoroscopeService` | Python + FastAPI + llama-cpp-python | Local `Qwen/Qwen2.5-3B-Instruct-GGUF` chat-completion sidecar with auto GPU/CPU offload |
| `horoscope-aspire.ServiceDefaults` | .NET | Health checks, service discovery, HTTP resilience, and OpenTelemetry |
| `horoscope-aspire.Tests` | NUnit + bUnit + Aspire testing | Unit tests (catalog, seeds, client, ViewModels), bUnit component tests, and distributed integration tests |

### Frontend MVVM Architecture

`horoscope-aspire.Web` follows a modular MVVM structure separating presentation, state, and browser interop:

- **ViewModels (`ViewModels/`)**: Built on `ViewModelBase` (`INotifyPropertyChanged`). `HoroscopeObservatoryViewModel` orchestrates generation, clipboard copy, and error state by composing five focused sub-ViewModels:
  - `SidecarReadinessViewModel` — background `/warmup` trigger and `PeriodicTimer` polling of `/ready`
  - `ZodiacSelectionViewModel` — selected zodiac sign and birth-date quick-finder state with day clamping
  - `OracleTuningViewModel` — category selection, Daily vs. Fresh mode, and clamped temperature/token controls
  - `OracleQuestionViewModel` — Ask the Horoscope Oracle question validation (`3..280` chars), starter prompts, auto/manual focus routing, consultation history (up to 15 entries), and answer copy state
  - `ReadingJournalViewModel` — capped session reading history (up to 25 entries) and active selection
- **Browser Interop (`Services/IObservatoryInterop.cs`, `ObservatoryInterop.cs`, `wwwroot/js/observatoryInterop.js`)**: Scoped JS module wrapper for clipboard copying and smooth scrolling, mockable in unit tests.
- **Modular Components (`Components/Observatory/`)**: Thin Razor components inheriting from `ViewModelComponentBase` (which subscribes to observed ViewModels and calls `StateHasChanged` safely):
  - `ObservatoryHero`, `ZodiacWheel`, `BirthdayFinder`, `SignDossier`
  - `OracleConsole`, `OracleTuningPanel`, `ReadingCard`, `OracleQuestionBox`, `ReadingJournal`
  - Composed together inside the slim `Components/Pages/Home.razor` shell.

## Prerequisites

- .NET 10 SDK
- Aspire CLI 13.5 or newer
- [`uv`](https://docs.astral.sh/uv/) for the Python horoscope inference sidecar (Python 3.12 is managed automatically by `uv`)
- Internet access on the first run to install Python dependencies and download the GGUF model weights

No container runtime is required—all services run natively on the local host.

Install `uv` on Linux or macOS if needed:

```sh
curl -LsSf https://astral.sh/uv/install.sh | sh
```

## Run Locally

From the repository root:

```sh
dotnet restore
aspire run
```

To start the application in the background instead:

```sh
aspire start
```

Aspire creates the Python virtual environment, syncs `horoscope-aspire.HoroscopeService` via `uv`, starts `horoscopeservice`, waits for its `/health` check, and launches `webfrontend`. Open the `webfrontend` URL shown in the Aspire dashboard or returned by `aspire ps`.

Useful lifecycle commands:

```sh
aspire ps
aspire wait webfrontend
aspire logs horoscopeservice
aspire logs webfrontend
aspire stop
```

### First-Run Model Download

The quantized `Qwen2.5-3B-Instruct` GGUF weights are downloaded lazily via `huggingface-hub` on the first warm-up or generation request and cached outside the repository:

| Model | File | Trigger | Approximate size | Linux cache location |
| --- | --- | --- | ---: | --- |
| `Qwen/Qwen2.5-3B-Instruct-GGUF` | `qwen2.5-3b-instruct-q4_k_m.gguf` | `/api/horoscope/warmup` or first `/api/horoscope/generate` | ~2 GB | `~/.local/share/horoscope-aspire/models/huggingface` |

`AppHost.cs` passes `HF_HOME` pointing to `<LocalApplicationData>/horoscope-aspire/models/huggingface`, so model weights are never committed to the repository and persist across restarts. Until warm-up finishes, `/api/horoscope/ready` returns `503 Service Unavailable` with `"loading": true` while the rest of the web UI remains responsive.

## API Endpoints

### Web App Proxy Endpoints (`webfrontend`)

The Blazor frontend exposes same-origin endpoints backed by `HoroscopeClient` and Aspire service discovery (`https+http://horoscopeservice`):

```text
GET  /api/horoscope/ready
POST /api/horoscope/warmup
POST /api/horoscope/generate
POST /api/horoscope/ask
```

- `GET /api/horoscope/ready` — Returns `200 OK` when the model is loaded or `503 Service Unavailable` while unloaded/warming, with JSON fields `ready`, `loading`, `model`, `device`, `categories`, and `error`.
- `POST /api/horoscope/warmup` — Triggers background model loading and returns `202 Accepted` with `{"status":"loading"}` or `{"status":"ready"}`.
- `POST /api/horoscope/generate` — Validates `category` and optional `sign`, forwards generation parameters to `horoscopeservice`, and returns `200 OK` with `horoscope`, `category`, `sign`, `model`, `device`, `seed`, and `latencyMs`. Invalid categories or signs return `400 Bad Request`.
- `POST /api/horoscope/ask` — Validates `question` (`3..280` chars), optional `category` (`auto` or one of the 5 supported categories), and optional `sign`, routes the question to `horoscopeservice` `/ask`, and returns `200 OK` with `question`, `answer`, `resolvedCategory`, `categoryInferred`, `sign`, `model`, `device`, `seed`, and `latencyMs`. Invalid questions, categories, or signs return `400 Bad Request`.

Example generation request:

```json
{
  "category": "career",
  "sign": "capricorn",
  "temperature": 0.8,
  "topP": 0.95,
  "topK": 40,
  "maxNewTokens": 320,
  "seed": 123456
}
```

Example Ask the Oracle request:

```json
{
  "question": "Should I take the leap on a new career opportunity this month?",
  "sign": "scorpio",
  "category": "auto",
  "temperature": 0.8,
  "maxNewTokens": 300
}
```

### Python Sidecar Endpoints (`horoscopeservice`)

The FastAPI service exposes:

```text
GET  /health
GET  /ready
POST /warmup
POST /generate
POST /ask
```

`/health` always responds `200 OK` immediately without loading the model so Aspire orchestration does not block on first-run model downloads.

## Build And Test

Build the .NET solution:

```sh
dotnet build horoscope-aspire.sln
```

Run the .NET unit, component, and Aspire distributed tests:

```sh
dotnet test horoscope-aspire.Tests/horoscope-aspire.Tests.csproj
```

Run the Python sidecar unit tests:

```sh
pushd horoscope-aspire.HoroscopeService
uv run python -m unittest discover -s tests -v
popd
```

Both the .NET and Python unit/integration test suites validate routing, prompt formatting, zodiac/seed logic, and request validation without downloading the ~2 GB GGUF model weights.

## Configuration

`horoscope-aspire.AppHost/AppHost.cs` configures the Python sidecar environment:

```text
UVICORN_HOST=0.0.0.0
UVICORN_WORKERS=1
HOROSCOPE_DEVICE=auto
HF_HOME=<local application data>/horoscope-aspire/models/huggingface
```

Optional overrides supported by `horoscope-aspire.HoroscopeService`:

- `HOROSCOPE_DEVICE`: `auto` (default — uses GPU offload when supported and falls back to CPU), `cuda`, or `cpu`
- `HOROSCOPE_MODEL_ID`: defaults to `Qwen/Qwen2.5-3B-Instruct-GGUF`
- `HOROSCOPE_MODEL_FILE`: defaults to `qwen2.5-3b-instruct-q4_k_m.gguf`

Keep `UVICORN_WORKERS=1` so only a single copy of the model is loaded into memory.

## Troubleshooting

### Model remains in warming state or first reading takes longer than usual

Check readiness and sidecar logs:

```sh
aspire logs horoscopeservice
```

The first warm-up downloads ~2 GB from Hugging Face (`qwen2.5-3b-instruct-q4_k_m.gguf`) and loads the model with `llama-cpp-python` (automatically offloading to GPU when available, or falling back cleanly to CPU). Subsequent runs load from the local `HF_HOME` cache in a few seconds. `horoscope-aspire.Web/Program.cs` configures 120s per-attempt / 180s total HTTP resilience timeouts to accommodate first-run downloads and local inference.

### Python environment sync issues

Re-sync the `uv` environment directly in the sidecar directory:

```sh
pushd horoscope-aspire.HoroscopeService
uv sync
popd
```

## Third-Party Models And Attribution

- [`Qwen/Qwen2.5-3B-Instruct-GGUF`](https://huggingface.co/Qwen/Qwen2.5-3B-Instruct-GGUF) on Hugging Face provides the quantized `Qwen2.5-3B-Instruct` weights (`qwen2.5-3b-instruct-q4_k_m.gguf`) by the Qwen team.
- Built with [.NET Aspire](https://learn.microsoft.com/dotnet/aspire/), [FastAPI](https://fastapi.tiangolo.com/), [`llama-cpp-python`](https://github.com/abetlen/llama-cpp-python), and [`huggingface-hub`](https://huggingface.co/docs/huggingface_hub/).

Generated horoscopes are produced by a language model for entertainment purposes only.
