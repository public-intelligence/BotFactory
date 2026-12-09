# Third-Party Licenses

This inventory lists the third-party software that **Bot Factory** depends on, with its version and license, and whether the license is compatible with the project's Apache License 2.0. It supports the IDB Code for Development requirement that third-party licenses are listed and verified, and DPGA Indicator 2 (Open Licensing).

Exact versions are pinned in the `.csproj` files, `apps/frontend/package-lock.json` and `apps/agent/uv.lock`. Transitive .NET dependencies can be listed with `dotnet list package --include-transitive`.

## 1. Summary

- Every library is distributed under an open-source license compatible with Apache 2.0, mostly MIT, Apache 2.0 and BSD.
- **Hangfire** (LGPL-3.0) is used as an unmodified library, which does not affect the license of Bot Factory.
- **certifi** and **tqdm** (MPL-2.0) are used unmodified by the voice agent.
- **No proprietary component is required.** SQL Server, Google Gemini, ElevenLabs, Azure Blob Storage and the LiveKit turn-detector model are optional alternatives, each with an open default (see [`PLATFORM_INDEPENDENCE.md`](PLATFORM_INDEPENDENCE.md)).

## 2. Optional components with non-open licenses

| Component | License | Open default |
|---|---|---|
| SQL Server 2025 | Proprietary (Microsoft EULA) | PostgreSQL 17 with pgvector |
| LiveKit multilingual turn-detector model | LiveKit Model License (not OSI-approved) | Silero VAD (MIT); off by default (`TURN_DETECTOR=off`) |
| Google Gemini API | Commercial service | Any OpenAI-compatible endpoint serving an open-weight model |
| ElevenLabs API | Commercial service | Any OpenAI-compatible speech server (faster-whisper, Kokoro) |
| Azure Blob Storage | Commercial service | Azurite (MIT) |

## 3. Backend and kb-scraper (.NET, direct dependencies)

| Package | Version | License | Use |
|---|---|---|---|
| AngleSharp | 1.4.0 | MIT | Runtime |
| Azure.Storage.Blobs | 12.22.0 | MIT | Runtime |
| DotNetEnv | 3.1.1 | MIT | Runtime |
| Hangfire.AspNetCore | 1.8.23 | LGPL-3.0 | Runtime |
| Hangfire.Core | 1.8.23 | LGPL-3.0 | Runtime |
| Hangfire.SqlServer | 1.8.23 | LGPL-3.0 | Runtime (SQL Server option) |
| Hangfire.PostgreSql | See .csproj | LGPL-3.0 | Runtime (PostgreSQL, default) |
| JsonSchema.Net | 9.2.2 | MIT | Runtime |
| Livekit.Server.Sdk.Dotnet | 1.2.1 | Apache-2.0 | Runtime |
| Microsoft.AspNetCore.Authentication.JwtBearer | 10.0.5 | MIT | Runtime |
| Microsoft.AspNetCore.OpenApi | 10.0.5 | MIT | Runtime |
| Microsoft.EntityFrameworkCore.Design | 10.0.5 | MIT | Build |
| Microsoft.EntityFrameworkCore.SqlServer | 10.0.5 | MIT | Runtime (SQL Server option) |
| Npgsql.EntityFrameworkCore.PostgreSQL | See .csproj | PostgreSQL | Runtime (PostgreSQL, default) |
| Pgvector.EntityFrameworkCore | See .csproj | MIT | Runtime (PostgreSQL, default) |
| Microsoft.Extensions.ApiDescription.Server | 10.0.5 | MIT | Build |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 10.0.5 | MIT | Runtime |
| Microsoft.ML.Tokenizers | 2.0.0 | MIT | Runtime |
| Microsoft.ML.Tokenizers.Data.O200kBase | 2.0.0 | MIT | Runtime |
| Microsoft.Playwright | 1.50.0 | MIT | Runtime |
| Microsoft.SemanticKernel.Core | 1.74.0 | MIT | Runtime |
| Scalar.AspNetCore | See .csproj (pinned) | MIT | Runtime |
| Serilog.Extensions.Logging | 10.0.0 | Apache-2.0 | Runtime |
| Serilog.Formatting.Compact | 3.0.0 | Apache-2.0 | Runtime |
| Serilog.Sinks.File | 7.0.0 | Apache-2.0 | Runtime |
| SmartReader | 0.11.0 | Apache-2.0 | Runtime |
| coverlet.collector | 6.0.4 | MIT | Tests |
| Hangfire.MemoryStorage | 1.8.1.2 | Apache-2.0 | Tests |
| Microsoft.AspNetCore.Mvc.Testing | 10.0.5 | MIT | Tests |
| Microsoft.AspNetCore.SignalR.Client | 10.0.5 | MIT | Tests |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | Tests |
| Testcontainers.MsSql | 4.11.0 | MIT | Tests |
| Testcontainers.PostgreSql | See .csproj | MIT | Tests |
| xunit | 2.9.3 | Apache-2.0 | Tests |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | Tests |

