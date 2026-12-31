# Threat model

This document lists what could go wrong in SocialOps, what prevents it, and which automated test
shows that the prevention works. A control without a test is marked as such. The last section lists
the risks that remain.

## What is worth attacking

| Asset | Why |
| --- | --- |
| Customer conversations and identities | Personal data of people who never signed up for this product |
| The business's voice | A reply sent from the business account is believed by its customers |
| Operator accounts and sessions | Give access to both of the above |
| Service credentials and signing keys | Give access without an account |
| Audit records | Evidence of what happened, including after a break-in |

## System and trust boundaries

```text
 customers (untrusted text)                operators (browser)
        |                                         |
        v  (1) signed webhook                     v  (2) access token / refresh cookie
  +-------------------------------- ASP.NET Core API --------------------------------+
  |  the only component that reads or writes the database and enforces permissions   |
  +----------------------------------------------------------------------------------+
        |  (3) SQL           |  ^  (4) service keys, one per direction
        v                    v  |
   PostgreSQL          Python AI agent  -- (5) -->  LLM provider
```

1. Anyone can write a customer message, so its content is hostile until shown otherwise.
2. The browser runs our code but belongs to the user. Permissions are checked by the API only.
3. Someone with a database copy or SQL access should still not get passwords, tokens or MFA
   secrets, nor be able to rewrite the security log unnoticed.
4. The AI agent processes hostile text, so it is treated as a component that may be taken over.
5. Conversation text leaves the system here. See the remaining risks.

## Threats, controls and evidence

The letters are STRIDE categories: **S**poofing, **T**ampering, **R**epudiation, **I**nformation
disclosure, **D**enial of service, **E**levation of privilege. Tests are in
[tests/SocialOps.Api.Tests](../tests/SocialOps.Api.Tests), [apps/agent/tests](../apps/agent/tests)
and next to the code in [apps/web/src](../apps/web/src).

### Accounts and sessions

| | Threat | Control | Evidence |
| --- | --- | --- | --- |
| S | Guessing one account's password from many addresses | Locked for 15 minutes after 5 failures. The attempt is counted *before* the password is checked, so parallel guesses cannot slip past. | `Guessing_locks_the_account_even_for_the_right_password_until_the_lockout_ends`, `Parallel_guesses_cannot_get_more_attempts_than_the_limit` |
| S | Trying one password on many accounts | 10 sign-in attempts per minute per address | `Sign_in_attempts_from_one_address_are_limited` |
| S | Using a stolen password | Optional TOTP second factor (RFC 6238). Each code works once and wrong codes count towards the lockout. | `Password_alone_is_not_enough_with_mfa_and_a_code_works_only_once`, `Guessing_mfa_codes_locks_the_account`, `Totp_matches_the_rfc_6238_test_vectors` |
| I | Finding out who has an account | Unknown email, wrong password and locked account get the same answer. An unknown email costs the same hashing work. | `Unknown_email_wrong_password_and_locked_account_get_the_same_answer` (compares the answer, not the timing) |
| S | Stealing a session with injected script | The refresh token is in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie. The 10-minute access token is held in memory only. | `Refresh_token_is_only_in_a_protected_cookie_and_only_its_hash_is_stored`, `Refresh_cookie_is_secure_even_when_a_proxy_talks_plain_http_to_the_api`, `never writes the token to browser storage` |
| S | Using a copied refresh token | Each token works once. Reusing an old one ends the whole session, for the thief too. | `Stolen_refresh_token_used_after_the_owner_ends_the_whole_session`, `Two_tabs_refreshing_at_once_stay_signed_in_without_a_second_token` |
| S | Using a session after sign-out, or an abandoned one | The session is checked on every request. It ends after 24 idle hours, and after 7 days in any case. | `Signing_out_stops_the_access_token_immediately`, `Session_ends_when_idle_and_after_its_maximum_age` |
| E | Turning a hijacked session into a permanent takeover | Changing the password or MFA needs the password again, and ends the other sessions | `Hijacked_session_cannot_change_credentials_without_the_password`, `Changing_the_password_ends_every_other_session` |
| I | Reading credentials from a stolen database | Passwords: PBKDF2-HMAC-SHA512 with 210,000 iterations. MFA secrets: AES-256-GCM bound to the user, with the key outside the database. Refresh tokens and recovery codes: hashes only. | `Signing_in_upgrades_an_older_password_hash`, `Mfa_secret_copied_to_another_user_or_altered_does_not_decrypt`, `Recovery_code_works_once_and_secrets_are_not_stored_in_the_clear` |

### Tenant isolation and permissions

