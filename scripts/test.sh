#!/usr/bin/env bash
set -euo pipefail
SECONDS=0

format_duration() {
  local total=${1:-0}
  if [[ -z "${total}" ]]; then
    total=0
  fi
  local sign=""
  if (( total < 0 )); then
    total=$(( -total ))
    sign="-"
  fi
  local h=$(( total / 3600 ))
  local m=$(( (total % 3600) / 60 ))
  local s=$(( total % 60 ))
  printf "%s%02d:%02d:%02d" "${sign}" "${h}" "${m}" "${s}"
}

timespan_to_seconds() {
  python3 - "$1" <<'PY'
import sys
val=sys.argv[1]
if not val:
    print(0)
    sys.exit()
try:
    if val.endswith('ms'):
        print(max(1,int(round(float(val[:-2])/1000))))
    elif val.endswith('s'):
        print(int(round(float(val[:-1]))))
    elif val.endswith('m'):
        print(int(round(float(val[:-1])*60)))
    elif val.endswith('h'):
        print(int(round(float(val[:-1])*3600)))
    elif ':' in val:
        parts=val.split(':')
        parts=[int(p) for p in parts]
        if len(parts)==3:
            h,m,s=parts
        elif len(parts)==2:
            h=0
            m,s=parts
        else:
            h=0
            m=0
            s=parts[0]
        print(h*3600+m*60+s)
    else:
        print(int(round(float(val))))
except Exception:
    print(0)
PY
}

numeric_or_zero() {
  local value="$1"
  if [[ -n "${value}" && "${value}" =~ ^[0-9]+$ ]]; then
    echo "${value}"
  else
    echo "0"
  fi
}

is_truthy() {
  local value="${1:-}"
  value="$(printf '%s' "${value}" | tr '[:upper:]' '[:lower:]')"
  case "${value}" in
    1|true|on|yes|enabled)
      return 0
      ;;
  esac
  return 1
}

clamp_positive_int() {
  local raw="${1:-0}"
  if [[ -n "${raw}" && "${raw}" =~ ^[0-9]+$ && ${raw} -gt 0 ]]; then
    echo "${raw}"
  else
    echo "0"
  fi
}

