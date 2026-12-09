# Bot Factory

[![License: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

*Léelo en español: [README.es.md](README.es.md)*

Open-source, multi-tenant platform to create, test, publish and operate **AI voice and chat assistants for public institutions**, grounded in each institution's approved knowledge. Bot Factory is the conversational AI module of [GovOS](https://publicintelligence.ai/govos), the open-source digital public infrastructure developed by the Center for Public Intelligence (CPI).

- [Description and context](#description-and-context)
- [Overview](#overview)
- [Architecture](#architecture)
- [Repository structure](#repository-structure)
- [Tech stack](#tech-stack)
- [Getting started](#getting-started)
- [Configuration](#configuration)
- [Testing](#testing)
- [Deployment](#deployment)
- [Contributing](#contributing)
- [Third-party software](#third-party-software)
- [Authors](#authors)
- [License](#license)
- [Additional resources](#additional-resources)
- [Vision](#vision)

## Description and context

Bot Factory is an open-source platform that lets public institutions create, test, publish and operate conversational assistants that answer people's questions about government services, by text and by voice.

**What it does.** Staff build each assistant from the institution's own approved sources (documents and web pages), connect it to other government systems through read-only tools, and publish it on a public chat page or as a widget on the institution's website. Many institutions share one platform, and each keeps its assistants, knowledge, conversations and provider keys isolated from the others. The platform is model-agnostic: each institution chooses its language model, embedding model and speech services, including open-weight models it can run on its own infrastructure.

**Context.** Bot Factory is developed and maintained by the Center for Public Intelligence (CPI), a non-profit research and implementation lab based in Santo Domingo, Dominican Republic, as the voice and AI service layer (VOZ) of GovOS, an open digital public infrastructure for government services described in the vision paper *The Operative Republic*. It was first built for government services in the Dominican Republic and can be deployed by any government.

**Challenges it addresses.**

- **Duplicated effort.** Instead of each institution building or buying its own chatbot, institutions share one platform with common standards.
- **Made-up answers.** An optional required-grounding mode makes the assistant consult approved sources before answering and removes figures, phone numbers, emails and links that are not in them.
- **Vendor lock-in.** Models and speech services are configuration, not code: an institution can switch providers or run open models without rebuilding its assistants.
- **Access for everyone.** A voice channel lets people ask by speaking and hear the answer, not only by reading and typing.
- **Oversight.** Every configuration change is audited, and every conversation keeps per-turn telemetry.

## Overview

Bot Factory lets many organizations share one platform while each keeps its own bots, knowledge, conversations, tools and provider keys, isolated from the others.

- **Multi-tenant by design.** The organization comes from the signed-in user's token, issued by the GOB-ID identity provider. Every query is filtered by organization.
- **Knowledge base.**
  - Sources: `.txt` files (up to 5 MB) and web pages, which the kb-scraper renders.
  - Indexing: the content is split into chunks, embedded with the configured embedding model and searched with vector search (pgvector on PostgreSQL, or native vector search on SQL Server).
- **Chat.**
  - Answers stream over SignalR from the configured language model: any OpenAI-compatible endpoint (for example Apertus through the Public AI Inference Utility, vLLM or Ollama) or Google Gemini.
  - The model can call tools: knowledge search and configurable REST tools. For models without native tool calling, the backend retrieves knowledge before generating.
  - An optional required-grounding mode makes the bot consult a source before answering, and checks figures, phone numbers and links against the sources.
- **Voice.** Calls run on LiveKit. A Python agent handles voice activity detection, end-of-turn detection, speech-to-text and text-to-speech, and reuses the same chat engine as text. Speech runs on any OpenAI-compatible speech server (for example faster-whisper and Kokoro, self-hosted) or on ElevenLabs.
- **Public access.** Published bots get a public chat page and an embeddable widget, with short-lived anonymous tokens and per-bot allowed origins.
- **Admin panel.** It manages bots, knowledge, tools and per-organization settings (model and speech providers, keys, error messages, branding), and shows a chat history with per-turn telemetry and token usage.

## Architecture

```
 Browser: admin panel · public chat · embedded widget
        │  HTTPS: REST (/api) and SignalR (/hubs)
        ▼
 Frontend (Angular) ───▶ Backend API (.NET 10) ───▶ PostgreSQL + pgvector, or SQL Server 2025 (data, vectors, background jobs)
                           │    │    │    └──────▶ Blob storage (Azurite or Azure Blob): files, logos, sounds
                           │    │    └───────────▶ Language and embedding models (OpenAI-compatible or Gemini)
                           │    └────────────────▶ kb-scraper (renders web pages for the knowledge base)
                           └─────────────────────▶ LiveKit (voice rooms)
                                                      │
                            Voice agent (Python) ◀────┘ ───▶ Speech-to-text and text-to-speech (OpenAI-compatible or ElevenLabs)
                            calls back the API at /livekit/chat/turn
```

## Repository structure

```
apps/
  backend/      .NET 10 API: BotFactory.Api, BotFactory.Core, BotFactory.Infrastructure, BotFactory.Tests
  frontend/     Angular 21 app: admin panel, public chat and embeddable widget
  agent/        Python LiveKit voice agent
  kb-scraper/   .NET 10 service that renders web pages with Playwright
deploy/         Docker Compose stack, nginx configuration and deployment guide
docs/           Use cases, user manuals, standards, platform independence, data inventory and technical notes
planning/       Design and planning documents
tools/          Development helpers (embed test harness)
examples/       Integration examples
```

Each app has its own README with more detail: [backend](apps/backend/README.md), [frontend](apps/frontend/README.md), [agent](apps/agent/README.md).

## Tech stack

| Component | Stack |
|---|---|
| Backend | .NET 10 Minimal API, EF Core with PostgreSQL + pgvector or SQL Server 2025, SignalR, Hangfire (background jobs), JWT and session cookies |
| Frontend | Angular 21 (zoneless, signals), Tailwind CSS 3.4, `@public-intelligence/ui-core`, client generated from the OpenAPI spec, Vitest and Playwright |
| Voice agent | Python 3.12, LiveKit Agents 1.5, Silero VAD, optional LiveKit turn detector, OpenAI-compatible or ElevenLabs speech, httpx, uv |
| KB scraper | .NET 10, Playwright (Chromium) |
| Infrastructure | PostgreSQL 17 with pgvector (or SQL Server 2025), Azurite (or Azure Blob Storage), LiveKit server with Redis 7.2 or Valkey, Docker Compose, nginx |
| AI providers | Configurable per organization: OpenAI-compatible endpoints (Apertus, vLLM, Ollama, faster-whisper, Kokoro) or Google Gemini and ElevenLabs |

## Getting started

### Prerequisites

- .NET 10 SDK
- Node.js 22 and npm
- Python 3.12 and [uv](https://docs.astral.sh/uv/) (only for the voice agent)
- Docker

Every package installs from public registries (NuGet, npm and PyPI). No private credentials are needed.

### Dependencies

#### Operating system

The services run as Linux containers. To build and run them from source, use Linux, macOS or Windows with the tools below. On Windows, voice needs the LiveKit override described in [Run locally](#run-locally).

#### Build tools

| Tool | Version | Needed for |
|---|---|---|
| .NET SDK | 10.0 | Backend and kb-scraper |
| Node.js and npm | 22 | Frontend |
| Python | 3.12 (3.11 or later) | Voice agent |
| uv | Latest | Voice agent dependencies (`uv.lock`) |
| Docker Engine and Docker Compose | Compose v2 | Infrastructure services and backend integration tests (Testcontainers) |
| GNU Make | Any | Shortcuts in the `Makefile` (optional) |

#### External dependencies

| Dependency | Version | Purpose | Required |
|---|---|---|---|
| PostgreSQL with pgvector | 17 with pgvector 0.8 (`pgvector/pgvector:pg17`) | Database, vector search and background jobs | Yes (default) |
| SQL Server | 2025 | Alternative database for institutions that already run it | No |
| Blob storage: Azurite or Azure Blob Storage | Azurite latest; `Azure.Storage.Blobs` 12.22.0 | Logos and knowledge files | Yes |
| LiveKit server | 1.10.1 | Real-time voice | For voice |
| Redis or Valkey | Redis 7.2 or Valkey 8 | LiveKit in local development | Local development only |
| Chromium through Playwright | 1.50.0 | Renders web pages added as knowledge sources | For web sources |
| nginx | 1.27 | Serves the frontend and terminates TLS for LiveKit | Deployment |
| Language model | Any OpenAI-compatible `/v1/chat/completions` endpoint, or Google Gemini | Answers | Yes, configured per organization |
| Embedding model | Any OpenAI-compatible `/v1/embeddings` endpoint, or Google Gemini | Knowledge search | Yes, configured per organization |
| Speech-to-text and text-to-speech | Any OpenAI-compatible speech server, or ElevenLabs | Voice | For voice |

#### Internal dependencies

| Dependency | Version | Purpose |
|---|---|---|
| `@public-intelligence/ui-core` | 0.0.16 (public npm, Apache-2.0) | CPI interface components used by the frontend |
| GOB-ID | Current release | Staff sign-in. In development, the fake identity provider replaces it. |
| `BotFactory.KbScraper.Contracts` | In this repository | Contracts shared by the API and the kb-scraper |

#### Main libraries

| Application | Library | Version |
|---|---|---|
| Backend | ASP.NET Core and Entity Framework Core | 10.0.5 |
| Backend | Npgsql EF Core provider and pgvector | 10.0 |
| Backend | Microsoft Semantic Kernel | 1.74.0 |
| Backend | Hangfire | 1.8.23 |
| Backend | LiveKit Server SDK for .NET | 1.2.1 |
| Backend | Microsoft.ML.Tokenizers | 2.0.0 |
| Backend | AngleSharp | 1.4.0 |
| Backend | SmartReader | 0.11.0 |
| Backend | Serilog (logging, file sink) | 10.0.0 / 7.0.0 |
| kb-scraper | Microsoft.Playwright | 1.50.0 |
| Frontend | Angular | 21.2 |
| Frontend | livekit-client | 2.18.1 |
| Frontend | @microsoft/signalr | 10.0.0 |
| Frontend | RxJS | 7.8.2 |
| Frontend | Tailwind CSS (build) | 3.4.19 |
| Voice agent | livekit-agents and plugins (Silero, OpenAI-compatible, ElevenLabs, turn detector) | 1.5.1 |
| Voice agent | httpx | 0.28.1 |

The full list of packages, with their licenses, is in [`docs/THIRD_PARTY_LICENSES.md`](docs/THIRD_PARTY_LICENSES.md). Exact versions are pinned in the `.csproj` files, `apps/frontend/package-lock.json` and `apps/agent/uv.lock`.

### Run locally

```bash
make infra        # PostgreSQL with pgvector, Azurite, Redis and LiveKit in Docker
make setup        # restore the backend and install the frontend dependencies
make backend      # API on http://localhost:5000
make frontend     # app on http://localhost:4200 (proxies /api and /hubs to the API)
make kb-scraper   # optional: web pages as knowledge sources
make agent        # optional: voice
```

Run `make help` to list every command.

In development, sign-in uses a fake identity provider, so no GOB-ID instance is needed. **Never enable it in production.** Model and speech providers, with their keys, are set per organization in the admin panel, under Settings.

To run the whole platform with open components only (open-weight language and embedding models, PostgreSQL, Azurite and self-hosted speech), use [`docker-compose.open.yml`](docker-compose.open.yml) and follow [`docs/PLATFORM_INDEPENDENCE.md`](docs/PLATFORM_INDEPENDENCE.md#3-open-stack-configuration).

> **Voice on Windows (Docker Desktop):** LiveKit advertises the container's internal IP in ICE candidates, which the Windows host browser cannot reach: signaling connects but audio fails. Create a git-ignored `docker-compose.local.yml` that overrides the `livekit` service command with `--node-ip <your LAN IP>`, and start the infrastructure with `docker compose -f docker-compose.dev.yml -f docker-compose.local.yml up -d`.

## Configuration

- **Backend:** `apps/backend/BotFactory.Api/appsettings.json`, overridden by environment variables (`Section__Key`). The main groups are:
  - the database provider (`PostgreSql` or `SqlServer`) and its connection;
  - authentication (GOB-ID or the fake provider);
  - the signing key for public access;
  - the shared secret for agent callbacks;
  - LiveKit;
  - blob storage;
  - the kb-scraper;
  - the default language and embedding models.
- **Docker deployment:** every variable is listed in [`deploy/bot_factory/.env.example`](deploy/bot_factory/.env.example).
- **Voice agent:** [`apps/agent/.env.example`](apps/agent/.env.example).

Provider keys are stored encrypted with `ENCRYPTION_MASTER_KEY`. Never commit secrets: use environment variables or a git-ignored `.env`.

## Testing

```bash
make test               # backend, kb-scraper, frontend and agent
make test-backend       # xUnit integration tests (Testcontainers: needs Docker)
make test-kb-scraper    # xUnit, rendering mocked
make test-frontend      # Vitest
make test-agent         # pytest
```

| Application | Folder | Commands |
|---|---|---|
| Backend | `apps/backend` | `dotnet restore`, `dotnet build`, `dotnet test` |
| kb-scraper | `apps/kb-scraper` | `dotnet test` |
| Frontend | `apps/frontend` | `npm ci`, `npm test -- --watch=false` |
| Voice agent | `apps/agent` | `uv sync --frozen`, `uv run pytest` |

## Deployment

The Docker Compose stack, its nginx configuration and the step-by-step guide are in [`deploy/`](deploy/DEPLOYMENT.md). For production:

- set `AUTH_USE_FAKE=false` and `AUTH_ALLOW_INSECURE_FAKE=false` (Fake-ID signs anyone in without a password);
- set `AGENT_CALLBACK_SECRET`, `PUBLIC_ACCESS_SIGNING_KEY` and `ENCRYPTION_MASTER_KEY`;
- publish only the reverse proxy ports.

## Contributing

Contributions are welcome. Read [`CONTRIBUTING.md`](CONTRIBUTING.md) before opening a pull request; it covers the development setup, the branch flow, the Developer Certificate of Origin and the review process. In short:

- Work in a branch from `development` and open a pull request against it. `master` receives approved versions.
- Add an entry under `[Unreleased]` in [`CHANGELOG.md`](CHANGELOG.md) for user- or operator-visible changes.
- After changing API models or endpoints, regenerate the frontend client with `make api-generate`. Never edit `apps/frontend/src/app/api/` by hand.

Everyone who participates follows the [Code of Conduct](CODE_OF_CONDUCT.md). Report security issues privately, as described in [`SECURITY.md`](SECURITY.md). Who maintains the project and how reports are handled is in [`MAINTAINERS.md`](MAINTAINERS.md).

## Third-party software

Bot Factory depends on third-party packages that keep their own licenses. The full inventory, with each package, its version, its license and whether it is compatible with Apache 2.0, is in [`docs/THIRD_PARTY_LICENSES.md`](docs/THIRD_PARTY_LICENSES.md). Two need attention when you deploy:

- **Hangfire** (background jobs) is licensed under the LGPL-3.0. Using it as a library does not affect the license of this project; modifying Hangfire itself does carry LGPL obligations.
- **The LiveKit turn-detector model** is distributed by LiveKit under the LiveKit Model License, which is not OSI-approved. It is optional and off by default (`TURN_DETECTOR=off`): without it, the agent detects the end of a turn with Silero VAD (MIT).

## Authors

Bot Factory is developed and maintained by the **Center for Public Intelligence (CPI)**. It was designed and built with the participation of:

| Name | Role |
|---|---|
| Rainier Mallol | Architect and Engineer |
| José Ant. Cid Troncoso | Lead Engineer |
| Willy Ovalle | Engineer |
| Winner Crespo | Engineer |

Maintainers: Rainier Mallol and José Cid. See [`MAINTAINERS.md`](MAINTAINERS.md).

This list recognizes participation in the design and development of Bot Factory. It does not grant any copyright, ownership, license or other legal right in the software or its name. All rights belong exclusively to the copyright holders listed under [License](#license).

## License

Copyright 2026 Rainier Christopher Domingo Mallol Cotes, Jean Antonio Garcia Periche and Melissa Michelle Muñoz Suro, co-founders of the Center for Public Intelligence (CPI).

Licensed under the [Apache License, Version 2.0](LICENSE). See [`NOTICE`](NOTICE).

## Additional resources

- User manual: [English](docs/User_Manual_Bot_Factory.pdf) · [Español](docs/Manual_Usuario_Bot_Factory.pdf)
- [Use cases](docs/USE_CASES.md)
- [Bot Factory product page](https://publicintelligence.ai/bot-factory)
- [Evidence for the Digital Public Goods Standard and the IDB Code for Development catalog](https://publicintelligence.ai/bot-factory/dpg)
- [GovOS, the open-source digital public infrastructure by CPI](https://publicintelligence.ai/govos)
- [GovOS solution overview](docs/GovOS_Solution_Overview.pdf)
- [Platform independence](docs/PLATFORM_INDEPENDENCE.md) · [Open standards](docs/STANDARDS.md) · [Data inventory](docs/DATA_INVENTORY.md) · [Data extraction](docs/DATA_EXTRACTION.md) · [Privacy](PRIVACY.md) · [Content policy](CONTENT_POLICY.md)

## Vision

> *“AI systems are only as capable as the tools, services, definitions, and evidence structures they can access and reliably act upon.”*
>
> — ***Rainier Mallol***, *The Operative Republic*

Bot Factory follows the software architecture and best practices of the vision paper [*The Operative Republic: Building an Operating System for Dominican Government Services*](https://publicintelligence.ai/govos), by Rainier Mallol.

The paper argues that the next phase of public-sector modernization will be defined less by portals and more by **Digital Public Infrastructure**: shared, interoperable capabilities that many institutions can reuse instead of rebuilding. Its architecture, **Federated Bounded-Context Microservices with Centralized Orchestration (FeBMO)**, lets each institution retain ownership of its systems and data, while shared identity, workflow governance, audit trails and service standards bring them together as one coherent service environment. Each system is designed to create value on its own and to become more powerful when connected to the others.

Bot Factory brings to life **VOZ**, the voice and AI service layer of that architecture. Instead of every institution building or buying its own chatbot, it offers a shared factory to create, test, publish and operate voice and chat assistants grounded in each institution's approved knowledge, with governance, traceability and isolation between institutions. Following the paper's view of meaningful AI, assistants retrieve from approved sources before answering, act through configured tools and integrations, and are designed to grow into a copilot for government services, always under controlled permissions.

*Built to help move government services from fragmented coordination to structured execution.*
