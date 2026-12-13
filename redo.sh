#!/usr/bin/env sh
#
# Re-sync and initialize every submodule recorded in .gitmodules (idempotent).

set -eu

cd "$(dirname "$0")"

git submodule sync --recursive
git submodule update --init --recursive
