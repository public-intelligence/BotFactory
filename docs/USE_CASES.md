# Bot Factory: Use Cases

This document describes who uses Bot Factory and what they can do with it. It is the functional overview of the platform. Step-by-step instructions, with screenshots, are in the user manual ([English](User_Manual_Bot_Factory.pdf) · [Español](Manual_Usuario_Bot_Factory.pdf)).

## Actors

| Actor | Description |
|---|---|
| Administrator | Staff member of a public institution who creates, configures, publishes and monitors the institution's assistants. Signs in with GOB-ID. |
| Member of the public | Person who asks an assistant about government services, by text or by voice, on a public chat page or a widget on the institution's website. |
| External system | Government system that an assistant queries through a read-only tool, such as an exchange-rate or tax-ID service. |
| Platform operator | Technical team that installs and runs the platform, chooses its infrastructure and watches its background jobs. |

## Use cases

Each use case starts with its job to be done: **When** [situation], **I want to** [action], **so that** [outcome].

### UC-01 Create and configure an assistant

**When** my institution needs a new assistant, **I want to** create it with its name, instructions and access rules, **so that** I can prepare it before the public sees it.

- Create an assistant with a name, an address (slug) and a system prompt. It starts as a draft.
- Choose authenticated access (GOB-ID) or public access, with an optional per-minute request limit.
- Enable text, voice or both, and write the initial greeting.
- Set how the assistant uses knowledge: retrieved passages (Top K), similarity threshold, no-answer message and required grounding.
- Customize the error messages and the chat's logo and colors.

### UC-02 Give an assistant knowledge

**When** I have official information the assistant should know, **I want to** add it as documents or web pages, **so that** it answers with my institution's data.

- Upload `.txt` files of up to 5 MB, or add up to 5,000 web page addresses, by hand or from a CSV or Excel file.
- Documents are indexed automatically. Web pages are read again every week.
- Search, download, reindex or delete documents, one by one or in bulk.
- Run a test search (Debug KB) to see which passages the assistant finds for a question.

### UC-03 Configure voice

**When** the assistant serves people by voice, **I want to** choose the voice and adjust how it listens, **so that** conversations feel natural.

- Choose the voice and adjust the silence, turn length and voice detection settings.
- Add transcription vocabulary and pronunciation rules for acronyms and proper names.
- Turn barge-in, spoken answers and the typing sound on or off.

### UC-04 Connect an assistant to other government systems

**When** the assistant needs data that lives in another system, **I want to** register that system and create a query for it, **so that** the assistant answers with up-to-date information.

- Register a connection with its base URL, authentication method and timeout, and test that it is reachable.
- Create a read-only tool: parameters, method and path, response selection, error messages, a per-conversation call limit and whether it requires a signed-in user.
- Test the tool, review its call history, and publish, unpublish or disable it.
- Turn tools on per assistant, with instructions specific to that assistant.

### UC-05 Test and publish an assistant

**When** the assistant is configured, **I want to** test it as the public would and publish it, **so that** people can use it.

- Chat with the draft by text or voice, and inspect the internal steps of each answer in admin mode.
- Publish the assistant. It gets a direct link and, if public, an embed code for the allowed domains.
- Deactivate it to withdraw it without losing its configuration, or delete it.

### UC-06 Ask a question (member of the public)

**When** I need information about a government service, **I want to** ask the institution's assistant by text or by voice, **so that** I get an answer from official sources at any hour.

- Open the public chat page or the widget on the institution's website. Public assistants need no account.
- Ask by typing or by speaking, and read or hear the answer.
- Phone numbers, emails and links in an answer appear as buttons to call, write or open the page.
- The assistant identifies itself as automated.

### UC-07 Monitor usage and changes

**When** I need to know how the assistants are serving people, **I want to** review usage, conversations and changes, **so that** I can improve them and report on the service.

- See the institution's totals and 30-day usage: public and authenticated conversations, rejected sessions, rate-limited requests and the domains that embed the assistants.
- Read each conversation with its messages, tokens and internal steps.
- Review the audit log: who changed what and when, with the previous and new values.

### UC-08 Choose the institution's AI providers and branding

**When** the institution decides which models and speech services to use, or its image changes, **I want to** update them in one place, **so that** all its assistants stay current.

- Choose the language model provider: any OpenAI-compatible endpoint (base URL, model name and key, for example an open-weight model served by the Public AI Inference Utility, vLLM or Ollama) or Google Gemini.
- Choose the embedding model provider in the same way. Changing the embedding model reindexes the knowledge base.
- Choose the speech-to-text and text-to-speech provider: an OpenAI-compatible speech server (for example self-hosted faster-whisper and Kokoro) or ElevenLabs.
- Manage the keys for each provider. Keys are stored encrypted.
- Change the panel's logo and favicon.

### UC-09 Operate the platform (platform operator)

**When** the platform is running, **I want to** choose its infrastructure and watch its background jobs, **so that** it runs on the components my government prefers and stays up to date.

- Choose the database (PostgreSQL with pgvector, or SQL Server) and the object storage.
- Run the whole platform on open components only with `docker-compose.open.yml`.
- See pending, running, failed and scheduled jobs. Scheduled jobs close abandoned conversations every 5 minutes and read web pages again every Monday.

## Cross-cutting requirements

- **Isolation between institutions.** Each institution's assistants, knowledge, conversations, tools and provider keys are isolated from the others.
- **Grounded answers.** With required grounding on, the assistant consults approved sources before answering and removes figures, phone numbers, emails and links that are not in them.
- **Model independence.** No language, embedding or speech provider is mandatory; each has an open alternative selected by configuration.
- **Safe public access.** Public sessions use short-lived anonymous tokens, per-assistant allowed origins and rate limits.
- **Traceability.** Configuration changes are audited, and conversations keep per-turn telemetry.
