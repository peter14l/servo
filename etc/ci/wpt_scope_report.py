#!/usr/bin/env python3

# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

"""Measure declared vs executed WPT tests and apply `include.ini` filtering.

This mirrors `wptrunner.manifestinclude.IncludeManifest` inheritance without
importing wptrunner (the report job does not install the WPT Python deps).

It answers four questions:

1. How many declared tests are excluded by `include.ini`?
2. How many declared-and-included tests actually started?
3. How many started tests produced a terminal result?
4. Which top-level suites dominate the declared/executed gap?

The report is diagnostic only. It never edits expectations or `include.ini`.
"""

from __future__ import annotations

import argparse
import json
import sys
from collections import Counter
from pathlib import Path
from typing import Any, Dict


class IncludeNode:
    def __init__(self, name: str, parent: "IncludeNode | None", skip: str | None = None):
        self.name = name
        self.parent = parent
        self.skip = skip
        self.indent = -1
        self.children: dict[str, IncludeNode] = {}

    def add_child(self, name: str, indent: int) -> "IncludeNode":
        child = IncludeNode(name, self)
        child.indent = indent
        self.children[name] = child
        return child


def parse_include_ini(path: Path) -> IncludeNode:
    root = IncludeNode("", None, skip="true")
    stack = [root]
    for raw in path.read_text(encoding="utf-8").splitlines():
        line = raw.rstrip()
        stripped = line.strip()
        if not stripped or stripped.startswith("#"):
            continue
        indent = len(line) - len(line.lstrip())
        if stripped.startswith("[") and stripped.endswith("]"):
            name = stripped[1:-1].strip()
            while len(stack) > 1 and stack[-1].indent >= indent:
                stack.pop()
            stack.append(stack[-1].add_child(name, indent))
        elif stripped.startswith("skip:"):
            stack[-1].skip = stripped.split(":", 1)[1].strip().lower()
    return root


def included(node: IncludeNode, url: str) -> bool:
    path = url.split("?", 1)[0].split("#", 1)[0]
    parts = [part for part in path.split("/") if part]
    current = node
    for part in parts:
        if part in current.children:
            current = current.children[part]
        else:
            break
    cursor: IncludeNode | None = current
    while cursor is not None:
        if cursor.skip is not None:
            return cursor.skip != "true"
        cursor = cursor.parent
    return True


def normalize_test(value) -> str:
    if isinstance(value, dict):
        return str(value.get("test") or value.get("name") or value.get("url") or "")
    return str(value)


def iter_declared_tests(value):
    """Yield test URLs from `suite_start.tests`.

    The structure varies by wptrunner version: a list of strings, a list of
    objects, or (observed in Servo's logs) a dict mapping a group name
    (`":/"`) to a list of test URLs. Normalize all of them.
    """
    if isinstance(value, dict):
        for item in value.values():
            yield from iter_declared_tests(item)
    elif isinstance(value, (list, tuple)):
        for item in value:
            url = normalize_test(item)
            if url:
                yield url
    else:
        url = normalize_test(value)
        if url:
            yield url


def suite_of(url: str) -> str:
    return url.lstrip("/").split("/", 1)[0] or "root"


def dropped_url(message: str) -> str:
    """Extract the test URL from a `Test left in the queue: '<suite>':'<url>'` log."""
    _, separator, rest = message.rpartition("':'")
    if not separator:
        return ""
    return rest[:-1] if rest.endswith("'") else rest


def _empty_entry() -> dict:
    return {
        "declared_urls": set(),
        "included_urls": set(),
        "started_urls": set(),
        "ended_urls": set(),
        "dropped_urls": set(),
        "statuses": Counter(),
        "queue_drop_events": 0,
    }