| | Threat | Control | Evidence |
| --- | --- | --- | --- |
| I, E | Reading or changing another organization's data | The organization comes from the verified credential, never from a header or body, and every query is filtered by it | `Organization_header_cannot_override_api_key_organization`, `Cannot_send_into_another_organizations_conversation`, `Search_never_returns_another_organizations_entries`, `Jwt_cannot_access_another_membership_until_workspace_is_switched` |
| T | A tab silently moved to another workspace writes into the wrong one | Each tab renews its session for the workspace it shows | `Each_tab_stays_in_its_own_workspace_and_cannot_refresh_into_a_foreign_one` |
| E | Keeping access after being demoted or removed | Tokens carry a membership version that is compared on every request | `Changing_a_role_invalidates_the_previous_membership_token` |
| E | Doing more than the role allows | Policies on every endpoint. The interface hiding a button is not a control. | `Every_endpoint_requires_authorization_except_the_listed_ones`, `Viewer_cannot_send_replies`, `Viewer_cannot_call_operator_endpoints` |
| S | Ending or viewing someone else's session | Sessions are looked up together with their owner | `Sessions_of_other_users_can_be_neither_seen_nor_ended` |

### The AI agent

The working assumption is that prompt injection will sometimes succeed. The first two controls limit
what a successful one can achieve. The others make it harder or easier to notice.

| | Threat | Control | Evidence |
| --- | --- | --- | --- |
| E | A hijacked agent acts without a person | Its API key reaches the agent tools and nothing else. Approving needs a signed-in person: no API key qualifies, whatever its role. An approval counts once. | `Ai_credential_reaches_its_tools_and_nothing_else`, `No_machine_key_can_review_what_the_ai_proposed`, `Person_approves_once_and_the_log_names_them` |
| I | A hijacked agent reads other organizations | Its key belongs to one organization | `Agent_tools_cannot_read_another_organizations_conversation`, `Agent_tools_cannot_propose_ticket_on_another_organizations_conversation` |
| T | A customer message contains instructions for the model | Customer text is wrapped as data. It cannot close the wrapper, and invisible characters are removed. | `test_customer_cannot_close_the_wrapper_early`, `test_hidden_instructions_are_removed_and_flagged` |
| T | A manipulated draft sends customers to an attacker's site, or reveals internals | Drafts are checked for links the business never published and for internal names. The operator sees a warning and it is logged. | `test_injected_link_reaches_the_operator_with_a_warning`, `test_links_from_the_knowledge_base_are_trusted_but_history_is_not`, `test_ordinary_messages_are_neither_flagged_nor_changed` |
| S | Calling the agent directly to spend money or read data | The agent only accepts callers with the shared service key, and refuses everyone if none is configured | `test_callers_without_the_key_are_refused`, `test_missing_configuration_refuses_everyone` |
| D | Running up the LLM bill | 30 AI requests per minute per workspace, and at most 5 tool rounds per run | `Ai_requests_are_limited_per_workspace` (the tool round limit has no test) |

### Integrations, evidence and operation

| | Threat | Control | Evidence |
| --- | --- | --- | --- |
| S, T | Forged platform messages | HMAC-SHA256 signature over the exact body, compared in constant time | `Delivery_with_a_wrong_signature_is_rejected`, `Signature_must_match_the_exact_body` |
| R, T | Changing the security log to hide something | Each entry's HMAC covers the entry before it, with the key outside the database. Admins can check the chain. | `Tampering_directly_in_the_database_is_detected`, `Untouched_log_verifies_even_after_parallel_writes` |
| I | Reading another workspace's security events | Filtered by organization, admins only | `Admins_see_only_their_workspaces_events_and_agents_see_none` |
| E | Deploying with the public development secrets | The API refuses to start with them outside Development | `Public_development_secrets_stop_the_api_from_starting_elsewhere` |
| T | Script injected into the web app | React escapes output. The Content Security Policy allows scripts from the app's own files only, and connections only to the API. | The CI `images` job checks that the policy is sent |
| T | Vulnerable dependencies | CodeQL and dependency audits on every change and weekly. Updates are applied by hand. | [security.yml](../.github/workflows/security.yml) |

## Remaining risks

- **Prompt injection is reduced, not solved.** The pattern checks can be evaded. What protects
  customers is that a person reads each draft and that the agent has little authority. An operator
  who sends without reading removes the first of those.
- **Conversation text goes to the LLM provider.** Names, order numbers and complaints are not
  redacted first. Real use needs a data processing agreement and a decision on retention.
- **The log cannot show that its newest entries were removed**, because nothing after them refers to
  them. Every hash is also written to the application log, which should be stored elsewhere.
- **The log cannot protect against someone who controls the API**, who also has its key.
- **Lockout can be used to annoy.** Anyone who knows an email address can keep that account locked.
  This was accepted in exchange for a firm limit on guessing.
- **MFA is optional and TOTP can be phished.** A fake sign-in page can pass on a code in real time.
  Passkeys (WebAuthn) would prevent that, and are the next step I would take.
- **There is no account recovery and no check against leaked passwords.** Whoever adds a member
  knows the temporary password until the member changes it, which is not enforced.
- **If the reply to a session renewal is lost**, retrying after 30 seconds looks like token theft and
  signs the user out. This errs on the safe side.
- **IP addresses in the log are personal data** and are kept without a time limit for now.
- **One master key has no rotation.** Changing it disables existing MFA and breaks log verification.
- **Rate limits are counted per API instance**, so several instances allow proportionally more.
  The account lockout is in the database and is not affected.

## Keeping this current

Update this file in the same change as the control it describes. A new endpoint needs a policy, a
filter by organization, and a test that another organization is refused.
