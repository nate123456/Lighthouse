#!/usr/bin/env bash
set -euo pipefail

say() {
    printf '[delta-analyzer] %s\n' "$1"
}

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"

DEFAULT_DELTA_ROOT="$(cd "$REPO_ROOT/../delta" 2>/dev/null && pwd || true)"
DELTA_ROOT="${DELTA_ROOT:-$DEFAULT_DELTA_ROOT}"

usage() {
    cat <<'USAGE'
Usage: delta-analyzer-scan.sh [options] [-- <dotnet build args>]

Options:
  --project <path or name>   Build a specific project instead of the whole solution.
                             Repeat to run multiple project builds sequentially.
  -h, --help                 Show this help message and exit.

Examples:
  ./scripts/delta-analyzer-scan.sh
  ./scripts/delta-analyzer-scan.sh --project Delta.Domain -- -v minimal
USAGE
}

PROJECTS=()
BUILD_ARGS=()

while [[ $# -gt 0 ]]; do
    case "$1" in
        --project)
            if [[ $# -lt 2 ]]; then
                say "Missing value for --project"
                usage
                exit 1
            fi
            PROJECTS+=("$2")
            shift 2
            ;;
        --project=*)
            PROJECTS+=("${1#*=}")
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        --)
            shift
            while [[ $# -gt 0 ]]; do
                BUILD_ARGS+=("$1")
                shift
            done
            break
            ;;
        *)
            BUILD_ARGS+=("$1")
            shift
            ;;
    esac
done

if [[ -z "$DELTA_ROOT" || ! -d "$DELTA_ROOT" ]]; then
    say "Unable to locate the delta repository. Set DELTA_ROOT to its path."
    exit 1
fi

DELTA_SOLUTION="$DELTA_ROOT/Delta/Delta.sln"
PROPS_FILE="$DELTA_ROOT/Delta/Directory.Build.props"

if [[ ! -f "$DELTA_SOLUTION" ]]; then
    say "Could not find Delta.sln at $DELTA_SOLUTION"
    exit 1
fi

if [[ ! -f "$PROPS_FILE" ]]; then
    say "Could not find Directory.Build.props at $PROPS_FILE"
    exit 1
fi

read_prop() {
    local result
    result=$(perl -ne 'BEGIN { $found = 0 } if (/<EnableThrowawayAnalyzers\b[^>]*>(true|false)<\/EnableThrowawayAnalyzers>/i) { print lc $1; $found = 1; last } END { exit($found ? 0 : 1) }' "$PROPS_FILE")
    local exit_code=$?
    if [[ $exit_code -eq 0 && -n "$result" ]]; then
        echo "$result"
        return 0
    else
        # Property not found - default to false
        echo "false"
        return 0
    fi
}

update_prop() {
    local value="$1"
    if [[ "$value" != "true" && "$value" != "false" ]]; then
        say "Invalid value for EnableThrowawayAnalyzers: $value"
        exit 1
    fi

    perl -0pi -e "s,(<EnableThrowawayAnalyzers\\b[^>]*>)(?:true|false)(</EnableThrowawayAnalyzers>),\\1${value}\\2,i" "$PROPS_FILE"
}

ORIGINAL_VALUE="$(read_prop)"

restore_original_prop() {
    update_prop "$ORIGINAL_VALUE"
}

trap restore_original_prop EXIT

say "Original EnableThrowawayAnalyzers value: $ORIGINAL_VALUE"

if [[ "$ORIGINAL_VALUE" != "false" ]]; then
    say "Warning: expected analyzers to be disabled by default. Proceeding anyway."
fi

update_prop true
say "EnableThrowawayAnalyzers temporarily set to true in $PROPS_FILE"

CONFIGURATION="${BUILD_CONFIGURATION:-Release}"
LOG_DIR="$REPO_ROOT/artifacts/delta-analyzer"
mkdir -p "$LOG_DIR"
RUN_ID="$(date -u +'%Y%m%dT%H%M%SZ')"

slugify() {
    echo "$1" | tr '[:upper:]' '[:lower:]' | tr -c 'a-z0-9._-' '_'
}

resolve_project_path() {
    local raw="$1"
    local candidate=""

    if [[ -f "$raw" ]]; then
        candidate="$raw"
    elif [[ -f "$DELTA_ROOT/$raw" ]]; then
        candidate="$DELTA_ROOT/$raw"
    elif [[ -f "$DELTA_ROOT/Delta/$raw" ]]; then
        candidate="$DELTA_ROOT/Delta/$raw"
    elif [[ "$raw" != *.csproj && -f "$DELTA_ROOT/Delta/$raw/$raw.csproj" ]]; then
        candidate="$DELTA_ROOT/Delta/$raw/$raw.csproj"
    fi

    if [[ -z "$candidate" ]]; then
        say "Unable to resolve project path for '$raw'"
        exit 1
    fi

    python3 - "$candidate" <<'PY'
import os, sys
path = os.path.abspath(sys.argv[1])
print(path)
PY
}

build_target() {
    local target="$1"
    local label="$2"
    local slug="$3"

    local build_log="$LOG_DIR/delta-build-${slug}-${RUN_ID}.log"
    local diag_log="$LOG_DIR/throwaway-diagnostics-${slug}-${RUN_ID}.log"

    say "Running dotnet build for $label (configuration: $CONFIGURATION)"
    pushd "$DELTA_ROOT/Delta" >/dev/null

    local build_cmd=(dotnet build "$target" -c "$CONFIGURATION")
    if [[ ${#BUILD_ARGS[@]} -gt 0 ]]; then
        build_cmd+=("${BUILD_ARGS[@]}")
    fi

    set +e
    "${build_cmd[@]}" >"$build_log" 2>&1
    local build_exit=$?
    set -e

    popd >/dev/null

    grep -E "THR[0-9]{3,}" "$build_log" > "$diag_log" 2>/dev/null || true

    local diag_count=0
    local error_count=0
    if [[ -s "$diag_log" ]]; then
        diag_count=$(wc -l < "$diag_log" | tr -d ' ')
        error_count=$(grep -i "error THR" "$diag_log" | wc -l | tr -d ' ')
        say "Analyzer diagnostics captured in $diag_log (total=$diag_count, errors=$error_count)"
    else
        say "No Throwaway analyzer diagnostics found; leaving an empty log at $diag_log"
    fi

    say "Full build output written to $build_log"

    return $build_exit
}

TARGET_PATHS=()
TARGET_LABELS=()
TARGET_SLUGS=()

if [[ ${#PROJECTS[@]} -eq 0 ]]; then
    TARGET_PATHS+=("$DELTA_SOLUTION")
    TARGET_LABELS+=("Delta.sln")
    TARGET_SLUGS+=("solution")
else
    for project in "${PROJECTS[@]}"; do
        resolved="$(resolve_project_path "$project")"
        label="$(basename "$resolved")"
        label="${label%.csproj}"
        slug="$(slugify "$label")"
        TARGET_PATHS+=("$resolved")
        TARGET_LABELS+=("$label")
        TARGET_SLUGS+=("$slug")
    done
fi

overall_exit=0

for idx in "${!TARGET_PATHS[@]}"; do
    path="${TARGET_PATHS[$idx]}"
    label="${TARGET_LABELS[$idx]}"
    slug="${TARGET_SLUGS[$idx]}"

    if ! build_target "$path" "$label" "$slug"; then
        overall_exit=$?
        break
    fi
done

update_prop "$ORIGINAL_VALUE"
trap - EXIT

if [[ $overall_exit -ne 0 ]]; then
    say "dotnet build failed with exit code $overall_exit"
    exit $overall_exit
fi

say "dotnet build completed successfully"
