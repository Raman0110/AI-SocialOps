# Deploying SocialOps

The repo ships Dockerfiles for the API, agent and web app, so any host that runs containers works
(a single VM with docker compose is the simplest start). `docker-compose.yml` is the **local** stack:
it runs in Development mode with sample data, a well-known API key and the sandbox sender, so do not
expose it to the internet as is.

## Settings that must change for a real deployment

| Setting | Why |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT=Production` | Turns off sample data and the development API key in `appsettings.Development.json`. |
| `Database__MigrateOnStartup=true` | Applies migrations on startup (Production does not do this by default). Fine for one API instance. |
| `ConnectionStrings__DefaultConnection` | Point at a managed Postgres with a strong password. |
| `Authentication__Jwt__SigningKey` | At least 32 random bytes used to sign user access tokens. Never use the development value. |
| `Authentication__Jwt__Issuer`, `__Audience`, `__AccessTokenMinutes` | JWT validation and lifetime settings (10 minutes by default, at most 60). |
| `Authentication__Jwt__SessionIdleHours`, `__SessionMaxDays` | When a session ends: 24 idle hours or 7 days by default. |
| `Security__MasterKey` | At least 32 random bytes that protect MFA secrets and the security log. Store a copy safely: losing or changing it disables existing MFA and breaks log verification. |
| `Agent__ApiKey` | Random value the API sends to the agent. Must equal the agent's `AGENT_API_KEY`. |
| `RateLimiting__CredentialsPerMinute`, `__RefreshPerMinute`, `__AiPerMinute` | Optional. Defaults: 10 and 60 per address, 30 per workspace. |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` | Needed behind a reverse proxy. Without it every user shares the proxy's address, so rate limits hit everyone at once and the security log is useless. Only set it if the API cannot be reached except through the proxy, because it trusts the address the caller reports. |
| `Authentication__ApiKey__Keys__0__Key`, `__OrganizationId`, `__Role` | Machine credential for the Python agent. Use the `AiAgent` role, which can only use the agent tools, and a long random value. |
| `Cors__AllowedOrigins` | Your web app's public origin, e.g. `https://app.example.com`. |
| `Webhooks__EnableSandbox` | Leave unset or `false`. The sandbox webhook is anonymous. |
| `Outbound__UseSandbox` | Leave unset or `false`. |
| `Outbound__AutomaticRetries` | On by default, and safe with several API instances. Set `false` to stop resending replies automatically. |
| `Instagram__*` | See `docs/INSTAGRAM_SETUP.md`. |
| Agent: `GROQ_API_KEY`, `SOCIALOPS_API_KEY` | `SOCIALOPS_API_KEY` must match the API key above. |
| Agent: `AGENT_API_KEY` | Same value as `Agent__ApiKey`. The agent refuses every call without it. |
| Web build arg `VITE_API_URL` | Public API URL baked into the web bundle. No credential is embedded. The web image also allows this origin, and no other, in its Content Security Policy, so give scheme and host without a path. |

Generate each secret separately, for example with `openssl rand -base64 48`. Outside Development the
API refuses to start with the development values from this repository.

Host the web app and the API under the same site, such as `app.example.com` and `api.example.com`.
The session cookie is `SameSite=Strict`, so with unrelated domains users are signed out on every reload.

## Things to fix before real customers use it

- **Account recovery** does not exist: a user who loses both phone and recovery codes needs a database change.
- **Remaining risks** are listed in the [threat model](THREAT_MODEL.md). Read them before using real customer data.
- **Keep the agent on a private network.** It requires a key, but nothing except the API needs to reach it.
- **Application logs** hold a copy of every security log hash. Store them somewhere the API cannot delete from.
- **Secrets**: provide them through your host's secret store or environment, never commit them. `.env`
  is git-ignored.
- **TLS**: put the API and web app behind HTTPS (a reverse proxy such as Caddy or nginx, or your host's
  load balancer). The Instagram webhook requires it.
- **Backups**: the Postgres volume holds everything. Schedule backups.
