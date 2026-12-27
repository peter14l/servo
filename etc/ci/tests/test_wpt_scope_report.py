# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import wpt_scope_report


INCLUDE_INI = """\
skip: true
[css]
  skip: false
  [skipped]
    skip: true
"""


class ScopeReportTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.root = Path(self.tmp.name)
        self.include = self.root / "include.ini"
        self.include.write_text(INCLUDE_INI, encoding="utf-8")
        self.logs = self.root / "raw"
        self.logs.mkdir()
        records = [
            {
                "action": "suite_start",
                "tests": {
                    ":/": [
                        "/css/a.html",
                        "/css/skipped/b.html",
                        "/css/d.html",
                        "/html/c.html",
                    ]
                },
            },
            {"action": "test_start", "test": "/css/a.html"},
            {"action": "test_end", "test": "/css/a.html", "status": "OK"},
            {"action": "test_start", "test": "/html/c.html"},
            {"action": "test_end", "test": "/html/c.html", "status": "SKIP"},
            {
                "action": "log",
                "level": "DEBUG",
                "message": "Test left in the queue: '':'/css/skipped/b.html'",
            },
            {
                "action": "log",
                "level": "DEBUG",
                "message": "Test left in the queue: '':'/css/skipped/b.html'",
            },
            {
                "action": "log",
                "level": "DEBUG",
                "message": "Test left in the queue: '':'/css/d.html'",
            },
            {
                "action": "log",
                "level": "CRITICAL",
                "message": "Tests left in the queue: '':/css/skipped/b.html' and 1 others",
            },
        ]
        lines = [json.dumps(record) for record in records]
        lines.insert(3, "{not valid json")
        (self.logs / "1.log").write_text("\n".join(lines) + "\n", encoding="utf-8")

    def tearDown(self):
        self.tmp.cleanup()

    def test_counts_and_inclusion(self):
        manifest = wpt_scope_report.parse_include_ini(self.include)
        per_chunk = wpt_scope_report.analyze(self.logs, manifest)
        summary = wpt_scope_report.summarize(per_chunk)

        self.assertEqual(summary["declared"], 4)
        self.assertEqual(summary["included"], 2)
        self.assertEqual(summary["excluded"], 2)
        self.assertEqual(summary["started"], 2)
        self.assertEqual(summary["ended"], 2)
        # Duplicate per-test drop lines count once.
        self.assertEqual(summary["left_in_queue"], 2)
        self.assertEqual(summary["queue_drop_events"], 1)
        self.assertEqual(summary["not_dispatched"], 0)
        self.assertEqual(summary["statuses"]["OK"], 1)
        self.assertEqual(summary["statuses"]["SKIP"], 1)

    def test_markdown_contains_table_and_summary(self):
        manifest = wpt_scope_report.parse_include_ini(self.include)
        per_chunk = wpt_scope_report.analyze(self.logs, manifest)
        summary = wpt_scope_report.summarize(per_chunk)
        markdown = wpt_scope_report.to_markdown(per_chunk, summary, None)
        self.assertIn("**Declared by the harness:** 4", markdown)
        self.assertIn("**Excluded by `include.ini`:** 2", markdown)
        self.assertIn("| 1 | 4 | 2 | 2 |", markdown)

    def test_declared_tests_accepts_list_and_objects(self):
        urls = list(wpt_scope_report.iter_declared_tests(["/a.html", {"test": "/b.html"}, {"name": "/c.html"}]))
        self.assertEqual(urls, ["/a.html", "/b.html", "/c.html"])

    def test_dropped_url_extracts_url(self):
        message = "Test left in the queue: '':'/css/a.html'"
        self.assertEqual(wpt_scope_report.dropped_url(message), "/css/a.html")
        self.assertEqual(wpt_scope_report.dropped_url("not a drop"), "")

    def test_inheritance_from_skipped_ancestor(self):
        manifest = wpt_scope_report.parse_include_ini(self.include)
        self.assertTrue(wpt_scope_report.included(manifest, "/css/a.html"))
        self.assertFalse(wpt_scope_report.included(manifest, "/css/skipped/b.html"))
        self.assertFalse(wpt_scope_report.included(manifest, "/html/c.html"))


if __name__ == "__main__":
    unittest.main()
