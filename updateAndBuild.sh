#!/usr/bin/env bash
#
# Pull this repository, align its submodules at their pinned commits (or move
# them to their upstream master tips when --latest is given), and build the
# solution - the embedded web interface included.

set -euo pipefail

cd "$(dirname "$0")"

latest=false
configuration="Release"

for arg in "$@"; do
    case "$arg" in
        --latest)
            latest=true
            ;;
        --debug)
            configuration="Debug"
            ;;
        *)
            echo "Usage: $0 [--latest] [--debug]" >&2
            exit 2
            ;;
    esac
done

git pull --ff-only
git submodule sync --recursive
git submodule update --init --recursive

if [ "$latest" = true ]; then
    git submodule foreach 'git checkout master && git pull --ff-only'
fi

dotnet build NTSServerCLI.slnx --configuration "$configuration"
