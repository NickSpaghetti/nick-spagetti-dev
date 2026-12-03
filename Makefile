PROJECT_NAME ?= nick-spagetti-dev
IMAGE_OWNER ?= nickspaghetti
REGISTRY_URL = ghcr.io/${IMAGE_OWNER}
IMAGE_NAME ?= ${PROJECT_NAME}
RELEASE_TAG ?= v0
IMAGE_VERSION ?= local
APP_VERSION ?= dev
IMAGE_FULL_NAME = ${REGISTRY_URL}/${IMAGE_NAME}
DOCKERFILE ?= src/NickSpaghetti.Web/Dockerfile
HOST_ARCH := $(shell uname -m)
DEFAULT_PLATFORM := $(if $(filter aarch64 arm64,$(HOST_ARCH)),linux/arm64,linux/amd64)
DOCKER_PLATFORM ?= ${DEFAULT_PLATFORM}
SKIP_BUILD ?= 0
BUILD_DEP := $(if $(filter 1 true,$(SKIP_BUILD)),,build)

# Build docker image by spec
# Parameters:
#	$1 - Docker build target (prod, dev, build)
#	$2 - Docker image tag (local, local-dev, release tag)
define build_image_by_spec
	@DOCKER_BUILDKIT=1 docker build \
		--platform ${DOCKER_PLATFORM} \
		--build-arg APP_VERSION=${APP_VERSION} \
		-f ${DOCKERFILE} \
		--target $1 \
		-t $2 \
		.
endef

.DEFAULT_GOAL := build
.PHONY: help vendor build build-dev build-stage remove which-image start run shell test test-integration test-perf bench-worst-case test-contracts test-lighthouse test-e2e openapi-generate push release-image release migrate-add migrate-script check-migrations install-hooks

vendor:				## Fetch pinned frontend assets (Prism.js) locally via Bun container
	@mkdir -p src/NickSpaghetti.Web/wwwroot/js/prism
	@docker run --rm -u "$$(id -u):$$(id -g)" \
		-v "$$(pwd)/assets:/assets:ro" \
		-v "$$(pwd)/src/NickSpaghetti.Web/wwwroot/js/prism:/out" \
		oven/bun:1.4.5-alpine@sha256:da816670775f4c2b4e990b6b1847cf5540dcdc721a42033dd331ce7a88ba6a3b \
		sh -c "mkdir -p /tmp/a && cp /assets/package.json /assets/bun.lock /tmp/a/ && cd /tmp/a && bun install --frozen-lockfile --ignore-scripts && cp node_modules/prismjs/components/prism-*.min.js /out/ && cp node_modules/prismjs/plugins/autoloader/prism-autoloader.min.js /out/"

help:				## Show help menu
	@grep -E '^[a-zA-Z_\%-]+:.*?## .*$$' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*?## "}; {printf "\033[36m%-30s\033[0m %s\n", $$1, $$2}'

build:				## Build production (Native AOT chiseled) Docker image
	@$(call build_image_by_spec,prod,${IMAGE_FULL_NAME}:local)

build-dev:			## Build development Docker image
	@$(call build_image_by_spec,dev,${IMAGE_FULL_NAME}:local-dev)

build-stage:			## Build the AOT build-stage Docker image
	@$(call build_image_by_spec,build,${IMAGE_FULL_NAME}:local-build)

remove:				## Remove previously built local Docker images
	-@docker rmi ${IMAGE_FULL_NAME}:local
	-@docker rmi ${IMAGE_FULL_NAME}:local-dev

which-image:			## Image identifier helper
	@echo ${IMAGE_FULL_NAME}:${IMAGE_VERSION}

start:				## Start local dev environment via Aspire (containers)
	@mise exec -- dotnet run --project src/NickSpaghetti.AppHost

run:				## Run the production container locally on port 8080
	@docker run --rm -p 8080:8080 ${IMAGE_FULL_NAME}:local

shell:				## Shell into the dev container (prod is distroless/chiseled)
	@docker run -it --rm --entrypoint /bin/bash ${IMAGE_FULL_NAME}:local-dev

test:				## Run unit tests
	@mise exec -- dotnet test --project tests/NickSpaghetti.Web.UnitTests

test-integration:		## Run Aspire container integration tests
	@mise exec -- dotnet test --project tests/NickSpaghetti.Web.IntegrationTests

