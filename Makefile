# qol-craft-planet-crafter (try2-claude) — front door. Two speeds:
#   make verify-and-fix   after every edit (format + pure-logic tests, no game files needed)
#   make verify           once before "done" (no auto-fix; Release -warnaserror build + zip hygiene)
# MAKEFLAGS must stay above the first $(shell ...) or --no-print-directory silently does nothing.
MAKEFLAGS += --no-print-directory --warn-undefined-variables
VERBOSE ?= 0
ifeq ($(VERBOSE),1)
  Q :=
else
  Q := @
endif
SHELL := /usr/bin/env bash
.SHELLFLAGS := -euo pipefail -c
# Hold the mise pin in non-interactive shells (agent sessions never fire mise's directory hook).
MISE_BIN_PATHS := $(shell command -v mise >/dev/null 2>&1 && mise bin-paths 2>/dev/null | tr '\n' ':')
export PATH := $(MISE_BIN_PATHS)$(PATH)
export DOTNET_CLI_TELEMETRY_OPTOUT := 1
export DOTNET_NOLOGO := 1
PROJECT_NAME := qol-craft-planet-crafter (try2-claude)
.SILENT:
.DEFAULT_GOAL := help

FILE ?= Makefile
RUN_LABEL := try2-claude
PLUGIN := src/QolCraft/QolCraft.csproj
TESTS := tests/QolCraft.Tests/QolCraft.Tests.csproj
DIST := dist

