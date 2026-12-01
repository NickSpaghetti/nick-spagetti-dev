# nick-spagetti-dev

Personal portfolio, repo showcase, and BeastCoast game development devlog for Nick Spaghetti.

## Tech Stack

- **.NET 11 / C# 15 (Native AOT)**: Minimal APIs and Razor Slices compiled to a native binary
- **HTMX 4.0.2**: server-rendered HTML with dynamic interactivity, no JS framework
- **Turso + Dapper.AOT**: libSQL database with source-generated Dapper queries
- **EF Core (migrations only)**: isolated `NickSpaghetti.Migrations` project generates idempotent SQL scripts
- **Microsoft Aspire**: container-based local dev orchestration and OpenTelemetry dashboard
- **Azure Container Apps**: scale-to-zero hosting on the Consumption plan with images from GHCR
- **Cloudflare**: DNS, CDN, strict TLS, and R2 for media
- **Infrastructure**: managed separately in a private OpenTofu + Terragrunt repository

## Prerequisites

- [mise](https://mise.jdx.dev/) (installs `.NET 11` and `turso`)
- Docker

## Local Development

All local development runs in containers orchestrated by Aspire.

```bash
mise install
make start
```

Common targets (`make help` for the full list):

- `make start`: start Aspire and the dev container
- `make build`: build the Native AOT production image (`prod` stage)
- `make build-dev`: build the dev container image (`dev` stage)
- `make run`: run the production container locally on port 8080
- `make shell`: open a shell in the dev container
- `make test`: run unit tests
- `make test-integration`: run Aspire container integration tests

## License

All rights reserved. See [LICENSE](./LICENSE). This repo is public for
portfolio/demonstration purposes only, no permission is granted to reuse its
contents.