All are compatible with Apache 2.0 (Hangfire: as an unmodified library).

## 4. Frontend (npm, packages shipped with the application)

50 packages ship with the frontend build. Development-only packages (Angular CLI, TypeScript, Vitest, Playwright, Tailwind CSS and others) are MIT or Apache-2.0 and are listed in `apps/frontend/package-lock.json`.

| Package | Version | License |
|---|---|---|
| @angular/common | 21.2.5 | MIT |
| @angular/compiler | 21.2.5 | MIT |
| @angular/core | 21.2.5 | MIT |
| @angular/forms | 21.2.5 | MIT |
| @angular/platform-browser | 21.2.5 | MIT |
| @angular/router | 21.2.5 | MIT |
| @bufbuild/protobuf | 1.10.1 | (Apache-2.0 AND BSD-3-Clause) |
| @livekit/mutex | 1.1.1 | Apache-2.0 |
| @livekit/protocol | 1.44.0 | Apache-2.0 |
| @microsoft/signalr | 10.0.0 | MIT |
| @public-intelligence/ui-core | 0.0.16 | Apache-2.0 |
| @standard-schema/spec | 1.1.0 | MIT |
| @types/dom-mediacapture-record | 1.0.22 | MIT |
| abort-controller | 3.0.0 | MIT |
| adler-32 | 1.3.1 | Apache-2.0 |
| cfb | 1.2.2 | Apache-2.0 |
| codepage | 1.15.0 | Apache-2.0 |
| crc-32 | 1.2.2 | Apache-2.0 |
| event-target-shim | 5.0.1 | MIT |
| events | 3.3.0 | MIT |
| eventsource | 2.0.2 | MIT |
| fetch-cookie | 2.2.0 | Unlicense |
| frac | 1.1.2 | Apache-2.0 |
| jose | 6.2.2 | MIT |
| livekit-client | 2.18.1 | Apache-2.0 |
| loglevel | 1.9.2 | MIT |
| ngx-sonner | 3.1.0 | MIT |
| node-fetch | 2.7.0 | MIT |
| psl | 1.15.0 | MIT |
| punycode | 2.3.1 | MIT |
| querystringify | 2.2.0 | MIT |
| requires-port | 1.0.0 | MIT |
| rxjs | 7.8.2 | Apache-2.0 |
| sdp | 3.2.2 | MIT |
| sdp-transform | 2.15.0 | MIT |
| set-cookie-parser | 2.7.2 | MIT |
| ssf | 0.11.2 | Apache-2.0 |
| tough-cookie | 4.1.4 | BSD-3-Clause |
| tr46 | 0.0.3 | MIT |
| tslib | 2.8.1 | 0BSD |
| typed-emitter | 2.1.0 | MIT |
| universalify | 0.2.0 | MIT |
| url-parse | 1.5.10 | MIT |
| webidl-conversions | 3.0.1 | BSD-2-Clause |
| webrtc-adapter | 9.0.4 | BSD-3-Clause |
| whatwg-url | 5.0.0 | MIT |
| wmf | 1.0.2 | Apache-2.0 |
| word | 0.3.0 | Apache-2.0 |
| ws | 7.5.10 | MIT |
| xlsx | 0.18.5 | Apache-2.0 |

## 5. Voice agent (Python, all packages in `uv.lock`)