estimate_test_count() {
  local discover_log
  discover_log="$(mktemp)"
  local discover_cmd=(dotnet test --list-tests --nologo --verbosity quiet)

  # Add appropriate test targets based on mode
  if [[ -n "${test_mode}" && "${test_mode}" != "all" ]]; then
    for project in "${test_projects[@]}"; do
      discover_cmd+=("${project}")
    done
  elif [[ -n "${target_path}" ]]; then
    discover_cmd+=("${target_path}")
  fi

  # Add filtered user args (excluding mode arguments)
  if [[ ${#filtered_user_args[@]} -gt 0 ]]; then
    discover_cmd+=("${filtered_user_args[@]}")
  fi

  if [[ "${built_project}" == "true" ]]; then
    discover_cmd+=(--no-build)
  fi
  set +e
  "${discover_cmd[@]}" >"${discover_log}" 2>&1
  local status=$?
  set -e
  local total=0
  if [[ ${status} -eq 0 ]]; then
    local total_line
    total_line=$(grep -E 'Total tests:' "${discover_log}" | tail -n1 || true)
    if [[ -n "${total_line}" ]]; then
      total=$(echo "${total_line}" | awk -F': ' '{print $2}' | tr -cd '0-9')
    fi
  fi
  rm -f "${discover_log}"
  if [[ -z "${total}" ]]; then
    total=0
  fi
  echo "${total}"
  return 0
}

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

timestamp="$(date -u '+%Y%m%dT%H%M%SZ')"
log_dir="${REPO_ROOT}/ci-test-reports"
mkdir -p "${log_dir}"
log_file="${log_dir}/test_${timestamp}.log"
: >"${log_file}"

diagnostics_enabled=false
if is_truthy "${DELTA_TEST_DIAGNOSTICS:-}"; then
  diagnostics_enabled=true
fi

diagnostics_skip_trace=false
if is_truthy "${DELTA_TEST_DIAGNOSTICS_SKIP_TRACE:-}"; then
  diagnostics_skip_trace=true
fi

diagnostics_skip_counters=false
if is_truthy "${DELTA_TEST_DIAGNOSTICS_SKIP_COUNTERS:-}"; then
  diagnostics_skip_counters=true
fi

diagnostics_skip_stack=false
if is_truthy "${DELTA_TEST_DIAGNOSTICS_SKIP_STACK:-}"; then
  diagnostics_skip_stack=true
fi

diagnostics_skip_slowtests=false
if is_truthy "${DELTA_TEST_DIAGNOSTICS_SKIP_SLOWTESTS:-}"; then
  diagnostics_skip_slowtests=true
fi

diagnostics_top_n=$(clamp_positive_int "${DELTA_TEST_DIAGNOSTICS_TOP:-10}")
if [[ ${diagnostics_top_n} -le 0 ]]; then
  diagnostics_top_n=10
fi

diagnostics_stack_threshold_literal="${DELTA_TEST_DIAGNOSTICS_STACK_THRESHOLD:-60s}"
diagnostics_stack_threshold=$(timespan_to_seconds "${diagnostics_stack_threshold_literal}")
if [[ -z "${diagnostics_stack_threshold}" || ${diagnostics_stack_threshold} -le 0 ]]; then
  diagnostics_stack_threshold=60
fi

diagnostics_counter_providers="${DELTA_TEST_DIAGNOSTICS_COUNTERS:-System.Runtime}"
diagnostics_counters_interval=$(clamp_positive_int "${DELTA_TEST_DIAGNOSTICS_COUNTER_INTERVAL:-1}")
if [[ ${diagnostics_counters_interval} -le 0 ]]; then
  diagnostics_counters_interval=1
fi
diagnostics_rerun_session_literal="${DELTA_TEST_DIAGNOSTICS_RERUN_TIMEOUT:-15s}"
diagnostics_auto_on_failure=true
if [[ -n "${DELTA_TEST_DIAGNOSTICS_AUTO_ON_FAILURE:-}" ]]; then
  if is_truthy "${DELTA_TEST_DIAGNOSTICS_AUTO_ON_FAILURE}"; then
    diagnostics_auto_on_failure=true
  else
    diagnostics_auto_on_failure=false
  fi
fi

diagnostics_trace_enabled=false
diagnostics_counters_enabled=false
diagnostics_stack_enabled=false
diagnostics_slow_enabled=false
diagnostics_speedscope_enabled=true

configure_diagnostics_features() {
  diagnostics_trace_enabled=false
  diagnostics_counters_enabled=false
  diagnostics_stack_enabled=false
  diagnostics_slow_enabled=false
  diagnostics_speedscope_enabled=true

  if [[ "${diagnostics_enabled}" == "true" ]]; then
    if [[ "${diagnostics_skip_trace}" != "true" ]]; then
      diagnostics_trace_enabled=true
    fi
    if [[ "${diagnostics_skip_counters}" != "true" ]]; then
      diagnostics_counters_enabled=true
    fi
    if [[ "${diagnostics_skip_stack}" != "true" ]]; then
      diagnostics_stack_enabled=true
    fi
    if [[ "${diagnostics_skip_slowtests}" != "true" ]]; then
      diagnostics_slow_enabled=true
    fi
  fi

  if [[ "${diagnostics_trace_enabled}" == "true" ]]; then
    if ! command -v dotnet-trace >/dev/null 2>&1; then
      echo "dotnet-trace not detected on PATH; skipping trace diagnostics." >&2
      diagnostics_trace_enabled=false
    fi
  fi

  if [[ "${diagnostics_counters_enabled}" == "true" ]]; then
    if ! command -v dotnet-counters >/dev/null 2>&1; then
      echo "dotnet-counters not detected on PATH; skipping runtime counter diagnostics." >&2
      diagnostics_counters_enabled=false
    fi
  fi

  if [[ "${diagnostics_stack_enabled}" == "true" ]]; then
    if ! command -v dotnet-stack >/dev/null 2>&1; then
      echo "dotnet-stack not detected on PATH; skipping thread snapshot diagnostics." >&2
      diagnostics_stack_enabled=false
    fi
  fi
}

ensure_diagnostics_dir() {
  if [[ ! -d "${diagnostics_base_dir}" ]]; then
    mkdir -p "${diagnostics_base_dir}"
  fi
}

activate_diagnostics_context() {
  if [[ "${diagnostics_enabled}" != "true" ]]; then
    diagnostics_enabled=true
  fi
  configure_diagnostics_features
  ensure_diagnostics_dir
}

override_session_timeout_runsettings() {
  local seconds="$1"
  if [[ -z "${seconds}" || ${seconds} -le 0 ]]; then
    return
  fi
  local timeout_ms=$((seconds * 1000))
  if [[ "${cmd_has_runsettings}" != "true" ]]; then
    runsettings_file="$(mktemp).runsettings"
    cmd+=(--settings "${runsettings_file}")
    cmd_has_runsettings=true
  fi
  cat >"${runsettings_file}" <<EOF
<RunSettings>
  <RunConfiguration>
    <TestSessionTimeout>${timeout_ms}</TestSessionTimeout>
  </RunConfiguration>
</RunSettings>
EOF
}

configure_diagnostics_features

diagnostics_base_dir="${log_dir}/diagnostics_${timestamp}"
if [[ "${diagnostics_enabled}" == "true" ]]; then
  ensure_diagnostics_dir
fi

diagnostics_run_index=0
declare -a diagnostics_trx_files
declare -a diagnostics_trace_files
declare -a diagnostics_trace_speedscope_files
declare -a diagnostics_counters_files
declare -a diagnostics_stack_files
declare -a diagnostics_stack_highlights
declare -a diagnostics_section_refs
diagnostics_auto_triggered=false
diagnostics_failed_target=""
diagnostics_forced_reason=""
diagnostics_run_descriptor=""
diagnostics_rerun_timeout_seconds=$(timespan_to_seconds "${diagnostics_rerun_session_literal}")
if [[ -z "${diagnostics_rerun_timeout_seconds}" || ${diagnostics_rerun_timeout_seconds} -le 0 ]]; then
  diagnostics_rerun_timeout_seconds=15
fi

relative_path() {
  local full_path="$1"
  if [[ "${full_path}" == "${REPO_ROOT}"* ]]; then
    echo "${full_path#${REPO_ROOT}/}"
  else
    echo "${full_path}"
  fi
}

append_diag_header() {
  local section_key="$1"
  local heading="$2"
  local current_lines
  current_lines=$(wc -l <"${log_file}" | awk '{print $1}')
  {
    echo ""
    echo "${heading}"
  } >>"${log_file}"
  local header_line=$((current_lines + 2))
  diagnostics_section_refs+=("${section_key}@L${header_line}")
}

append_diag_summary_section() {
  if [[ "${diagnostics_enabled}" != "true" ]]; then
    return
  fi

  append_diag_header "diagnostics_summary" "==== Diagnostics: Summary ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="

  local collectors=(
    "trace=$([[ ${diagnostics_trace_enabled} == true ]] && echo on || echo off)"
    "counters=$([[ ${diagnostics_counters_enabled} == true ]] && echo on || echo off)"
    "stack=$([[ ${diagnostics_stack_enabled} == true ]] && echo on || echo off)"
    "slowtests=$([[ ${diagnostics_slow_enabled} == true ]] && echo on || echo off)"
  )

  {
    echo "Run descriptor: ${diagnostics_run_descriptor:-unknown}"
    echo "Trigger: ${diagnostics_forced_reason:-manual run}"
    echo "Automatic rerun: ${diagnostics_auto_triggered:-false}"
    echo "Collectors: ${collectors[*]}"
    if [[ ${#diagnostics_trace_files[@]} -gt 0 ]]; then
      local rel_traces=()
      for path in "${diagnostics_trace_files[@]}"; do
        rel_traces+=("$(relative_path "${path}")")
      done
      echo "Trace files: ${rel_traces[*]}"
    fi
    if [[ ${#diagnostics_counters_files[@]} -gt 0 ]]; then
      local rel_counters=()
      for path in "${diagnostics_counters_files[@]}"; do
        rel_counters+=("$(relative_path "${path}")")
      done
      echo "Counter files: ${rel_counters[*]}"
    fi
    if [[ ${#diagnostics_stack_files[@]} -gt 0 ]]; then
      local rel_stacks=()
      for path in "${diagnostics_stack_files[@]}"; do
        rel_stacks+=("$(relative_path "${path}")")
      done
      echo "Thread snapshots: ${rel_stacks[*]}"
    fi
    if [[ ${#diagnostics_trx_files[@]} -gt 0 ]]; then
      local rel_trx=()
      for path in "${diagnostics_trx_files[@]}"; do
        rel_trx+=("$(relative_path "${path}")")
      done
      echo "TRX files: ${rel_trx[*]}"
    fi
    if [[ ${#diagnostics_stack_highlights[@]} -gt 0 ]]; then
      echo "Top stack samples:"
      for highlight in "${diagnostics_stack_highlights[@]}"; do
        echo "  ${highlight}"
      done
    fi
  } >>"${log_file}"
}

append_slow_tests_section() {
  if [[ ${#diagnostics_trx_files[@]} -eq 0 ]]; then
    return
  fi

  append_diag_header "diagnostics_slow_tests" "==== Diagnostics: Slow tests ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="

  local python_output
  if python_output=$(python3 - "${diagnostics_top_n}" "${test_mode:-default}" "${diagnostics_trx_files[@]}" <<'PY'
import sys
import xml.etree.ElementTree as ET

def parse_duration(raw: str) -> float:
    if not raw:
        return None
    try:
        if raw.count(':') == 2:
            h, m, s = raw.split(':')
            return int(h) * 3600 + int(m) * 60 + float(s)
        return float(raw)
    except Exception:
        return None

def fmt(seconds: float) -> str:
    if seconds is None:
        return "0.0s"
    seconds = float(seconds)
    h = int(seconds // 3600)
    m = int((seconds % 3600) // 60)
    s = seconds % 60
    if h:
        return f"{h}h {m}m {s:04.1f}s"
    if m:
        return f"{m}m {s:04.1f}s"
    return f"{s:0.1f}s"

def truncate(text: str, limit: int = 80) -> str:
    if not text:
        return ""
    if len(text) <= limit:
        return text
    return text[:limit - 1] + "…"

def rerun_command(test_name: str) -> str:
    base = "scripts/test.sh"
    mode = (mode_hint or "").strip()
    if mode and mode not in ("default", "all"):
        base = f"{base} {mode}"
    elif mode == "all":
        base = f"{base} all"
    return f'DELTA_TEST_DIAGNOSTICS=1 {base} --filter FullyQualifiedName~"{test_name}"'

top_n = int(sys.argv[1]) if len(sys.argv) > 1 else 10
mode_hint = sys.argv[2] if len(sys.argv) > 2 else "default"
files = sys.argv[3:]
entries = []
ns = {'t': 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010'}
for path in files:
    try:
        tree = ET.parse(path)
    except Exception:
        continue
    root = tree.getroot()
    definitions = {}
    for ut in root.findall('.//t:UnitTest', ns):
        test_id = ut.attrib.get('id')
        tm = ut.find('t:TestMethod', ns)
        class_name = tm.attrib.get('className') if tm is not None else ''
        definitions[test_id] = class_name
    for res in root.findall('.//t:UnitTestResult', ns):
        if res.attrib.get('outcome') != 'Passed':
            continue
        duration = parse_duration(res.attrib.get('duration'))
        if duration is None:
            continue
        fq = res.attrib.get('testName') or res.attrib.get('testId') or ''
        class_name = definitions.get(res.attrib.get('testId'), '')
        entries.append({
            'duration': duration,
            'test': fq,
            'class': class_name,
            'source': path,
        })

entries.sort(key=lambda e: e['duration'], reverse=True)

if not entries:
    print("(no passed tests captured in TRX logs)")
    sys.exit(0)

total_time = sum(e['duration'] for e in entries)
tail = entries[top_n:]
top_entries = entries[:top_n]

print("| rank | duration | test | class |")
print("| ---- | -------- | ---- | ----- |")
for idx, entry in enumerate(top_entries, start=1):
    print(f"| {idx} | {fmt(entry['duration'])} | {truncate(entry['test'])} | {truncate(entry['class'])} |")

if tail:
    tail_time = sum(e['duration'] for e in tail)
    print(f"Tail ({len(tail)} tests) cumulative {fmt(tail_time)}")

print(f"Files analyzed: {len(files)}; tracked tests: {len(entries)}; total recorded time {fmt(total_time)}")

if top_entries:
    print("")
    print("Diagnostics rerun commands (top 3):")
    for entry in top_entries[:3]:
        print(f"  {rerun_command(entry['test'])}")
PY
  ); then
    if [[ -n "${python_output}" ]]; then
      echo "${python_output}" >>"${log_file}"
    else
      echo "(no passed tests captured in TRX logs)" >>"${log_file}"
    fi
  else
    echo "(failed to parse TRX results)" >>"${log_file}"
  fi

  local rel_trx_paths=()
  for trx in "${diagnostics_trx_files[@]}"; do
    rel_trx_paths+=("$(relative_path "${trx}")")
  done
  if [[ ${#rel_trx_paths[@]} -gt 0 ]]; then
    echo "TRX files: ${rel_trx_paths[*]}" >>"${log_file}"
  fi

  if [[ -n "${diagnostics_run_descriptor}" ]]; then
    echo "Run descriptor: ${diagnostics_run_descriptor}" >>"${log_file}"
  fi
  if [[ -n "${diagnostics_forced_reason}" ]]; then
    echo "Completion reason: ${diagnostics_forced_reason}" >>"${log_file}"
  fi
  if [[ "${diagnostics_auto_triggered}" == "true" ]]; then
    echo "(collected via automatic rerun after aborted session)" >>"${log_file}"
  fi
}

append_cpu_section() {
  if [[ ${#diagnostics_trace_files[@]} -eq 0 ]]; then
    return
  fi

  append_diag_header "diagnostics_cpu" "==== Diagnostics: CPU hot paths ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="

  for idx in "${!diagnostics_trace_files[@]}"; do
    local trace_file="${diagnostics_trace_files[$idx]}"
    local speedscope_file="${diagnostics_trace_speedscope_files[$idx]:-}"
    local rel_path
    rel_path=$(relative_path "${trace_file}")
    {
      echo ""
      echo "---- ${rel_path} (Top ${diagnostics_top_n} methods) ----"
      if dotnet-trace report "${trace_file}" topN --number "${diagnostics_top_n}" 2>/dev/null | sed 's/^/    /'; then
        :
      else
        echo "    (failed to analyze ${rel_path})"
      fi
      if [[ -n "${speedscope_file}" && -f "${speedscope_file}" ]]; then
        echo "    Speedscope: $(relative_path "${speedscope_file}")"
        echo "    Load in browser: open https://www.speedscope.app/ and import the file above"
      fi
    } >>"${log_file}"
  done
}

append_counters_section() {
  if [[ ${#diagnostics_counters_files[@]} -eq 0 ]]; then
    return
  fi

  append_diag_header "diagnostics_counters" "==== Diagnostics: Runtime counters ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="

  local python_output
  if python_output=$(python3 - "${diagnostics_counters_files[@]}" <<'PY'
import sys
import json
from collections import defaultdict

files = sys.argv[1:]
if not files:
    print("(no counter files found)")
    sys.exit(0)

def load_file(path):
    try:
        with open(path, 'r', encoding='utf-8') as f:
            return json.load(f)
    except Exception:
        return None

def pick(evt, *names):
    for name in names:
        if name in evt:
            return evt[name]
    lower = {k.lower(): v for k, v in evt.items()}
    for name in names:
        key = name.lower()
        if key in lower:
            return lower[key]
    return None

aggregate = defaultdict(list)
seen_events = False

for path in files:
    data = load_file(path)
    if not data:
        continue
    events = data.get('Events') or data.get('events')
    if not events:
        continue
    seen_events = True
    for evt in events:
        name = pick(evt, 'DisplayName', 'displayName', 'displayname', 'Counter', 'counter', 'Name', 'name')
        if not name:
            continue
        tags = pick(evt, 'Tags', 'tags', 'meterTags', 'metertags', 'instrumentTags', 'instrumenttags') or ''
        value = pick(evt, 'Mean', 'mean', 'Value', 'value')
        if value is None:
            continue
        try:
            value = float(value)
        except (TypeError, ValueError):
            continue
        key = name.strip()
        if tags and str(tags).strip():
            key = f"{key} [{str(tags).strip()}]"
        aggregate[key].append(value)

if not seen_events or not aggregate:
    print("(counter stream empty; target finished too quickly)")
    sys.exit(0)

def fmt_general(values):
    avg = sum(values) / len(values)
    mx = max(values)
    return f"avg {avg:0.2f} | max {mx:0.2f}"

def fmt_percent(values):
    avg = (sum(values) / len(values)) * 100.0
    mx = max(values) * 100.0
    return f"avg {avg:0.1f}% | max {mx:0.1f}%"

def fmt_mb(values):
    unit = 1024 * 1024
    avg = (sum(values) / len(values)) / unit
    mx = max(values) / unit
    return f"avg {avg:0.1f} MB | max {mx:0.1f} MB"

def fmt_kb(values):
    unit = 1024
    avg = (sum(values) / len(values)) / unit
    mx = max(values) / unit
    return f"avg {avg:0.1f} KB/s | max {mx:0.1f} KB/s"

def fmt_ms(values):
    avg = (sum(values) / len(values)) * 1000.0
    mx = max(values) * 1000.0
    return f"avg {avg:0.2f} ms/s | max {mx:0.2f} ms/s"

def fmt_rate(values, label):
    avg = sum(values) / len(values)
    mx = max(values)
    return f"avg {avg:0.2f} {label} | max {mx:0.2f} {label}"

preferences = [
    ("CPU user % (1 core)", lambda key: key.startswith('dotnet.process.cpu.time') and 'cpu.mode=user' in key, fmt_percent),
    ("CPU system % (1 core)", lambda key: key.startswith('dotnet.process.cpu.time') and 'cpu.mode=system' in key, fmt_percent),
    ("Working set", lambda key: key.startswith('dotnet.process.memory.working_set'), fmt_mb),
    ("GC alloc", lambda key: key.startswith('dotnet.gc.heap.total_allocated'), fmt_kb),
    ("GC pause", lambda key: key.startswith('dotnet.gc.pause.time'), fmt_ms),
    ("Lock contention", lambda key: key.startswith('dotnet.monitor.lock_contentions'), lambda v: fmt_rate(v, 'locks/s')),
    ("ThreadPool queue", lambda key: key.startswith('dotnet.thread_pool.queue.length'), lambda v: fmt_rate(v, 'items/s')),
]

rows = []
used = set()
selected_series = {}

for label, matcher, formatter in preferences:
    selected = next((key for key in aggregate if matcher(key)), None)
    if not selected:
        continue
    rows.append((label, formatter(aggregate[selected])))
    used.add(selected)
    selected_series[label] = aggregate[selected]

if len(rows) < 4:
    leftovers = [key for key in aggregate if key not in used]
    leftovers.sort(key=lambda key: max(aggregate[key]), reverse=True)
    for key in leftovers:
        rows.append((key, fmt_general(aggregate[key])))
        selected_series[key] = aggregate[key]
        if len(rows) >= 6:
            break

print("| metric | avg / max |")
print("| ------ | ---------- |")
for label, summary in rows:
    print(f"| {label} | {summary} |")

observations = []

def mean(values):
    return sum(values) / len(values)

if 'CPU user % (1 core)' in selected_series and 'CPU system % (1 core)' in selected_series:
    cpu_user = mean(selected_series['CPU user % (1 core)']) * 100
    cpu_system = mean(selected_series['CPU system % (1 core)']) * 100
    total = cpu_user + cpu_system
    if total < 25:
        observations.append(f"Observation: CPU stayed under {total:0.1f}% of a single core -> workload was mostly waiting.")
    elif total > 85:
        observations.append(f"Observation: CPU averaged {total:0.1f}% of a core -> consider profiling hot paths.")

if 'Working set' in selected_series:
    avg_ws = mean(selected_series['Working set']) / (1024 * 1024)
    if avg_ws > 512:
        observations.append(f"Observation: Working set averaged {avg_ws:0.0f} MB -> watch for memory bloat.")

if 'GC alloc' in selected_series:
    avg_alloc = mean(selected_series['GC alloc']) / 1024
    if avg_alloc < 64:
        observations.append("Observation: Allocation rate stayed minimal (<64 KB/s).")
    elif avg_alloc > 512:
        observations.append(f"Observation: Allocation rate averaged {avg_alloc:0.0f} KB/s -> GC pressure possible.")

for note in observations[:2]:
    print(note)
PY
  ); then
    if [[ -n "${python_output}" ]]; then
      echo "${python_output}" >>"${log_file}"
    else
      echo "(counter stream empty; target finished too quickly)" >>"${log_file}"
    fi
  else
    echo "(failed to parse runtime counters)" >>"${log_file}"
  fi

  local rel_counter_paths=()
  for counter_file in "${diagnostics_counters_files[@]}"; do
    rel_counter_paths+=("$(relative_path "${counter_file}")")
  done
  if [[ ${#rel_counter_paths[@]} -gt 0 ]]; then
    echo "Counter files: ${rel_counter_paths[*]}" >>"${log_file}"
  fi
}

append_stack_section() {
  if [[ ${#diagnostics_stack_files[@]} -eq 0 ]]; then
    return
  fi

  append_diag_header "diagnostics_threads" "==== Diagnostics: Thread snapshots ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="

  for stack_file in "${diagnostics_stack_files[@]}"; do
    local rel_path
    rel_path=$(relative_path "${stack_file}")
    {
      echo ""
      echo "---- ${rel_path} (first 25 lines) ----"
      sed -n '1,25p' "${stack_file}" | sed 's/^/    /'
    } >>"${log_file}"
  done
}

append_diagnostics_sections() {
  if [[ "${diagnostics_enabled}" != "true" ]]; then
    return
  fi

  append_diag_summary_section
  append_slow_tests_section
  append_cpu_section
  append_counters_section
  append_stack_section
}

run_with_diagnostics() {
  local label="$1"
  local result_dir="$2"
  shift 2
  local run_cmd=("$@")

  mkdir -p "${result_dir}"

  local trace_pid=""
  local counters_pid=""
  local stack_pid=""
  local trace_file="${result_dir}/trace.nettrace"
  local trace_log="${result_dir}/trace_collect.log"
  local counters_prefix="${result_dir}/counters"
  local counters_log="${result_dir}/counters_collect.log"
  local stack_file="${result_dir}/stack.log"

  env DOTNET_TESTING=true "${run_cmd[@]}" >>"${log_file}" 2>&1 &
  local test_pid=$!

  if [[ "${diagnostics_trace_enabled}" == "true" ]]; then
    dotnet-trace collect \
      --process-id "${test_pid}" \
      --profile cpu-sampling \
      --format nettrace \
      --buffersize 1024 \
      --output "${trace_file}" \
      >"${trace_log}" 2>&1 &
    trace_pid=$!
  fi

  if [[ "${diagnostics_counters_enabled}" == "true" ]]; then
    dotnet-counters collect \
      --process-id "${test_pid}" \
      --refresh-interval "${diagnostics_counters_interval}" \
      --format json \
      --output "${counters_prefix}" \
      --counters "${diagnostics_counter_providers}" \
      >"${counters_log}" 2>&1 &
    counters_pid=$!
  fi

  if [[ "${diagnostics_stack_enabled}" == "true" && ${diagnostics_stack_threshold} -gt 0 ]]; then
    (
      sleep "${diagnostics_stack_threshold}"
      if kill -0 "${test_pid}" 2>/dev/null; then
        dotnet-stack report --process-id "${test_pid}" >"${stack_file}" 2>&1
      fi
    ) &
    stack_pid=$!
  fi

  wait "${test_pid}"
  local test_exit=$?

  if [[ -n "${stack_pid}" ]]; then
    if kill -0 "${stack_pid}" 2>/dev/null; then
      kill "${stack_pid}" 2>/dev/null || true
    fi
    wait "${stack_pid}" 2>/dev/null || true
  fi

  if [[ -n "${trace_pid}" ]]; then
    wait "${trace_pid}" 2>/dev/null || true
    if [[ -f "${trace_file}" ]]; then
      local recorded_speedscope=""
      if [[ "${diagnostics_speedscope_enabled}" == "true" ]]; then
        local speedscope_base="${trace_file%.nettrace}"
        if dotnet-trace convert --format speedscope --output "${speedscope_base}" "${trace_file}" >/dev/null 2>&1; then
          local speedscope_candidate="${speedscope_base}.speedscope.json"
          if [[ -f "${speedscope_candidate}" ]]; then
            recorded_speedscope="${speedscope_candidate}"
          fi
        fi
      fi
      diagnostics_trace_files+=("${trace_file}")
      diagnostics_trace_speedscope_files+=("${recorded_speedscope}")
    fi
  fi

  if [[ -n "${counters_pid}" ]]; then
    wait "${counters_pid}" 2>/dev/null || true
    if [[ -f "${counters_prefix}.json" ]]; then
      diagnostics_counters_files+=("${counters_prefix}.json")
    elif [[ -f "${counters_prefix}" ]]; then
      diagnostics_counters_files+=("${counters_prefix}")
    fi
  fi

  if [[ -f "${stack_file}" ]]; then
    diagnostics_stack_files+=("${stack_file}")
  fi

  if [[ "${diagnostics_slow_enabled}" == "true" ]]; then
    local trx_path="${result_dir}/results.trx"
    if [[ -f "${trx_path}" ]]; then
      diagnostics_trx_files+=("${trx_path}")
    fi
  fi

  return "${test_exit}"
}

run_tests_for_target() {
  local project_path="${1:-}"
  local run_cmd=("${cmd[@]}")
  local label=""
  local run_dir="${diagnostics_base_dir}/default"
  if [[ "${diagnostics_enabled}" == "true" ]]; then
    diagnostics_run_index=$((diagnostics_run_index + 1))
    label=$(printf "run%02d" "${diagnostics_run_index}")
    run_dir="${diagnostics_base_dir}/${label}"
    mkdir -p "${run_dir}"
    if [[ "${diagnostics_slow_enabled}" == "true" ]]; then
      local trx_file="${run_dir}/results.trx"
      run_cmd+=(--logger "trx;LogFileName=${trx_file}")
    fi
  fi

  if [[ -n "${project_path}" ]]; then
    run_cmd+=("${project_path}")
  fi

  if [[ "${diagnostics_enabled}" == "true" ]]; then
    run_with_diagnostics "${label:-run00}" "${run_dir}" "${run_cmd[@]}"
    return $?
  fi

  env DOTNET_TESTING=true "${run_cmd[@]}" >>"${log_file}" 2>&1

  return $?
}

USER_ARGS=("$@")
blame_timeout_literal="00:00:15"

built_project=false
target_path=""

# Determine test mode and filter out mode arguments from USER_ARGS
test_mode=""
filtered_user_args=()

if [[ ${#USER_ARGS[@]} -gt 0 ]]; then
  for ((i = 0; i < ${#USER_ARGS[@]}; i++)); do
    arg="${USER_ARGS[$i]}"
    case "${arg}" in
      all|unit|integration|component)
        test_mode="${arg}"
        ;;
      --project)
        if (( i + 1 >= ${#USER_ARGS[@]} )); then
          echo "--project requires a value" >&2
          exit 1
        fi
        i=$((i + 1))
        target_path="${USER_ARGS[$i]}"
        ;;
      --project=*)
        target_path="${arg#--project=}"
        ;;
      *.sln|*.csproj)
        if [[ -z "${target_path}" ]]; then
          target_path="${arg}"
        else
          filtered_user_args+=("${arg}")
        fi
        ;;
      *)
        filtered_user_args+=("${arg}")
        ;;
    esac
  done
fi

if [[ -n "${target_path}" && ! -f "${target_path}" ]]; then
  if [[ -f "${REPO_ROOT}/${target_path}" ]]; then
    target_path="${REPO_ROOT}/${target_path}"
  fi
fi

# Map test modes to specific projects
case "${test_mode}" in
  "unit")
    test_projects=("src/Core/Throwaway.Core.Tests/Throwaway.Core.Tests.csproj")
    ;;
  "integration")
    test_projects=("src/Analyzers/Throwaway.CodeAnalysis.Analyzers.Tests/Throwaway.CodeAnalysis.Analyzers.Tests.csproj")
    ;;
  "component")
    test_projects=("Throwaway.sln")
    ;;
  "all"|*)
    test_projects=("Throwaway.sln")
    ;;
esac

# Use mapped projects or fall back to target_path detection
if [[ -n "${test_mode}" && "${test_mode}" != "all" ]]; then
  # For specific modes, clear target_path to use mapped projects
  target_path=""
elif [[ -z "${target_path}" && -f "Throwaway.sln" ]]; then
  target_path="Throwaway.sln"
fi

echo "Test mode: ${test_mode:-default}"
if [[ -n "${test_mode}" && "${test_mode}" != "all" ]]; then
  echo "Test projects: ${test_projects[*]}"
fi

hang_dump_type="mini"
collect_hang_dumps=true

has_custom_timeout=false
has_custom_dump_type=false
custom_dump_type_value=""
test_filter_summary=""

if [[ ${#filtered_user_args[@]} -gt 0 ]]; then
  for ((i = 0; i < ${#filtered_user_args[@]}; i++)); do
  arg="${filtered_user_args[$i]}"
  case "${arg}" in
    --blame-hang-timeout|--blame-hang-timeout=*)
      has_custom_timeout=true
      if [[ "${arg}" == --blame-hang-timeout ]]; then
        if (( i + 1 < ${#filtered_user_args[@]} )); then
          blame_timeout_literal="${filtered_user_args[$((i + 1))]}"
        fi
      else
        blame_timeout_literal="${arg#--blame-hang-timeout=}"
      fi
      ;;
    --blame-hang-dump-type)
      has_custom_dump_type=true
      if (( i + 1 < ${#filtered_user_args[@]} )); then
        custom_dump_type_value="${filtered_user_args[$((i + 1))]}"
      fi
      ;;
    --blame-hang-dump-type=*)
      has_custom_dump_type=true
      custom_dump_type_value="${arg#--blame-hang-dump-type=}"
      ;;
    --filter)
      if (( i + 1 < ${#filtered_user_args[@]} )); then
        test_filter_summary="${filtered_user_args[$((i + 1))]}"
      fi
      ;;
    --filter=*)
      test_filter_summary="${arg#--filter=}"
      ;;
  esac
  done
fi

if [[ -n "${custom_dump_type_value}" ]]; then
  lc_value="$(echo "${custom_dump_type_value}" | tr 'A-Z' 'a-z')"
  if [[ "${lc_value}" == "none" ]]; then
    collect_hang_dumps=false
  fi
fi

blame_timeout_seconds=$(timespan_to_seconds "${blame_timeout_literal}")
if [[ -z "${blame_timeout_seconds}" || ${blame_timeout_seconds} -le 0 ]]; then
  blame_timeout_seconds=15
fi
blame_timeout_cli="${blame_timeout_seconds}s"

if [[ -z "${test_filter_summary}" ]]; then
  test_filter_summary="(none)"
fi
diagnostics_run_descriptor="mode=${test_mode:-default}; filter=${test_filter_summary}"

tmp_before="$(mktemp)"
tmp_after="$(mktemp)"
runsettings_file="$(mktemp).runsettings"
cleanup() {
  rm -f "${tmp_before}" "${tmp_after}" "${runsettings_file}"
}
trap cleanup EXIT
find "${REPO_ROOT}" -path '*/TestResults/*' -type f -name '*_hangdump.*' >"${tmp_before}" 2>/dev/null || true

cmd=(
  dotnet test
  --verbosity diagnostic
  --logger "console;verbosity=detailed"
  --blame-hang
)
cmd_has_runsettings=false

if [[ "${has_custom_timeout}" == "false" ]]; then
  cmd+=(--blame-hang-timeout "${blame_timeout_cli}")
fi

if [[ "${has_custom_dump_type}" == "false" ]]; then
  cmd+=(--blame-hang-dump-type "${hang_dump_type}")
fi


build_duration=0
if [[ -n "${target_path}" ]]; then
  echo "Building ${target_path}..."
  {
    echo "==== Build output ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="
  } >>"${log_file}"
  build_start=$SECONDS
  set +e
  dotnet build "${target_path}" --nologo >>"${log_file}" 2>&1
  build_exit=$?
  set -e
  build_duration=$((SECONDS - build_start))
  if [[ ${build_exit} -ne 0 ]]; then
    echo "Build failed after $(format_duration "${build_duration}"). See ${log_file}."
    exit "${build_exit}"
  fi
  echo "Build completed in $(format_duration "${build_duration}")."
  built_project=true
elif [[ -n "${test_mode}" && "${test_mode}" != "all" ]]; then
  echo "Building test projects for ${test_mode} mode..."
  {
    echo "==== Build output ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="
  } >>"${log_file}"
  build_start=$SECONDS
  set +e
  build_success=true
  for project in "${test_projects[@]}"; do
    echo "Building ${project}..." >>"${log_file}"
    if ! dotnet build "${project}" --nologo >>"${log_file}" 2>&1; then
      build_success=false
    fi
  done
  set -e
  build_duration=$((SECONDS - build_start))
  if [[ "${build_success}" == "false" ]]; then
    echo "Build failed after $(format_duration "${build_duration}"). See ${log_file}."
    exit 1
  fi
  echo "Build completed in $(format_duration "${build_duration}")."
  built_project=true
else
  echo "No build target detected; skipping build step."
fi

estimated_tests=0
if [[ -z "${DELTA_TEST_SESSION_TIMEOUT_MS:-}" ]]; then
  estimated_tests=$(estimate_test_count)
fi

no_build_flag=false
if [[ ${#filtered_user_args[@]} -gt 0 ]]; then
  for arg in "${filtered_user_args[@]}"; do
  if [[ "${arg}" == "--no-build" ]]; then
    no_build_flag=true
    break
  fi
done
fi
if [[ "${no_build_flag}" == "false" ]]; then
  cmd+=(--no-build)
fi

# Add test targets based on mode
if [[ -n "${test_mode}" && "${test_mode}" != "all" ]]; then
  # For mode-specific testing, we'll run each project separately to avoid MSBuild conflicts
  test_projects_to_run=("${test_projects[@]}")
elif [[ -n "${target_path}" ]]; then
  test_projects_to_run=("${target_path}")
else
  test_projects_to_run=()
fi

# Add filtered user args (excluding mode arguments)
if [[ ${#filtered_user_args[@]} -gt 0 ]]; then
  cmd+=("${filtered_user_args[@]}")
fi

echo "Running tests (dotnet test --no-build)..."
{
  echo "==== Test output ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="
} >>"${log_file}"

session_timeout_ms="${DELTA_TEST_SESSION_TIMEOUT_MS:-}"
if [[ -z "${session_timeout_ms}" ]]; then
  session_timeout_multiplier=${DELTA_TEST_SESSION_TIMEOUT_MULTIPLIER:-2}
  if ! [[ "${session_timeout_multiplier}" =~ ^[0-9]+$ && ${session_timeout_multiplier} -gt 0 ]]; then
    session_timeout_multiplier=1
  fi

  per_test_seconds=$((blame_timeout_seconds + 5))
  if (( per_test_seconds < 5 )); then
    per_test_seconds=5
  fi

  tests_for_timeout=${estimated_tests}
  if (( tests_for_timeout <= 0 )); then
    tests_for_timeout=1
  elif (( tests_for_timeout > 5 )); then
    tests_for_timeout=5
  fi

  session_timeout_seconds=$((per_test_seconds * session_timeout_multiplier * tests_for_timeout))

  session_timeout_min=${DELTA_TEST_SESSION_TIMEOUT_MIN_SECONDS:-30}
  session_timeout_cap=${DELTA_TEST_SESSION_TIMEOUT_CAP_SECONDS:-30}

  if (( session_timeout_seconds < session_timeout_min )); then
    session_timeout_seconds=${session_timeout_min}
  fi
  if (( session_timeout_cap > 0 && session_timeout_seconds > session_timeout_cap )); then
    session_timeout_seconds=${session_timeout_cap}
  fi

  session_timeout_ms=$((session_timeout_seconds * 1000))
fi

if [[ -n "${session_timeout_ms}" && "${session_timeout_ms}" =~ ^[0-9]+$ && ${session_timeout_ms} -gt 0 ]]; then
  cat >"${runsettings_file}" <<EOF
<RunSettings>
  <RunConfiguration>
    <TestSessionTimeout>${session_timeout_ms}</TestSessionTimeout>
  </RunConfiguration>
</RunSettings>
EOF
  cmd+=(--settings "${runsettings_file}")
  cmd_has_runsettings=true
  echo "Session timeout: $((session_timeout_ms / 1000))s"
fi

set +e
exit_code=0
if [[ ${#test_projects_to_run[@]} -gt 0 ]]; then
  # Run each test project separately to avoid MSBuild "only one project" errors
  for project in "${test_projects_to_run[@]}"; do
    echo "Running tests for ${project}..."
    # Set DOTNET_TESTING environment variable to ensure proper test circuit breaker limits
    run_tests_for_target "${project}"
    project_exit_code=$?
    if [[ ${project_exit_code} -ne 0 ]]; then
      exit_code=${project_exit_code}
      diagnostics_failed_target="${project}"
      echo "Tests failed for ${project} with exit code ${exit_code}"
      break  # Stop on first failure
    fi
  done
else
  # No specific projects, run the original command
  run_tests_for_target
  run_status=$?
  if [[ ${run_status} -ne 0 ]]; then
    exit_code=${run_status}
    diagnostics_failed_target=""
  fi
fi
set -e

find "${REPO_ROOT}" -path '*/TestResults/*' -type f -name '*_hangdump.*' >"${tmp_after}" 2>/dev/null || true
new_dump_paths=()
if [[ "${collect_hang_dumps}" == "true" ]]; then
  new_dump_paths=()
  if [[ "${DELTA_TEST_ANALYZE_ALL_HANG_DUMPS:-}" == "1" ]]; then
    while IFS= read -r candidate; do
      [[ -z "${candidate}" ]] && continue
      new_dump_paths+=("${candidate}")
    done <"${tmp_after}"
  else
    while IFS= read -r candidate; do
      [[ -z "${candidate}" ]] && continue
      if ! grep -Fxq "${candidate}" "${tmp_before}"; then
        new_dump_paths+=("${candidate}")
      fi
    done <"${tmp_after}"
  fi

  if [[ ${#new_dump_paths[@]} -gt 0 ]]; then
    {
      echo ""
      echo "==== Hang dump summaries ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="
    } >>"${log_file}"

    if command -v dotnet-dump >/dev/null 2>&1; then
      for dump_path in "${new_dump_paths[@]}"; do
        {
          echo ""
          echo "---- ${dump_path} ----"
        } >>"${log_file}"

        dump_output="$(mktemp)"
        if printf 'clrstack -all\nclrthreads\nthreads\nquit\n' | dotnet-dump analyze "${dump_path}" >"${dump_output}" 2>&1; then
          cat "${dump_output}" >>"${log_file}"

          heatmap=$(awk '/^[[:xdigit:]]{16}[[:space:]]+[[:xdigit:]]{16}[[:space:]]+/ { line=$0; sub(/^[[:xdigit:]]{16}[[:space:]]+[[:xdigit:]]{16}[[:space:]]+/, "", line); if (match(line, /\[InlinedCallFrame:/)) next; print line }' "${dump_output}" \
            | LC_ALL=C sort \
            | uniq -c \
            | LC_ALL=C sort -nr \
            | head -n 30)

          if [[ -n "${heatmap}" ]]; then
            {
              echo ""
              echo "Top stack frames (count desc, max 30):"
              echo "${heatmap}"
            } >>"${log_file}"
            top_frame=$(echo "${heatmap}" | head -n1)
            if [[ -n "${top_frame}" ]]; then
              diagnostics_stack_highlights+=("${top_frame}")
            fi
          fi

          threadpool_count=$(grep -o 'Threadpool Worker' "${dump_output}" | wc -l | tr -d ' ')
          finalizer_count=$(grep -o '(Finalizer)' "${dump_output}" | wc -l | tr -d ' ')
          thread_count=$(grep -m1 'ThreadCount:' "${dump_output}" | awk '{print $2}')
          background_count=$(grep -m1 'BackgroundThread:' "${dump_output}" | awk '{print $2}')
          dead_count=$(grep -m1 'DeadThread:' "${dump_output}" | awk '{print $2}')

          {
            echo "Thread summary: total=${thread_count:-?} background=${background_count:-?} dead=${dead_count:-?} threadpool=${threadpool_count} finalizer=${finalizer_count}"
          } >>"${log_file}"
        else
          cat "${dump_output}" >>"${log_file}"
          echo "(failed to analyze ${dump_path}; leaving dump in place)" >>"${log_file}"
        fi
        rm -f "${dump_output}"
      done
    else
      {
        echo "dotnet-dump not found on PATH; hang dumps preserved for manual analysis:"
        for dump_path in "${new_dump_paths[@]}"; do
          echo "  ${dump_path}"
        done
      } >>"${log_file}"
    fi
  fi
fi

status_line=$(awk '/^Test Run / { line=$0 } END { if (length(line)) print line }' "${log_file}" || true)
summary_data=$(awk '
  /^Total tests:/ { total=$3 }
  /^[[:space:]]+Passed:/ { passed=$2 }
  /^[[:space:]]+Failed:/ { failed=$2 }
  /^[[:space:]]+Skipped:/ { skipped=$2 }
  /^[[:space:]]+Total time:/ {
    line=$0
    sub(/^[[:space:]]*Total time:[[:space:]]*/, "", line)
    time=line
  }
  END {
    if (length(total)) {
      if (!length(passed)) passed=0
      if (!length(failed)) failed=0
      if (!length(skipped)) skipped=0
      if (!length(time)) time="N/A"
      printf "%s|%s|%s|%s|%s", total, passed, failed, skipped, time
    }
  }
' "${log_file}" || true)

summary_total=""
summary_passed=""
summary_failed=""
summary_skipped=""
summary_cli_time=""

if [[ -n "${summary_data}" ]]; then
  IFS='|' read -r summary_total summary_passed summary_failed summary_skipped summary_cli_time <<<"${summary_data}"
fi

summary_total=$(numeric_or_zero "${summary_total:-0}")
summary_passed=$(numeric_or_zero "${summary_passed:-0}")
summary_failed=$(numeric_or_zero "${summary_failed:-0}")
summary_skipped=$(numeric_or_zero "${summary_skipped:-0}")
summary_cli_time=${summary_cli_time:-N/A}

forced_finish=false
forced_finish_reasons=()

status_lower="$(printf '%s' "${status_line}" | tr '[:upper:]' '[:lower:]')"
if [[ -z "${status_line}" ]]; then
  forced_finish=true
  forced_finish_reasons+=("missing Test Run status")
elif [[ "${status_lower}" == *"aborted"* ]]; then
  forced_finish=true
  forced_finish_reasons+=("test run aborted")
fi

if grep -q "Aborting test run" "${log_file}" 2>/dev/null; then
  forced_finish=true
  forced_finish_reasons+=("session timeout")
fi

if [[ ${#new_dump_paths[@]} -gt 0 ]]; then
  forced_finish=true
  forced_finish_reasons+=("hang dump captured")
fi

if [[ ${#forced_finish_reasons[@]} -gt 0 ]]; then
  diagnostics_forced_reason=$(IFS='; '; echo "${forced_finish_reasons[*]}")
fi

if [[ "${diagnostics_enabled}" != "true" && "${diagnostics_auto_on_failure}" == "true" && ${exit_code} -ne 0 && "${forced_finish}" == "true" ]]; then
  rerun_target="${diagnostics_failed_target}"
  if [[ -z "${rerun_target}" && -n "${target_path}" && ( -z "${test_mode}" || "${test_mode}" == "all" ) ]]; then
    rerun_target="${target_path}"
  fi
  if [[ -z "${rerun_target}" && ${#test_projects[@]} -gt 0 ]]; then
    rerun_target="${test_projects[0]}"
  fi
  echo "Test session ended early (${diagnostics_forced_reason:-unknown}); rerunning once with diagnostics (target=${rerun_target:-full command})..."
  {
    echo ""
    echo "==== Auto diagnostics rerun ($(date -u '+%Y-%m-%dT%H:%M:%SZ')) ===="
  } >>"${log_file}"
  diagnostics_auto_triggered=true
  activate_diagnostics_context
  override_session_timeout_runsettings "${diagnostics_rerun_timeout_seconds}"
  if [[ "${cmd_has_runsettings}" == "true" && -n "${diagnostics_rerun_timeout_seconds}" ]]; then
    {
      echo "Auto rerun session timeout forced to ${diagnostics_rerun_timeout_seconds}s"
    } >>"${log_file}"
    echo "Auto rerun session timeout forced to ${diagnostics_rerun_timeout_seconds}s"
  fi
  if ! run_tests_for_target "${rerun_target}"; then
    diagnostics_auto_status=$?
    echo "Automatic diagnostics rerun exited with code ${diagnostics_auto_status}" | tee -a "${log_file}"
  fi
fi

append_diagnostics_sections

pass_pct=$(awk -v p="${summary_passed}" -v t="${summary_total}" 'BEGIN {
  if (t > 0) {
    printf "%.1f%%", ((p + 0) * 100.0) / t;
  } else {
    printf "0%%";
  }
}')
fail_pct=$(awk -v f="${summary_failed}" -v t="${summary_total}" 'BEGIN {
  if (t > 0) {
    printf "%.1f%%", ((f + 0) * 100.0) / t;
  } else {
    printf "0%%";
  }
}')

wall_seconds=${SECONDS}
wall_time_formatted=$(awk -v s="${wall_seconds}" 'BEGIN {
  h = int(s / 3600)
  m = int((s % 3600) / 60)
  sec = s % 60
  printf "%02d:%02d:%02d", h, m, sec
}')
build_time_formatted=$(format_duration "${build_duration}")

cli_time_formatted="${summary_cli_time}"
cli_seconds=$(awk -v raw="${summary_cli_time}" '
  BEGIN {
    if (raw == "" || raw == "N/A") { print -1; exit }
    n = split(raw, parts, " ")
    if (n == 0) { print -1; exit }
    val = parts[1] + 0
    unit = tolower(parts[2])
    factor = 1
    if (unit ~ /^microsecond/) {
      factor = 0.000001
    } else if (unit ~ /^millisecond/) {
      factor = 0.001
    } else if (unit ~ /^minute/) {
      factor = 60
    } else if (unit ~ /^hour/) {
      factor = 3600
    }
    printf "%.0f", val * factor
  }
')

if [[ "${cli_seconds}" =~ ^-?[0-9]+$ && "${cli_seconds}" -ge 0 ]]; then
  cli_time_formatted=$(awk -v s="${cli_seconds}" 'BEGIN {
    h = int(s / 3600)
    m = int((s % 3600) / 60)
    sec = s % 60
    printf "%02d:%02d:%02d", h, m, sec
  }')
fi

echo "Log file: ${log_file}"
printf "| %-7s | %-15s | %-15s | %-8s | %-12s | %-12s | %-12s |\n" "total" "passed (pct)" "failed (pct)" "skipped" "build time" "CLI time" "wall time"
printf "| %-7s | %-15s | %-15s | %-8s | %-12s | %-12s | %-12s |\n" \
  "${summary_total}" \
  "${summary_passed} (${pass_pct})" \
  "${summary_failed} (${fail_pct})" \
  "${summary_skipped}" \
  "${build_time_formatted}" \
  "${cli_time_formatted}" \
  "${wall_time_formatted}"

if [[ -n "${status_line}" ]]; then
  echo "${status_line}"
else
  echo "hang (no final '\''Test Run'\'' status line; inspect log)"
fi

log_line_count=$(wc -l <"${log_file}" | awk '{print $1}')
echo "Log lines: ${log_line_count}"

sections=()

build_line=$(awk '/==== Build output/ { print NR; exit }' "${log_file}")
if [[ -n "${build_line}" ]]; then
  sections+=("build_output@L${build_line}")
fi

test_line=$(awk '/==== Test output/ { print NR; exit }' "${log_file}")
if [[ -n "${test_line}" ]]; then
  sections+=("test_output@L${test_line}")
fi

table_line=$(awk '/^\| total/ { print NR; exit }' "${log_file}")
if [[ -n "${table_line}" ]]; then
  sections+=("table@L${table_line}")
fi

hang_line=$(awk '/==== Hang dump summaries/ { print NR; exit }' "${log_file}")
if [[ -n "${hang_line}" ]]; then
  sections+=("hang_summary@L${hang_line}")
fi

dump_index=1
dump_entries=$(awk '/^---- / { printf "%d:%s\n", NR, $0 }' "${log_file}")
if [[ -n "${dump_entries}" ]]; then
  while IFS= read -r dump_entry; do
    dump_line=${dump_entry%%:*}
    sections+=("dump${dump_index}@L${dump_line}")
    heat_line=$(awk -v start="${dump_line}" 'NR>start && /^Top stack frames/ { print NR; exit }' "${log_file}")
    if [[ -n "${heat_line}" ]]; then
      sections+=("dump${dump_index}_heatmap@L${heat_line}")
    fi
    dump_index=$((dump_index + 1))
  done <<< "${dump_entries}"
fi

if [[ ${#diagnostics_section_refs[@]} -gt 0 ]]; then
  for diag_ref in "${diagnostics_section_refs[@]}"; do
    sections+=("${diag_ref}")
  done
fi

if (( ${#sections[@]} > 0 )); then
  sections_line=$(IFS=', '; echo "${sections[*]}")
  echo "Sections: ${sections_line}"
fi

exit "${exit_code}"