test-perf: ${BUILD_DEP}		## Run Native AOT container performance, DB contract, and EXPLAIN gates
	@PERF_IMAGE=${IMAGE_FULL_NAME}:local mise exec -- dotnet test --project tests/NickSpaghetti.PerfGates

bench-worst-case: ${BUILD_DEP}	## Run 180-post (~5.8 MB Markdown) worst-case stress benchmark (VmHWM + cgroup cpu.stat)
	@PERF_IMAGE=${IMAGE_FULL_NAME}:local ./scripts/bench-worst-case.sh

test-contracts: ${BUILD_DEP}	## Run Specmatic API contract tests against prod container
	@PERF_IMAGE=${IMAGE_FULL_NAME}:local ./scripts/contract-tests.sh

openapi-generate:		## Generate contracts/openapi.yaml from C# endpoints (Debug-only, never in prod)
	@mise exec -- dotnet build src/NickSpaghetti.Web/NickSpaghetti.Web.csproj -p:GenerateOpenApiSpec=true

test-lighthouse: ${BUILD_DEP}	## Run Lighthouse CLI frontend gates against prod container
	@PERF_IMAGE=${IMAGE_FULL_NAME}:local ./scripts/lighthouse-gate.sh

test-e2e: ${BUILD_DEP}		## Run Playwright E2E user flows and regression suite against prod container
	@PERF_IMAGE=${IMAGE_FULL_NAME}:local mise exec -- dotnet test --project tests/NickSpaghetti.Web.E2ETests

install-hooks:			## Configure git to use tracked .githooks/ (pre-commit & pre-push)
	@chmod +x .githooks/pre-commit .githooks/pre-push
	@git config core.hooksPath .githooks
	@echo "Git hooks enabled (.githooks/pre-commit and .githooks/pre-push)."

push:				## Push image to artifact registry
	@docker tag ${IMAGE_FULL_NAME}:local ${IMAGE_FULL_NAME}:${IMAGE_VERSION}
	@docker push ${IMAGE_FULL_NAME}:${IMAGE_VERSION}

release-image:			## Release CI-verified image to registry
	@docker pull ${IMAGE_FULL_NAME}:${IMAGE_VERSION}
	@docker tag ${IMAGE_FULL_NAME}:${IMAGE_VERSION} ${IMAGE_FULL_NAME}:${RELEASE_TAG}
	@docker push ${IMAGE_FULL_NAME}:${RELEASE_TAG}
	@docker tag ${IMAGE_FULL_NAME}:${IMAGE_VERSION} ${IMAGE_FULL_NAME}:latest
	@docker push ${IMAGE_FULL_NAME}:latest

release:			## Cut and push a GPG-signed release tag (VERSION=v0.3.0)
	@test -n "$(VERSION)" || (echo "Usage: make release VERSION=vX.Y.Z" >&2 && exit 1)
	@echo "$(VERSION)" | grep -Eq '^v[0-9]+\.[0-9]+\.[0-9]+$$' || (echo "ERROR: VERSION '$(VERSION)' must match vX.Y.Z" >&2 && exit 1)
	@test "$$(git rev-parse --abbrev-ref HEAD)" = "main" || (echo "ERROR: must be on 'main' branch to cut a release." >&2 && exit 1)
	@test -z "$$(git status --porcelain)" || (echo "ERROR: working tree is not clean." >&2 && exit 1)
	@git fetch origin main --tags >/dev/null
	@test "$$(git rev-parse HEAD)" = "$$(git rev-parse origin/main)" || (echo "ERROR: local 'main' is not synced with 'origin/main'." >&2 && exit 1)
	@! git rev-parse -q --verify "refs/tags/$(VERSION)" >/dev/null || (echo "ERROR: tag '$(VERSION)' already exists." >&2 && exit 1)
	@git tag -s "$(VERSION)" -m "$(VERSION)"
	@git push origin "$(VERSION)"
	@echo "Signed tag $(VERSION) pushed — release.yml workflow triggered."

migrate-add:			## Add an EF Core migration (NAME=InitialCreate)
	@test -n "$(NAME)" || (echo "Usage: make migrate-add NAME=<MigrationName>" && exit 1)
	@mise exec -- dotnet ef migrations add $(NAME) --project src/NickSpaghetti.Migrations

migrate-script:			## Generate combined & per-version SQL migration scripts for sqld and Turso
	@./scripts/generate-migrations.sh

check-migrations:		## Verify EF model sync, append-only order, and clean SQLite apply (.NET 11 file-based C#)
	@mise exec -- dotnet run scripts/check-migrations.cs