def analyze(log_dir: Path, manifest: IncludeNode) -> dict[str, dict]:
    per_chunk: dict[str, dict] = {}
    for path in sorted(log_dir.glob("*.log")):
        chunk = path.stem
        entry = per_chunk.setdefault(chunk, _empty_entry())
        with path.open(encoding="utf-8", errors="ignore") as handle:
            for line in handle:
                try:
                    record = json.loads(line)
                except json.JSONDecodeError:
                    # Malformed lines (e.g. a truncated final record) are ignored.
                    continue
                if not isinstance(record, dict):
                    continue
                action = record.get("action")
                if action == "suite_start":
                    for url in iter_declared_tests(record.get("tests")):
                        entry["declared_urls"].add(url)
                        if included(manifest, url):
                            entry["included_urls"].add(url)
                elif action == "test_start":
                    url = normalize_test(record.get("test") or "")
                    if url:
                        entry["started_urls"].add(url)
                elif action == "test_end":
                    url = normalize_test(record.get("test") or "")
                    if url:
                        entry["ended_urls"].add(url)
                    entry["statuses"][record.get("status", "UNKNOWN")] += 1
                elif action == "log":
                    message = record.get("message") or ""
                    if message.startswith("Tests left in the queue:"):
                        # One aggregate line per runner manager that gives up.
                        entry["queue_drop_events"] += 1
                    elif message.startswith("Test left in the queue:"):
                        # Per-test line; the distinct union is the real drop set.
                        url = dropped_url(message)
                        if url:
                            entry["dropped_urls"].add(url)
    return per_chunk


def _suites(urls) -> Counter:
    return Counter(suite_of(url) for url in urls)


def summarize(per_chunk: dict[str, dict]) -> dict:
    summary = {
        "chunks": len(per_chunk),
        "declared": 0,
        "included": 0,
        "excluded": 0,
        "included_started": 0,
        "started": 0,
        "ended": 0,
        "left_in_queue": 0,
        "queue_drop_events": 0,
        "statuses": Counter(),
        "declared_suites": Counter(),
        "excluded_suites": Counter(),
        "started_suites": Counter(),
    }
    for entry in per_chunk.values():
        declared = entry["declared_urls"]
        included_urls = entry["included_urls"]
        started = entry["started_urls"]
        ended = entry["ended_urls"]
        summary["declared"] += len(declared)
        summary["included"] += len(included_urls)
        summary["excluded"] += len(declared - included_urls)
        summary["included_started"] += len(included_urls & started)
        summary["started"] += len(started)
        summary["ended"] += len(ended)
        # Chunks are disjoint, so per-chunk distinct sets can be summed.
        summary["left_in_queue"] += len(entry["dropped_urls"])
        summary["queue_drop_events"] += entry["queue_drop_events"]
        summary["statuses"].update(entry["statuses"])
        summary["declared_suites"].update(_suites(declared))
        summary["excluded_suites"].update(_suites(declared - included_urls))
        summary["started_suites"].update(_suites(started))
    summary["not_dispatched"] = max(0, summary["declared"] - summary["started"] - summary["left_in_queue"])
    return summary


