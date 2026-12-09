# Open Standards and Best Practices

This document lists the open technical standards, specifications, and software-engineering best practices followed by **Bot Factory**, along with verifiable repository evidence. It supports DPGA Indicator 8 (Adherence to Standards and Best Practices).

## 1. Adopted Standards and Practices (Verified in Repository)

| Standard or practice | Specification / Reference | Evidence in repository |
|---|---|---|
| **OpenAPI Specification** | <https://spec.openapis.org/oas/latest.html> | REST API described in `apps/backend/BotFactory.Api/BotFactory.Api.json`; Angular frontend API client is generated from it via `make api-generate` |
| **JSON Web Token (JWT, RFC 7519)** | <https://www.rfc-editor.org/rfc/rfc7519> | Used for server-side session token validation (`SessionAuthHandler.cs`) and stateless anonymous public-access tokens (`PublicTokenService.cs`) |
| **WebRTC** | <https://www.w3.org/TR/webrtc/> | Real-time browser-to-agent voice transport via LiveKit (`deploy/`, `apps/agent/`) |
| **Server-Sent Events (SSE)** | <https://html.spec.whatwg.org/multipage/server-sent-events.html> | Used for streaming language-model responses from the configured provider (OpenAI-compatible or Gemini) and the backend-to-voice-agent `/livekit/chat/turn` stream |
| **WebSockets (via SignalR)** | <https://datatracker.ietf.org/doc/html/rfc6455> | Real-time bidirectional chat streaming between the Angular frontend and the .NET backend (`/hubs`) |
| **JSON Schema** | <https://json-schema.org/> | Used to define and validate external REST tool parameters (`ToolArgumentValidator`) |
| **Keep a Changelog (v1.1.0)** | <https://keepachangelog.com/en/1.1.0/> | Followed in [`CHANGELOG.md`](../CHANGELOG.md) and documented in `AGENTS.md` and [`CONTRIBUTING.md`](../CONTRIBUTING.md) |
| **Apache License 2.0 / SPDX** | <https://spdx.org/licenses/Apache-2.0.html> | Root [`LICENSE`](../LICENSE), [`NOTICE`](../NOTICE), `apps/frontend/package.json`, and `apps/agent/pyproject.toml` |
| **Contributor Covenant (v2.1)** | <https://www.contributor-covenant.org/version/2/1/code_of_conduct/> | Adopted in [`CODE_OF_CONDUCT.md`](../CODE_OF_CONDUCT.md) |
| **Developer Certificate of Origin (v1.1)** | <https://developercertificate.org/> | Adopted in [`CONTRIBUTING.md`](../CONTRIBUTING.md) |
| **OCI Containers / Docker Compose** | <https://opencontainers.org/> | Reproducible containerized builds and production stack in `Dockerfile`, `docker-compose.yml`, and `deploy/` |

## 2. Standards Under Adoption or Pending Verification

The following standards are planned or require formal verification before being claimed as fully adopted:

| Standard or practice | Specification / Reference | Current status |
|---|---|---|
| **OAuth 2.0 (RFC 6749) & OpenID Connect** | <https://www.rfc-editor.org/rfc/rfc6749> · <https://openid.net/specs/openid-connect-core-1_0.html> | Current `GobIdAuthProvider.cs` uses a JWT-based authorization-code exchange against GOB-ID's custom endpoints; a standards-compliant generic OIDC `IAuthProvider` is planned |
| **Semantic Versioning (SemVer 2.0.0)** | <https://semver.org/> | Planned: `CHANGELOG.md` currently tracks changes under `[Unreleased]` without tagged SemVer releases yet |
| **WCAG 2.2 (Accessibility)** | <https://www.w3.org/TR/WCAG22/> | Not yet audited: accessibility testing and remediation of the public chat and admin panel are pending |
| **OWASP ASVS** | <https://owasp.org/www-project-application-security-verification-standard/> | Several OWASP-aligned controls are implemented (tenant isolation, rate limiting, secret masking, egress guards, Fake-ID production lock), but a formal ASVS assessment has not yet been completed |
| **CycloneDX / SPDX SBOM** | <https://cyclonedx.org/> · <https://spdx.dev/> | Planned: automated SBOM generation in CI for `.NET`, `npm`, and `Python` dependencies (after pinning floating package versions such as `Scalar.AspNetCore`) |
| **REUSE Specification** | <https://reuse.software/> | Optional: SPDX file headers and `LICENSES/` directory under consideration |