HEADER := ==================================================
GREEN := \033[0;32m
RESET := \033[0m

.PHONY: help status check-toolchain install fmt lint test build package zip-check \
	phony-check verify verify-and-fix audit clean

help: ## ✨ Show this help message
	@printf "\n$(GREEN)$(PROJECT_NAME)$(RESET) — Available targets:\n\n"
	@awk -F ':.*?## ' -v green="$(GREEN)" -v reset="$(RESET)" '/^[a-zA-Z0-9_-]+:.*?## / {printf "  %s%-18s%s %s\n", green, $$1, reset, $$2}' $(MAKEFILE_LIST) | sort

status: ## 📊 Project status (AI-optimised)
	$(Q)echo "$(HEADER)"
	$(Q)echo "📊 $(PROJECT_NAME) — PROJECT STATUS"
	$(Q)echo "$(HEADER)"
	$(Q)echo "🧰 dotnet: $$(dotnet --version 2>/dev/null | head -1 || echo 'N/A')"
	$(Q)echo "🏷️  version.txt: $$(head -1 version.txt) ($(RUN_LABEL))"
	$(Q)echo "🌿 Branch: $$(git branch --show-current 2>/dev/null || echo 'N/A')"
	$(Q)echo "📅 Last commit: $$(git --no-pager log -1 --format='%h %s (%cr)' 2>/dev/null || echo 'N/A')"
	$(Q)if [ -n "$$(git status -s 2>/dev/null)" ]; then echo "📝 Changed files:"; git status -s; else echo "✅ Working directory clean"; fi
	$(Q)echo "$(HEADER)"

check-toolchain: ## 🧰 Fail when the running dotnet SDK differs from the mise.toml pin
	$(Q)pinned="$$(sed -n 's/^dotnet = "\(.*\)"$$/\1/p' mise.toml)"; \
	running="$$(dotnet --version 2>/dev/null || true)"; \
	if [ -z "$$pinned" ]; then echo "❌ check-toolchain: no dotnet pin in mise.toml"; echo "   fix with: mise use --pin dotnet@<version>"; exit 1; fi; \
	if [ "$$running" != "$$pinned" ]; then \
	  echo "❌ check-toolchain: running dotnet '$$running' but mise.toml pins $$pinned"; \
	  echo "   Diagnose: mise current dotnet (expects $$pinned). A fresh clone is untrusted — run: mise trust"; \
	  echo "   Not installed? run: mise install"; \
	  exit 1; \
	fi; \
	echo "✅ Toolchain: dotnet $$pinned matches mise.toml"

install: ## 📦 Restore NuGet packages for the test project (no game files needed)
	$(Q)dotnet restore $(TESTS) -v q
	$(Q)echo "✅ INSTALL: PASSED"

fmt: ## 🎨 Auto-format all C# in the test project (which links every pure-logic file) and the plugin
	$(Q)dotnet format $(TESTS) -v q
	$(Q)if [ -f "$$(scripts/game-path.sh)/Planet Crafter_Data/Managed/Assembly-CSharp.dll" ]; then dotnet format $(PLUGIN) -v q; \
	  else echo "ℹ️  fmt: game not found, formatted pure logic + tests only"; fi
	$(Q)echo "✅ FMT: done"

lint: ## 🔍 Format check (no changes) for plugin + tests, and shellcheck over tracked and new *.sh
	$(Q)dotnet format $(TESTS) --verify-no-changes -v q || { echo "❌ LINT: formatting drift"; echo "   fix with: make fmt"; exit 1; }
	$(Q)dotnet format $(PLUGIN) --verify-no-changes -v q || { echo "❌ LINT: formatting drift in the plugin"; echo "   fix with: make fmt"; exit 1; }
	$(Q)files="$$( { git ls-files '*.sh'; git ls-files --others --exclude-standard '*.sh'; } | sort -u)"; \
	count="$$(printf '%s\n' "$$files" | grep -c . || true)"; \
	[ "$$count" -gt 0 ] || { echo "❌ LINT: no *.sh found — the glob or the checkout is wrong"; exit 1; }; \
	if command -v shellcheck >/dev/null 2>&1; then printf '%s\n' "$$files" | xargs shellcheck; echo "✅ LINT: PASSED (C# format + shellcheck over $$count script(s))"; \
	else echo "✅ LINT: PASSED (C# format; shellcheck NOT RUN — not installed)"; fi

test: ## 🧪 Run the linked pure-logic NUnit suite (zero game DLLs)
	$(Q)mkdir -p build
	$(Q)dotnet test $(TESTS) -v q --nologo | tee build/test.log | grep -E "Passed!|Failed!|error|Failed " || true
	$(Q)grep -q "Passed!" build/test.log || { echo "❌ TEST: FAILED"; echo "   see: build/test.log, or run: dotnet test $(TESTS)"; exit 1; }
	$(Q)echo "✅ TEST: PASSED"

build: ## 🔨 Release build of the plugin with warnings as errors (needs the game installed; never copies game DLLs)
	$(Q)mkdir -p build
	$(Q)dotnet build $(PLUGIN) -c Release -warnaserror --nologo -v q --no-incremental > build/build.log 2>&1 || { cat build/build.log; echo "❌ BUILD: FAILED"; echo "   game elsewhere? run: make build PLANET_CRAFTER_PATH=<game folder>"; exit 1; }
	$(Q)echo "✅ BUILD: PASSED ($$(cat src/QolCraft/obj/display-version.txt))"

package: build ## 📦 Build the installable POSIX zip under dist/ (never installs into the game)
	$(Q)scripts/package.sh "$(DIST)" "$(RUN_LABEL)"

zip-check: ## 🧷 Verify the dist zip: POSIX entry paths, expected files only, no game DLLs, run label stamped
	$(Q)scripts/check-zip.sh "$(DIST)" "$(RUN_LABEL)"

phony-check: ## 🔗 Fail when documented targets and .PHONY disagree either way (FILE=another Makefile)
	$(Q)scripts/phony-check.sh "$(FILE)"

verify: ## ✅ Full gate, no auto-fix: toolchain, phony, lint, tests, Release -warnaserror build, package, zip check
	$(Q)mkdir -p build
	$(Q)echo "🤖 AI Agents: wait for full completion"
	$(Q)$(MAKE) check-toolchain
	$(Q)$(MAKE) phony-check
	$(Q)$(MAKE) lint
	$(Q)$(MAKE) test
	$(Q)$(MAKE) package
	$(Q)$(MAKE) zip-check
	$(Q)echo "🎉 ALL CHECKS PASSED! (toolchain, phony, lint, test, build, package, zip-check)"
	$(Q)echo "   Proves: compile + pure logic + package hygiene. Does NOT prove in-game behaviour — see docs/Testing.md."

verify-and-fix: ## ⚡ After every edit: auto-format, then the fast pure-logic tests (no game files needed)
	$(Q)mkdir -p build
	$(Q)$(MAKE) check-toolchain
	$(Q)$(MAKE) fmt
	$(Q)$(MAKE) test
	$(Q)echo "🎉 FAST CHECKS PASSED (fmt, test)"

audit: ## 🛡️ Pin drift (mise.toml vs running SDK) and known-vulnerable NuGet packages (needs network)
	$(Q)$(MAKE) check-toolchain
	$(Q)dotnet list $(TESTS) package --vulnerable --include-transitive || { echo "❌ AUDIT: could not query NuGet (offline?)"; echo "   retry online: make audit"; exit 1; }
	$(Q)dotnet list $(TESTS) package --outdated || true
	$(Q)echo "✅ AUDIT: done (review the tables above)"

clean: ## 🧹 Remove build output, test output and dist/
	$(Q)rm -rf build $(DIST) src/QolCraft/bin src/QolCraft/obj tests/QolCraft.Tests/bin tests/QolCraft.Tests/obj
	$(Q)echo "✅ CLEAN: done"