def to_markdown(per_chunk: dict, summary: dict, meta_dir: Path | None) -> str:
    lines = [
        "# WPT Scope Report",
        "",
        "This report compares the tests declared by each WPT chunk with the tests",
        "that actually started and finished, and applies `tests/wpt/include.ini`.",
        "It is diagnostic only; it does not change expectations or test scope.",
        "",
        "## Summary",
        "",
        f"- **Chunks:** {summary['chunks']}",
        f"- **Declared by the harness:** {summary['declared']:,}",
        f"- **Included by `include.ini`:** {summary['included']:,}",
        f"- **Excluded by `include.ini`:** {summary['excluded']:,}",
        f"- **Included tests that started:** {summary['included_started']:,}",
        f"- **Started:** {summary['started']:,}",
        f"- **Produced a terminal `test_end`:** {summary['ended']:,}",
        f"- **Left in the runner queue (logged as dropped):** {summary['left_in_queue']:,}",
        f"- **Queue-drop log events:** {summary['queue_drop_events']:,}",
        f"- **Declared but neither started nor dropped:** {summary['not_dispatched']:,}",
    ]
    if meta_dir is not None:
        meta_files = len(list(meta_dir.rglob("*.ini"))) if meta_dir.is_dir() else 0
        lines.append(f"- **Expectation files under `{meta_dir.as_posix()}`:** {meta_files:,}")
    lines.extend(
        [
            "",
            "## Per chunk",
            "",
            "| Chunk | Declared | Included | Excluded | Included+started | Started | Ended | Left in queue | Terminal statuses |",
            "|---|---:|---:|---:|---:|---:|---:|---:|---|",
        ]
    )
    for chunk in sorted(per_chunk, key=lambda value: (len(value), value)):
        entry = per_chunk[chunk]
        declared = entry["declared_urls"]
        included_urls = entry["included_urls"]
        started = entry["started_urls"]
        statuses = ", ".join(f"{k}: {v}" for k, v in entry["statuses"].most_common())
        lines.append(
            f"| {chunk} | {len(declared):,} | {len(included_urls):,} | "
            f"{len(declared - included_urls):,} | {len(included_urls & started):,} | "
            f"{len(started):,} | {len(entry['ended_urls']):,} | "
            f"{len(entry['dropped_urls']):,} | {statuses or '-'} |"
        )

    lines.extend(
        [
            "",
            "## Declared vs executed by top-level suite",
            "",
            "| Suite | Declared | Excluded by include.ini | Started |",
            "|---|---:|---:|---:|",
        ]
    )
    started_suites = summary["started_suites"]
    for suite, declared in summary["declared_suites"].most_common(20):
        excluded = summary["excluded_suites"].get(suite, 0)
        started = started_suites.get(suite, 0)
        if declared:
            lines.append(f"| `{suite}` | {declared:,} | {excluded:,} | {started:,} |")

    lines.extend(
        [
            "",
            "## Terminal statuses",
            "",
            "| Status | Count |",
            "|---|---:|",
        ]
    )
    for status, count in summary["statuses"].most_common():
        lines.append(f"| `{status}` | {count:,} |")
    lines.append("")
    return "\n".join(lines)


def _jsonable_entry(entry: Dict[str, Any]) -> Dict[str, Any]:
    payload: Dict[str, Any] = {}
    for key, value in entry.items():
        if isinstance(value, Counter):
            payload[key] = dict(value)
        elif isinstance(value, set):
            payload[key] = sorted(value)
        else:
            payload[key] = value
    return payload


def main() -> int:
    parser = argparse.ArgumentParser(description="Measure WPT declared vs executed scope")
    parser.add_argument("--logs-dir", required=True)
    parser.add_argument("--include-ini", default="tests/wpt/include.ini")
    parser.add_argument("--meta-dir", help="Optional tests/wpt/meta directory, for context")
    parser.add_argument("--output-markdown")
    parser.add_argument("--output-json")
    args = parser.parse_args()

    logs_dir = Path(args.logs_dir)
    if not logs_dir.exists():
        print(f"error: logs directory not found: {logs_dir}", file=sys.stderr)
        return 2

    manifest = parse_include_ini(Path(args.include_ini))
    per_chunk = analyze(logs_dir, manifest)
    summary = summarize(per_chunk)
    meta_dir = Path(args.meta_dir) if args.meta_dir else None
    markdown = to_markdown(per_chunk, summary, meta_dir)

    if args.output_markdown:
        Path(args.output_markdown).write_text(markdown, encoding="utf-8")
    else:
        print(markdown)

    if args.output_json:
        payload = {
            "include_ini": args.include_ini,
            "meta_dir": args.meta_dir,
            "summary": {key: dict(value) if isinstance(value, Counter) else value for key, value in summary.items()},
            "chunks": {chunk: _jsonable_entry(entry) for chunk, entry in per_chunk.items()},
        }
        Path(args.output_json).write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")

    return 0


if __name__ == "__main__":
    sys.exit(main())