## 3. Principles for Digital Development

Bot Factory follows the nine [Principles for Digital Development](https://digitalprinciples.org/), as updated in 2024.

| Principle | How Bot Factory applies it | Evidence |
|---|---|---|
| **Understand the existing ecosystem** | Assistants answer from the content institutions already publish (documents and web pages) and query existing government systems through tools, instead of replacing them. | [`docs/USE_CASES.md`](USE_CASES.md) (UC-02, UC-04) |
| **Share, reuse, and improve** | Open source under Apache 2.0. Many institutions share one platform instead of each building its own assistant. Anyone can propose improvements through public pull requests. | [`LICENSE`](../LICENSE), [`CONTRIBUTING.md`](../CONTRIBUTING.md) |
| **Design with people** | Non-technical staff build, test and publish assistants from the admin panel, without programming. The user manual is organized around their jobs to be done, and the voice settings were tuned with real public usage. | User manual ([English](User_Manual_Bot_Factory.pdf) · [Español](Manual_Usuario_Bot_Factory.pdf)) |
| **Design for inclusion** | A voice channel lets people ask by speaking and hear the answer. Public assistants need no account. | [`apps/agent/`](../apps/agent/README.md), [`docs/public-access.md`](public-access.md) |
| **Build for sustainability** | Institutions run it on their own infrastructure with Docker Compose, with open models and an open database if they choose. No provider is mandatory. | [`deploy/DEPLOYMENT.md`](../deploy/DEPLOYMENT.md), [`docs/PLATFORM_INDEPENDENCE.md`](PLATFORM_INDEPENDENCE.md) |
| **Establish people-first data practices** | Data is isolated per institution, provider keys are encrypted, public sessions are anonymous, and the data inventory states what is collected and why. | [`docs/DATA_INVENTORY.md`](DATA_INVENTORY.md), [`PRIVACY.md`](../PRIVACY.md) |
| **Create open and transparent practices** | Public repository and changelog. Assistants identify themselves as automated. Every configuration change is audited. | [`CHANGELOG.md`](../CHANGELOG.md), [`CONTENT_POLICY.md`](../CONTENT_POLICY.md) |
| **Anticipate and mitigate harms** | Required grounding removes unverified figures, phone numbers, emails and links. Rate limits and allowed origins protect public assistants. A security policy explains how to report vulnerabilities. | [`CONTENT_POLICY.md`](../CONTENT_POLICY.md), [`SECURITY.md`](../SECURITY.md) |
| **Use evidence to improve outcomes** | Usage metrics, conversation history with per-turn telemetry and test searches (Debug KB) show how assistants perform and where knowledge is missing. | [`docs/telemetry-events.md`](telemetry-events.md), user manual |

## 4. Relationship to the GovOS architecture

Bot Factory is the voice and AI service layer (VOZ) of GovOS, the open digital public infrastructure described in the vision paper [*The Operative Republic*](https://publicintelligence.ai/govos). GovOS follows a Federated Bounded-Context Microservices with Centralized Orchestration (FeBMO) architecture: each institution keeps ownership of its systems and data, while shared services connect them. Bot Factory applies that architecture as follows:

- **Shared service, separate data.** One platform serves many institutions, and each keeps its assistants, knowledge, conversations and keys isolated.
- **Shared identity.** Staff sign in through an identity provider behind the `IAuthProvider` interface. GOB-ID, the GovOS identity layer, is the default.
- **Integration through tools.** Assistants reach other institutions' systems through configured, read-only REST tools, without copying their data.
- **Audit trails.** Configuration changes are recorded with who made them and what changed.
