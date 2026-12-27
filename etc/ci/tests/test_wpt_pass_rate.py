# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import wpt_pass_rate


def report(revision, results):
    return {"run_info": {"revision": revision}, "results": results}


class WptPassRateTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)

    def tearDown(self):
        self.tmp.cleanup()

    def write_reports(self, name, payload):
        path = self.root / name
        path.write_text(json.dumps(payload), encoding="utf-8")
        return path

    def test_concatenated_report_objects_are_all_counted(self):
        # A single --log-wptreport file can contain several JSON objects when
        # the harness restarts the browser for a chunk.
        path = self.root / "1.json"
        first = report(
            "abc",
            [{"test": "/css/a.html", "status": "OK", "subtests": [{"status": "PASS"}]}],
        )
        second = report(
            "abc",
            [
                {
                    "test": "/css/b.html",
                    "status": "OK",
                    "subtests": [{"status": "FAIL"}],
                }
            ],
        )
        path.write_text(json.dumps(first) + "\n" + json.dumps(second) + "\n", encoding="utf-8")

        data = wpt_pass_rate.analyze_wpt_reports(str(self.root), "abc", "1")

        self.assertEqual(data["reports"], 2)
        self.assertEqual(data["revision"], "abc")
        self.assertEqual(data["harness"]["total_results"], 2)
        self.assertEqual(data["assertions"]["total_results"], 2)
        self.assertEqual(data["ok_harness_results_with_failing_assertions"], 1)

    def test_mixed_revisions_are_refused(self):
        self.write_reports("1.json", report("abc", []))
        self.write_reports("2.json", report("def", []))
        with self.assertRaises(ValueError):
            wpt_pass_rate.analyze_wpt_reports(str(self.root))

    def test_expected_revision_mismatch_is_refused(self):
        self.write_reports("1.json", report("abc", []))
        with self.assertRaises(ValueError):
            wpt_pass_rate.analyze_wpt_reports(str(self.root), "def")

    def test_artifact_name_is_reported(self):
        self.write_reports("1.json", report("abc", []))
        data = wpt_pass_rate.analyze_wpt_reports(str(self.root), "abc", "1", "wpt-full-logs-windows")
        markdown = wpt_pass_rate.generate_markdown_report(data)
        self.assertIn("wpt-full-logs-windows", markdown)
        self.assertNotIn("wpt-full-logs-linux", markdown)


if __name__ == "__main__":
    unittest.main()
