# Security

## Reporting a vulnerability

Please do not open a public issue. Use **Security > Report a vulnerability** on this repository
to send a private report, with the steps to reproduce it and what an attacker would gain.

Test only against your own local copy (`docker compose up --build`), which contains sample data.

## What is protected, and how that is checked

- [Threat model](docs/THREAT_MODEL.md): assets, attackers, controls, the test behind each control,
  and the risks that remain.
- [CI](.github/workflows/ci.yml) runs those tests on every change.
- [Security workflow](.github/workflows/security.yml) runs CodeQL and checks NuGet, npm and Python
  dependencies for known vulnerabilities on every change and once a week.
- [Deployment guide](docs/DEPLOYMENT.md): the settings a real deployment has to change.
