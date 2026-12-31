# AI SocialOps

AI SocialOps is a multi-tenant customer-operations platform that brings social conversations into a
unified inbox. It combines human support workflows with an auditable tool-calling AI agent that can
analyze messages, retrieve trusted business knowledge, draft replies, and propose operational actions.
Sensitive actions remain under application policy and human approval.

## Core capabilities

- Unified inbox with conversation history, filters, delivery status, and retry support
- Customer profiles linked to platform-specific social identities
- Organization-owned social accounts and tenant-scoped data access
- Idempotent inbound webhook processing and pluggable outbound senders
- Automatic resending of replies that failed for a temporary reason, such as a rate limit
- Intent, sentiment, priority, risk, and confidence analysis
- Knowledge-grounded reply generation using organization-specific FAQs and policies
- Tool-calling agent with customer context, conversation history, and knowledge search
- Human approval or rejection of proposed support-ticket actions
- Support ticket list with status, assignee, and a link back to the conversation
- Persistent agent runs and individual tool-execution audit records
- API-key authentication, tenant isolation, and role-based authorization
- Password login with two-step verification, revocable sessions, and workspace switching
- Tamper-evident security log, and warnings on AI drafts that look manipulated
- Development sandbox workflows for repeatable end-to-end validation

## Architecture

```text
Social platform / sandbox webhook
              |
              v
React web app ---> ASP.NET Core API ---> PostgreSQL
                         |   ^
                         v   | trusted tool calls
                  Python FastAPI agent ---> Groq LLM
```

The API is the business authority and system-of-record boundary. The Python service owns prompts,
model calls, and agent orchestration, but it never accesses PostgreSQL directly. It can read trusted
context or propose actions only through authenticated API tools.

## Technology

| Area | Stack |
| --- | --- |
| Web | React, TypeScript, Vite, Ant Design, Tailwind CSS |
| API | .NET 10, ASP.NET Core, Entity Framework Core, FluentValidation |
| Agent | Python, FastAPI, Pydantic, Groq tool calling |
| Data | PostgreSQL, pgvector-ready image |
| Testing | xUnit, ASP.NET integration tests, Pytest, Vitest, React Testing Library, MSW |
| Runtime | Docker, Docker Compose |

## Repository layout

| Path | Responsibility |
| --- | --- |
| `apps/api` | Tenant-aware business API, persistence, webhooks, approvals, and agent tools |
| `apps/agent` | LLM integration, prompts, tool loop, and behavior evaluations |
| `apps/web` | Operations dashboard, inbox, customers, knowledge, AI actions, and agent runs |
| `tests/SocialOps.Api.Tests` | API integration, authorization, isolation, webhook, and delivery tests |
| `scripts` | Full-stack smoke test and development-data reset commands |
| `docs` | Local setup, deployment guidance, and Instagram configuration |

## Quick start with Docker

Prerequisites: Docker Desktop and a [Groq API key](https://console.groq.com/).

```powershell
copy .env.example .env
# Set GROQ_API_KEY in .env
docker compose up --build
```

| Service | URL |
| --- | --- |
| Web application | http://localhost:5173 |
| API and Swagger | http://localhost:8080/swagger |
| Agent API | http://localhost:8000/docs |
| PostgreSQL | localhost:5432 |

The Development environment applies migrations and seeds the UrbanThreads sample organization.
Replies use the sandbox sender unless Instagram credentials are configured.

Sign in with the seeded development owner:

```text
Email:    owner@urbanthreads.local
Password: ChangeMe123!
```

Run the end-to-end receive, reason, and reply workflow:

```powershell
./scripts/smoke-test.ps1
```

Restore the original seeded dataset at any time:

```powershell
./scripts/reset-development-data.ps1
```

For running services directly during development, see [docs/LOCAL_RUN.md](docs/LOCAL_RUN.md).

## Main workflow

1. An inbound webhook is verified or accepted by the Development sandbox adapter.
2. The API resolves the organization account and finds or creates the customer identity.
3. The conversation and message are stored with external-message idempotency.
4. The operator can request analysis or a context-aware agent reply.
5. The agent retrieves trusted context through authorized API tools.
6. Write operations become pending actions instead of executing immediately.
7. A human approves or rejects the action.
8. Messages, delivery attempts, agent runs, and tool executions remain auditable.

### Reply delivery

A reply is sent while the operator waits. If the platform certainly did not accept it (rate limit,
refused connection), the API tries again after 30 seconds, 2 minutes and 10 minutes, then marks it
Failed. When the outcome is unknown (a timeout, or the API stopping mid-send) it is marked Failed
straight away and never resent automatically, because the customer may already have received it.

## Security model

The [threat model](docs/THREAT_MODEL.md) lists each threat, the control against it, the test that
proves the control, and the risks that remain. See [SECURITY.md](SECURITY.md) to report a problem.

Human users authenticate with email and password, plus an authenticator app code if they turned on
two-step verification, and receive a signed JWT containing the selected organization membership and role. A user may belong to multiple organizations and receives a new
membership-scoped token when switching workspaces. Authenticated users can create a workspace, which
atomically creates the organization and an Owner membership. Tenant-owned queries always enforce the
organization selected in the authenticated token.

| Role | Read tenant data | Operate conversations/AI | Manage knowledge/accounts | Manage members |
| --- | --- | --- | --- | --- |
| Viewer | Yes | No | No | No |
| Agent | Yes | Yes | No | No |
| Admin | Yes | Yes | Yes | Yes, except Owner memberships |
| Owner | Yes | Yes | Yes | Yes |

Changing or removing a membership invalidates its existing tokens immediately. The last Owner cannot
be removed or demoted, and organization directory endpoints never expose another tenant.

The Python agent uses a separate machine API key with the `AiAgent` role, which reaches the agent
tools and nothing else. Only a signed-in person can approve or reject what the agent proposed. No API key can make changes that are audited against a person,
such as assigning a conversation or adding a member; those return 403. The sandbox webhook and development-data reset endpoint are
disabled outside explicitly configured environments.

Access tokens last 10 minutes and are kept in memory only. A rotating, single-use refresh token in an
`HttpOnly` cookie renews them, and using an old one again ends the session. Users can see and end their
sessions under **Account security**. Five failed attempts lock an account for 15 minutes.

Customer text is treated as hostile input to the model: it is wrapped as data, invisible characters are
removed, and drafts with unknown links or leaked internals carry a warning for the operator.

## Tests

```powershell
# ASP.NET API integration tests
dotnet test tests/SocialOps.Api.Tests

# Python agent unit tests and offline evaluation checks
cd apps/agent
.venv\Scripts\python -m pytest

# React component and API integration tests
cd ../web
npm test

# Live-model behavior evaluations (requires GROQ_API_KEY)
cd ../agent
python -m evals.run
```

The test suite covers authentication, session and MFA attacks, tenant isolation, webhook idempotency, outbound delivery,
knowledge isolation, agent tools, approval workflows, UI integrations, and agent behavior rules.

## Documentation

- [Local development](docs/LOCAL_RUN.md)
- [Instagram configuration](docs/INSTAGRAM_SETUP.md)
- [Deployment guidance](docs/DEPLOYMENT.md)
- [Threat model](docs/THREAT_MODEL.md)

## Current scope

The repository provides a complete application prototype and sandbox workflow with browser login,
tenant membership isolation, workspace switching, and RBAC. Production adoption still requires
managed secrets, HTTPS, database backups, account recovery, background processing for AI work, and
production observability.