| Package | Version | License |
|---|---|---|
| aiofiles | 25.1.0 | Apache-2.0 |
| aiohappyeyeballs | 2.6.1 | PSF-2.0 |
| aiohttp | 3.13.5 | Apache-2.0 AND MIT |
| aiosignal | 1.4.0 | Apache-2.0 |
| annotated-doc | 0.0.4 | MIT |
| annotated-types | 0.7.0 | MIT |
| anyio | 4.13.0 | MIT |
| attrs | 26.1.0 | MIT |
| av | 17.0.0 | BSD-3-Clause |
| certifi | 2026.2.25 | MPL-2.0 |
| cffi | 2.0.0 | MIT |
| charset-normalizer | 3.4.7 | MIT |
| click | 8.3.2 | BSD-3-Clause |
| colorama | 0.4.6 | BSD |
| distro | 1.9.0 | Apache-2.0 |
| docstring-parser | 0.17.0 | MIT |
| eval-type-backport | 0.3.1 | MIT |
| filelock | 3.29.0 | MIT |
| flatbuffers | 25.12.19 | Apache-2.0 |
| frozenlist | 1.8.0 | Apache-2.0 |
| fsspec | 2026.4.0 | BSD-3-Clause |
| googleapis-common-protos | 1.74.0 | Apache-2.0 |
| grpcio | 1.80.0 | Apache-2.0 |
| h11 | 0.16.0 | MIT |
| hf-xet | 1.5.0 | Apache-2.0 |
| httpcore | 1.0.9 | BSD-3-Clause |
| httpx | 0.28.1 | BSD |
| huggingface-hub | 1.15.0 | Apache-2.0 |
| idna | 3.11 | BSD-3-Clause |
| importlib-metadata | 8.7.1 | Apache-2.0 |
| iniconfig | 2.3.0 | MIT |
| jinja2 | 3.1.6 | BSD |
| jiter | 0.13.0 | MIT |
| livekit | 1.1.3 | Apache-2.0 |
| livekit-agents | 1.5.1 | Apache-2.0 |
| livekit-api | 1.1.0 | Apache-2.0 |
| livekit-blingfire | 1.1.0 | Apache-2.0 |
| livekit-plugins-elevenlabs | 1.5.1 | Apache-2.0 |
| livekit-plugins-openai | 1.5.1 | Apache-2.0 |
| livekit-plugins-silero | 1.5.1 | Apache-2.0 |
| livekit-plugins-turn-detector | 1.5.1 | Apache-2.0 |
| livekit-protocol | 1.1.5 | Apache-2.0 |
| markdown-it-py | 4.0.0 | MIT |
| markupsafe | 3.0.3 | BSD-3-Clause |
| mdurl | 0.1.2 | MIT |
| mpmath | 1.3.0 | BSD |
| multidict | 6.7.1 | Apache-2.0 |
| nest-asyncio | 1.6.0 | BSD |
| numpy | 2.4.4 | BSD-3-Clause AND 0BSD AND MIT AND Zlib AND CC0-1.0 |
| onnxruntime | 1.24.4 | MIT |
| openai | 2.31.0 | Apache-2.0 |
| opentelemetry-api | 1.39.1 | Apache-2.0 |
| opentelemetry-exporter-otlp | 1.39.1 | Apache-2.0 |
| opentelemetry-exporter-otlp-proto-common | 1.39.1 | Apache-2.0 |
| opentelemetry-exporter-otlp-proto-grpc | 1.39.1 | Apache-2.0 |
| opentelemetry-exporter-otlp-proto-http | 1.39.1 | Apache-2.0 |
| opentelemetry-proto | 1.39.1 | Apache-2.0 |
| opentelemetry-sdk | 1.39.1 | Apache-2.0 |
| opentelemetry-semantic-conventions | 0.60b1 | Apache-2.0 |
| packaging | 26.0 | Apache-2.0 OR BSD-2-Clause |
| pluggy | 1.6.0 | MIT |
| prometheus-client | 0.25.0 | Apache-2.0 AND BSD-2-Clause |
| propcache | 0.4.1 | Apache-2.0 |
| protobuf | 6.33.6 | BSD-3-Clause |
| psutil | 7.2.2 | BSD-3-Clause |
| pycparser | 3.0 | BSD-3-Clause |
| pydantic | 2.12.5 | MIT |
| pydantic-core | 2.41.5 | MIT |
| pygments | 2.20.0 | BSD-2-Clause |
| pyjwt | 2.12.1 | MIT |
| pytest | 9.1.1 | MIT |
| pyyaml | 6.0.3 | MIT |
| regex | 2026.5.9 | Apache-2.0 AND CNRI-Python |
| requests | 2.33.1 | Apache-2.0 |
| rich | 14.3.3 | MIT |
| ruff | 0.15.10 | MIT |
| safetensors | 0.7.0 | Apache-2.0 |
| shellingham | 1.5.4 | ISC |
| sniffio | 1.3.1 | Apache-2.0 OR MIT |
| sounddevice | 0.5.5 | MIT |
| sympy | 1.14.0 | BSD |
| tokenizers | 0.22.2 | Apache-2.0 |
| tqdm | 4.67.3 | MPL-2.0 AND MIT |
| transformers | 5.8.1 | Apache-2.0 |
| typer | 0.24.1 | MIT |
| types-protobuf | 7.34.1.20260408 | Apache-2.0 |
| typing-extensions | 4.15.0 | PSF-2.0 |
| typing-inspection | 0.4.2 | MIT |
| urllib3 | 2.6.3 | MIT |
| watchfiles | 1.1.1 | MIT |
| yarl | 1.23.0 | Apache-2.0 |
| zipp | 3.23.0 | MIT |

## 6. Container images and models

| Component | Version | License |
|---|---|---|
| pgvector/pgvector (PostgreSQL with pgvector) | pg17 | PostgreSQL License |
| livekit/livekit-server | v1.10.1 | Apache-2.0 |
| Redis | 7.2-alpine | BSD-3-Clause |
| Valkey | 8 | BSD-3-Clause |
| Azurite | latest | MIT |
| nginx | 1.27-alpine | BSD-2-Clause |
| node | 22-alpine | MIT |
| .NET SDK and ASP.NET runtime | 10.0 | MIT |
| python | 3.12-slim | PSF-2.0 |
| Playwright for .NET | v1.50.0-noble | Apache-2.0 |
| Speaches (OpenAI-compatible speech server) | latest | MIT |
| faster-whisper models | — | MIT |
| Kokoro-82M voice model | — | Apache-2.0 |
| Silero VAD model | — | MIT |
| SQL Server (optional) | 2025-latest | Proprietary |
| LiveKit turn-detector model (optional) | — | LiveKit Model License |
