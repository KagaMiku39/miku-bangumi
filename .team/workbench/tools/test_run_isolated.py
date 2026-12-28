import unittest
from unittest.mock import patch
from pathlib import Path
import tempfile

import run_isolated as runner


class AcceptanceTests(unittest.TestCase):
    def test_markers_are_suite_specific(self):
        for suite, text in [
            ("Desktop", "Desktop tests passed 1315"),
            ("Feed", "All 45 tests passed."),
            ("Recycling", "Recycling path validation passed: 17. No shell operations."),
        ]:
            with self.subTest(suite=suite):
                self.assertEqual("PASS", runner.classify(suite, 0, text + "\n")[0])
                self.assertEqual("FAIL", runner.classify(suite, 1, text)[0])
                self.assertEqual("FAIL", runner.classify(suite, 0, "ok local case")[0])
        self.assertEqual("FAIL", runner.classify("Feed", 0, "Desktop tests passed 1")[0])

    def test_skip_is_not_full_coverage(self):
        output = ("No symlink creation privilege, symlink test skipped\n"
                  "Recycling path validation passed: 12. No shell operations.")
        self.assertEqual(("INCOMPLETE", 12), runner.classify("Recycling", 0, output))

    @patch.dict("os.environ", MIKU_LIVE_CALENDAR="1", MIKU_SAMPLE="private")
    @patch("run_isolated.subprocess.run")
    def test_no_live_inputs(self, run):
        run.return_value.returncode = 0
        with tempfile.TemporaryDirectory() as folder:
            result = runner.run_suite("Desktop", Path(folder))
            env = run.call_args.kwargs["env"]
            self.assertFalse(any(k.upper().startswith("MIKU_") for k in env))
            self.assertEqual(str(Path(folder) / "Desktop"), env["TEMP"])
            self.assertEqual("FAIL", result["status"])
