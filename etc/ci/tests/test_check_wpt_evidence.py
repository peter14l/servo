# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

import io
import json
import sys
import tempfile
import unittest
import unittest.mock
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import check_wpt_evidence


def artifact(name, expired=False):
    return {"name": name, "expired": expired}


class CheckWptEvidenceTests(unittest.TestCase):
    def run_gate(self, event, artifacts):
        with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as handle:
            json.dump({"artifacts": artifacts}, handle)
            path = handle.name
        argv = [
            "check_wpt_evidence.py",
            "--repo",
            "owner/repo",
            "--run-id",
            "1",
            "--event",
            event,
            "--dry-run-json",
            path,
        ]
        with unittest.mock.patch.object(sys, "argv", argv):
            with redirect_stdout(io.StringIO()), redirect_stderr(io.StringIO()):
                return check_wpt_evidence.main()

    def test_complete_pull_request_payload_passes(self):
        code = self.run_gate(
            "pull_request",
            [artifact("wpt-full-logs-linux"), artifact("wpt-live-report-linux")],
        )
        self.assertEqual(code, 0)

    def test_push_without_windows_fails(self):
        code = self.run_gate(
            "push",
            [artifact("wpt-full-logs-linux"), artifact("wpt-live-report-linux")],
        )
        self.assertEqual(code, 1)

    def test_expired_windows_artifact_does_not_count(self):
        code = self.run_gate(
            "push",
            [
                artifact("wpt-full-logs-linux"),
                artifact("wpt-live-report-linux"),
                artifact("wpt-full-logs-windows", expired=True),
                artifact("wpt-live-report-windows"),
            ],
        )
        self.assertEqual(code, 1)

    def test_complete_push_payload_passes(self):
        code = self.run_gate(
            "push",
            [
                artifact("wpt-full-logs-linux"),
                artifact("wpt-live-report-linux"),
                artifact("wpt-full-logs-windows"),
                artifact("wpt-live-report-windows"),
            ],
        )
        self.assertEqual(code, 0)


if __name__ == "__main__":
    unittest.main()
