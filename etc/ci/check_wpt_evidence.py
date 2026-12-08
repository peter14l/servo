#!/usr/bin/env python3

# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

"""Fail a GitHub Actions run when required WPT evidence artifacts are missing.

This is a gate, not a reporter. It inspects only the artifacts produced by the
current workflow run. It never runs tests and never edits expectations.
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import urllib.parse
import urllib.request

API_ROOT = "https://api.github.com"

# A pull request only runs the Linux smoke. Push / merge queue / manual runs of
# `full` also run Windows WPT, so their evidence must include Windows too.
PULL_REQUEST_ARTIFACTS = ["wpt-full-logs-linux", "wpt-live-report-linux"]
FULL_RUN_ARTIFACTS = PULL_REQUEST_ARTIFACTS + [
    "wpt-full-logs-windows",
    "wpt-live-report-windows",
]


def _get(url: str, token: str) -> dict:
    request = urllib.request.Request(
        url,
        headers={
            "Accept": "application/vnd.github+json",
            "Authorization": f"Bearer {token}",
            "X-GitHub-Api-Version": "2022-11-28",
            "User-Agent": "servo-wpt-evidence-gate",
        },
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def list_artifacts(repo: str, run_id: str, token: str) -> set[str]:
    names: set[str] = set()
    page = 1
    while True:
        query = urllib.parse.urlencode({"per_page": 100, "page": page})
        payload = _get(
            f"{API_ROOT}/repos/{repo}/actions/runs/{run_id}/artifacts?{query}",
            token,
        )
        artifacts = payload.get("artifacts", [])
        names.update(artifact["name"] for artifact in artifacts if not artifact.get("expired"))
        if len(artifacts) < 100:
            break
        page += 1
    return names


def required_artifacts(event: str) -> list[str]:
    if event == "pull_request":
        return PULL_REQUEST_ARTIFACTS
    return FULL_RUN_ARTIFACTS


def main() -> int:
    parser = argparse.ArgumentParser(description="Require WPT evidence artifacts for a run")
    parser.add_argument("--repo", required=True, help="owner/name")
    parser.add_argument("--run-id", required=True)
    parser.add_argument("--event", required=True)
    parser.add_argument(
        "--token",
        default=os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN"),
    )
    parser.add_argument(
        "--dry-run-json",
        help="Read an artifacts payload from a file instead of calling the API",
    )
    args = parser.parse_args()

    if args.dry_run_json:
        with open(args.dry_run_json, encoding="utf-8") as handle:
            payload = json.load(handle)
        names = {artifact["name"] for artifact in payload.get("artifacts", []) if not artifact.get("expired")}
    else:
        if not args.token:
            print("error: GH_TOKEN or GITHUB_TOKEN is required", file=sys.stderr)
            return 2
        names = list_artifacts(args.repo, args.run_id, args.token)

    required = required_artifacts(args.event)
    missing = [name for name in required if name not in names]

    print(f"Event: {args.event}")
    print(f"Run: {args.repo}#{args.run_id}")
    print("Artifacts:")
    for name in sorted(names):
        print(f"  - {name}")

    if missing:
        print("\nMISSING required WPT evidence:", file=sys.stderr)
        for name in missing:
            print(f"  - {name}", file=sys.stderr)
        return 1

    print("\nAll required WPT evidence artifacts are present.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
