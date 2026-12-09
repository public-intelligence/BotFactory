# Platform Independence and Open Alternatives

This document maps every external or proprietary dependency in **Bot Factory**, its implementation in the repository, the open-source alternative, and how to switch to it. It supports DPGA Indicator 4 (Platform Independence) and the IDB Code for Development requirement that tools can run without components under private or commercial licenses.

Bot Factory's own source code (backend API, Angular frontend, Python voice agent, and Playwright web scraper) is licensed under the **Apache License 2.0**. **No closed component is mandatory:** every proprietary service is optional and has an open alternative that is selected by configuration, without code changes.

## 1. Component Inventory

| Component | Default in the open stack | Optional proprietary alternative | How to switch | Status |
|---|---|---|---|---|
| **Chat language model** | Any OpenAI-compatible `/v1/chat/completions` endpoint serving an open-weight model (e.g., **Apertus** via the Public AI Inference Utility, self-hosted **vLLM**, or **Ollama**) | Google Gemini | Per organization, in the admin panel (Settings → Language model): provider, base URL, model name and key. The backend talks to every provider through the provider-neutral `ILlmChatService` interface. | **Done** |
| **Embeddings** | Any OpenAI-compatible `/v1/embeddings` endpoint serving an open-weight embedding model | Google Gemini (`gemini-embedding-001`) | Per organization (Settings → Embedding model). Changing the model or its dimension triggers a reindex of the organization's knowledge base. | **Done** |
| **Database & vector search** | **PostgreSQL 17 + pgvector** (PostgreSQL License) | SQL Server 2025 | `Database__Provider=PostgreSql` (default) or `SqlServer`, plus the connection string. Each provider has its own EF Core migrations. | **Done** |
| **Background job queue** | Hangfire (LGPL-3.0) on PostgreSQL storage (`Hangfire.PostgreSql`) | Hangfire on SQL Server storage | Follows `Database__Provider` | **Done** |
| **Speech-to-text & text-to-speech** | Any OpenAI-compatible speech server (e.g., self-hosted **faster-whisper** for transcription and **Kokoro** or **Piper** for synthesis, served by Speaches), through the LiveKit OpenAI plugin | ElevenLabs | Per organization (Settings → Voice): provider, base URL, model and voice. Text-only assistants (`EnableVoice=false`) need no speech provider at all. | **Done** |
| **End-of-turn detection** | **Silero VAD** (MIT) | LiveKit multilingual turn-detector model (LiveKit Model License, not OSI-approved) | `TURN_DETECTOR=off` (default) or `multilingual` in the voice agent | **Done** |
| **Object storage** | **Azurite** (MIT), deployed by the production stack in `deploy/` | Azure Blob Storage | Storage connection string | **Done.** A native filesystem or S3-compatible backend (MinIO, Garage) is planned. |
| **Real-time voice transport** | **LiveKit server** (Apache-2.0) with **Redis 7.2** or **Valkey** (BSD-3-Clause) | — | — | **Done** |
| **Identity provider** | **GOB-ID** (Apache-2.0), behind the `IAuthProvider` interface | — | `Auth` settings | **Done.** A generic OpenID Connect provider (Keycloak, Authentik) is planned. |
| **Frontend UI components** | `@public-intelligence/ui-core` (Apache-2.0), published on the public npm registry | — | — | **Done** |
| **Web scraping** | **Playwright** (Apache-2.0) with Chromium | — | — | **Done** |

## 2. Open Models Without Native Function Calling

In Bot Factory, knowledge-base search is implemented as a tool (`KbSearchToolHandler`). Some open-weight language models do not support native tool calling reliably. For those models:

- **Retrieve-before-generate:** when the configured model does not support tool calling, the backend runs knowledge-base retrieval before generation and injects the retrieved passages into the prompt. The deterministic `GroundingGate` still verifies figures, phone numbers, emails and links against the sources.
- **Reusable components:** `WrittenToolCall` (parses text-formatted tool calls), `ToolInstructionPrompt` and `ToolArgumentValidator` (JSON Schema validation).
- **Institutional REST tools** require a model with native tool calling or compatible structured output.

## 3. Open-Stack Configuration

[`docker-compose.open.yml`](../docker-compose.open.yml) runs the whole platform with open components only:

- PostgreSQL 17 with pgvector;
- Azurite for object storage;
- LiveKit server with Valkey;
- a self-hosted OpenAI-compatible speech server (faster-whisper and Kokoro);
- an OpenAI-compatible language and embedding endpoint: the Public AI Inference Utility (Apertus) or a local Ollama or vLLM service.

```bash
cp deploy/bot_factory/.env.example .env      # then set the open-model endpoint and keys
docker compose -f docker-compose.open.yml up -d
```

A recorded demonstration of an assistant running end to end on this stack, without proprietary AI, speech or database services, is linked from the [evidence page](https://publicintelligence.ai/bot-factory/dpg).

## 4. Safety Filtering With Open Models

Commercial providers apply their own safety filters to inputs and outputs. Open-weight models served by the institution do not necessarily include them. In both cases, Bot Factory's own controls apply: curated knowledge bases, required grounding, allowed origins, rate limits and the [Content Policy](../CONTENT_POLICY.md). Institutions that use open models should choose models with safety alignment and review the conversation history regularly.
