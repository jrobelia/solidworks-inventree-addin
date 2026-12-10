"""Summarize token usage recorded in exported AFK worker transcripts."""

import argparse
import json
from pathlib import Path
import sys

METRICS = ("prompt_tokens", "cached_tokens", "completion_tokens")


def empty_bucket():
    return {"prompt_tokens": 0, "cached_tokens": 0, "uncached_prompt_tokens": 0,
            "completion_tokens": 0, "inference_calls": 0, "exports": 0}


def add_metrics(bucket, metrics):
    bucket["prompt_tokens"] += metrics["prompt_tokens"]
    bucket["cached_tokens"] += metrics["cached_tokens"]
    bucket["completion_tokens"] += metrics["completion_tokens"]
    bucket["inference_calls"] += 1


def finish_bucket(bucket):
    bucket["uncached_prompt_tokens"] = max(bucket["prompt_tokens"] - bucket["cached_tokens"], 0)
    return bucket


def step_metrics(step):
    metrics = step.get("metrics")
    if not isinstance(metrics, dict) or not isinstance(metrics.get("prompt_tokens"), (int, float)):
        return None
    return {name: int(metrics.get(name) or 0) for name in METRICS}


def transcript_location(path):
    try:
        job = path.parent.name
        jobs = path.parents[1].name
        ticket = path.parents[2].name
        run = path.parents[3].name
    except IndexError:
        return None
    if jobs != "jobs" or "-r" not in job:
        return None
    return run, ticket, job.split("-r", 1)[0]


def empty_run():
    return {"totals": empty_bucket(), "tickets": {}, "phases": {}, "sessions": set(),
            "session_final_metrics": {}, "duplicate_observations_removed": 0,
            "metric_conflicts": 0, "unparseable_transcripts": []}


def summarize(root):
    root = Path(root)
    runs = {}
    seen_observations = set()
    seen_logical = {}
    session_finals = {}
    conflicts = set()
    for path in sorted(root.rglob("transcript.json")):
        location = transcript_location(path)
        if location is None:
            continue
        run_name, ticket, phase = location
        run = runs.setdefault(run_name, empty_run())
        relative = path.relative_to(root).as_posix()
        for bucket in (run["totals"],
                       run["tickets"].setdefault(ticket, empty_bucket()),
                       run["phases"].setdefault(phase, empty_bucket())):
            bucket["exports"] += 1
        try:
            transcript = json.loads(path.read_text(encoding="utf-8-sig"))
        except (OSError, ValueError):
            run["unparseable_transcripts"].append(relative)
            continue
        session = transcript.get("session_id") or "<missing-session>"
        run["sessions"].add(session)
        final = transcript.get("final_metrics")
        if isinstance(final, dict) and isinstance(final.get("total_prompt_tokens"), (int, float)):
            key = (run_name, session)
            current = {name: int(final.get("total_" + name) or 0) for name in METRICS}
            previous = session_finals.get(key, {})
            if tuple(current[name] for name in METRICS) >= tuple(previous.get(name, -1) for name in METRICS):
                session_finals[key] = current
        for step in transcript.get("steps") or []:
            metrics = step_metrics(step)
            if metrics is None:
                continue
            logical_key = (run_name, session, step.get("step_id"), step.get("timestamp"))
            observation_key = logical_key + tuple(metrics[name] for name in METRICS)
            if observation_key in seen_observations:
                run["duplicate_observations_removed"] += 1
                continue
            metric_values = tuple(metrics[name] for name in METRICS)
            if logical_key in seen_logical and seen_logical[logical_key] != metric_values:
                conflicts.add(logical_key)
            seen_observations.add(observation_key)
            seen_logical.setdefault(logical_key, metric_values)
            add_metrics(run["totals"], metrics)
            add_metrics(run["tickets"][ticket], metrics)
            add_metrics(run["phases"][phase], metrics)
    output = {"schema_version": 1, "root": str(root), "runs": {}, "totals": empty_bucket(),
              "basis": "Transcript inference metrics; cached tokens are included in prompt tokens. Session final metrics are cumulative transcript-reported totals."}
    totals = output["totals"]
    for run_name in sorted(runs):
        source = runs[run_name]
        final_totals = empty_bucket()
        for key, metrics in session_finals.items():
            if key[0] != run_name:
                continue
            final_totals["prompt_tokens"] += metrics["prompt_tokens"]
            final_totals["cached_tokens"] += metrics["cached_tokens"]
            final_totals["completion_tokens"] += metrics["completion_tokens"]
        finish_bucket(final_totals)
        run_out_conflicts = sum(1 for key in conflicts if key[0] == run_name)
        run_out = {
            "step_metrics": finish_bucket(source["totals"]),
            "tickets": {name: finish_bucket(bucket) for name, bucket in sorted(source["tickets"].items())},
            "phases": {name: finish_bucket(bucket) for name, bucket in sorted(source["phases"].items())},
            "session_final_metrics": final_totals,
            "sessions": len(source["sessions"]),
            "duplicate_observations_removed": source["duplicate_observations_removed"],
            "metric_conflicts": run_out_conflicts,
            "unparseable_transcripts": source["unparseable_transcripts"],
            "usage_complete": not source["unparseable_transcripts"] and not run_out_conflicts,
        }
        output["runs"][run_name] = run_out
        for name in ("prompt_tokens", "cached_tokens", "completion_tokens", "inference_calls", "exports"):
            totals[name] += source["totals"][name]
        totals["duplicate_observations_removed"] = totals.get("duplicate_observations_removed", 0) + source["duplicate_observations_removed"]
        totals["metric_conflicts"] = totals.get("metric_conflicts", 0) + run_out["metric_conflicts"]
    finish_bucket(totals)
    return output


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", nargs="?", default=".scratch/afk-loop",
                        help="AFK scratch root or one run directory")
    args = parser.parse_args(argv)
    root = Path(args.root)
    if not root.is_dir():
        print("usage report root does not exist: " + str(root), file=sys.stderr)
        return 2
    print(json.dumps(summarize(root), indent=2, sort_keys=True))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
