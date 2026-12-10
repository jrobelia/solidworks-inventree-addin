import json
from pathlib import Path
import sys
import tempfile
import unittest

PACKAGE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(PACKAGE / "scripts"))

import usage_report


def transcript(session, steps, final=None):
    rows = []
    for number, prompt, cached, completion, timestamp in steps:
        rows.append({"step_id": number, "timestamp": timestamp, "metrics": {
            "prompt_tokens": prompt, "cached_tokens": cached, "completion_tokens": completion}})
    return {"session_id": session, "steps": rows, "final_metrics": final or {}}


class UsageReportTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="afk usage tests ")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def write(self, run, ticket, job, data):
        path = self.root / run / ticket / "jobs" / job / "transcript.json"
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(data), encoding="utf-8")
        return path

    def test_overlapping_resume_exports_count_each_inference_once(self):
        first = [("1", 100, 80, 10, "2026-01-01T00:00:01Z"),
                 ("2", 200, 150, 20, "2026-01-01T00:00:02Z")]
        self.write("afk-test", "50", "implement-r1-a1", transcript("session", first))
        self.write("afk-test", "50", "review-spec-r1-a1", transcript(
            "session", first + [("3", 50, 40, 5, "2026-01-01T00:00:03Z")]))

        result = usage_report.summarize(self.root)
        run = result["runs"]["afk-test"]

        self.assertEqual(run["step_metrics"]["prompt_tokens"], 350)
        self.assertEqual(run["step_metrics"]["cached_tokens"], 270)
        self.assertEqual(run["step_metrics"]["uncached_prompt_tokens"], 80)
        self.assertEqual(run["step_metrics"]["completion_tokens"], 35)
        self.assertEqual(run["tickets"]["50"]["prompt_tokens"], 350)
        self.assertEqual(run["phases"]["implement"]["prompt_tokens"], 300)
        self.assertEqual(run["phases"]["review-spec"]["prompt_tokens"], 50)
        self.assertEqual(run["duplicate_observations_removed"], 2)

    def test_reused_step_id_at_a_new_timestamp_is_a_new_inference(self):
        steps = [("10", 100, 80, 10, "2026-01-01T00:00:01Z"),
                 ("10", 200, 150, 20, "2026-01-02T00:00:01Z")]
        self.write("afk-test", "50", "review-spec-r1-a1", transcript("session", steps))

        result = usage_report.summarize(self.root)

        self.assertEqual(result["runs"]["afk-test"]["step_metrics"]["prompt_tokens"], 300)
        self.assertEqual(result["runs"]["afk-test"]["metric_conflicts"], 0)

    def test_changed_metrics_for_one_timestamp_are_counted_and_flagged(self):
        base = [("1", 100, 80, 10, "2026-01-01T00:00:01Z")]
        self.write("afk-test", "50", "implement-r1-a1", transcript("session", base))
        changed = [("1", 120, 80, 10, "2026-01-01T00:00:01Z")]
        self.write("afk-test", "50", "implement-r1-a2", transcript("session", changed))

        result = usage_report.summarize(self.root)

        self.assertEqual(result["runs"]["afk-test"]["step_metrics"]["prompt_tokens"], 220)
        self.assertEqual(result["runs"]["afk-test"]["metric_conflicts"], 1)
        self.assertFalse(result["runs"]["afk-test"]["usage_complete"])

    def test_final_metrics_use_the_largest_cumulative_session_export(self):
        steps = [("1", 100, 80, 10, "2026-01-01T00:00:01Z")]
        final = {"total_prompt_tokens": 300, "total_cached_tokens": 250, "total_completion_tokens": 30}
        self.write("afk-test", "50", "implement-r1-a1", transcript("session", steps, final))
        smaller = {"total_prompt_tokens": 100, "total_cached_tokens": 80, "total_completion_tokens": 10}
        self.write("afk-test", "50", "review-spec-r1-a1", transcript("session", steps, smaller))

        result = usage_report.summarize(self.root)

        self.assertEqual(result["runs"]["afk-test"]["session_final_metrics"]["prompt_tokens"], 300)

    def test_missing_session_ids_do_not_conflict_across_runs(self):
        steps = [("1", 100, 80, 10, "2026-01-01T00:00:01Z")]
        self.write("afk-one", "50", "implement-r1-a1", transcript(None, steps))
        self.write("afk-two", "50", "implement-r1-a1", transcript(None, steps))

        result = usage_report.summarize(self.root)

        self.assertEqual(result["runs"]["afk-one"]["metric_conflicts"], 0)
        self.assertEqual(result["runs"]["afk-two"]["metric_conflicts"], 0)

    def test_unreadable_transcript_is_reported_without_zero_usage_claims(self):
        path = self.root / "afk-test" / "50" / "jobs" / "implement-r1-a1" / "transcript.json"
        path.parent.mkdir(parents=True)
        path.write_text("{", encoding="utf-8")

        result = usage_report.summarize(self.root)
        run = result["runs"]["afk-test"]

        self.assertEqual(run["step_metrics"]["prompt_tokens"], 0)
        self.assertEqual(run["step_metrics"]["exports"], 1)
        self.assertFalse(run["usage_complete"])
        self.assertEqual(run["unparseable_transcripts"], ["afk-test/50/jobs/implement-r1-a1/transcript.json"])


if __name__ == "__main__":
    unittest.main()
