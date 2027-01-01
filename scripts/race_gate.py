#!/usr/bin/env python3
"""Run the focused managed race tests and check the raw reports."""

import argparse
import json
import os
from pathlib import Path
import platform
import re
import subprocess
import sys

RILL_COMMIT = "eb9d61cda7b869bdaf16712bb355449a71f20f60"
FIELD = "Xunit.Internal.MessageBus.disposed"
ACCESS = {
    ("Xunit.Internal.MessageBus.Dispose", True),
    ("Xunit.Internal.MessageBus.ReporterWorker", False),
}
# Keep the source tests independent. Fail if a filter runs fewer tests.
TEST_CLASSES = {
    "EventHandlerBridgeCancellationTests": 10,
    "DisposalTests": 5,
    "ProsodyClientSendTests": 13,
}
ASSEMBLIES = ("Prosody", "Prosody.Tests", "xunit.v3.core")
ANSI = re.compile(r"\x1b\[[0-?]*[ -/]*[@-~]")
DIAGNOSTICS = (
    r"(\d+) races, (\d+) hidden in the framework, (\d+) GCs, "
    r"(\d+) words evicted, (\d+) stacks \((\d+) lost\)"
)


def known_xunit(record):
    """Match the one known field race. Do not suppress any other report."""
    if not isinstance(record, dict) or set(record) != {"address", "pid", "current", "previous"}:
        return False
    try:
        if (
            not isinstance(record["address"], str)
            or not re.fullmatch(r"0x[0-9a-fA-F]+", record["address"])
            or type(record["pid"]) is not int
            or record["pid"] <= 0
        ):
            return False
        sides = [record["current"], record["previous"]]
        for side in sides:
            if (
                set(side) - {"write", "thread", "threadName", "member", "frames", "atomic"}
                or side["member"] != FIELD
                or type(side["write"]) is not bool
                or type(side["thread"]) is not int
                or side["thread"] <= 0
                or not isinstance(side["threadName"], str)
                or side.get("atomic", False) is not False
                or not isinstance(side["frames"], list)
                or not side["frames"]
            ):
                return False
            for frame in side["frames"]:
                if (
                    set(frame) != {"module", "token", "offset", "name", "framework"}
                    or not isinstance(frame["module"], str)
                    or type(frame["token"]) is not int
                    or type(frame["offset"]) is not int
                    or not isinstance(frame["name"], str)
                    or type(frame["framework"]) is not bool
                ):
                    return False
            top = side["frames"][0]
            if (
                Path(top["module"]).name != "xunit.v3.core.dll"
                or not Path(top["module"]).is_absolute()
                or top["framework"]
                or top["token"] <= 0
                or top["offset"] <= 0
            ):
                return False
        return (
            sides[0]["thread"] != sides[1]["thread"]
            and sides[0]["frames"][0]["module"] == sides[1]["frames"][0]["module"]
            and {(side["frames"][0]["name"], side["write"]) for side in sides} == ACCESS
        )
    except (KeyError, TypeError, IndexError, ValueError):
        return False


def unique_fields(pairs):
    result = dict(pairs)
    if len(result) != len(pairs):
        raise ValueError("Duplicate report property")
    return result


def invalid_constant(value):
    raise ValueError(f"Invalid JSON constant: {value}")


def mtp_failure(log):
    return bool(
        re.search(r"(?i)\b(?:Failed|Aborted|Canceled|Cancelled|Error)!", log)
        or re.search(
            r"(?mi)^[ \t]*failed[ \t]+(?:Prosody\.Tests\.|[^\r\n]+\(\d[^\r\n]*\)[ \t]*$)", log
        )
    )


def passed_mtp_summary(stdout, expected_assembly):
    headers = re.findall(r"(?m)^Test run summary:[ \t]*([^\r\n]*)$", stdout)
    if len(headers) != 1 or stdout.count("Test run summary:") != 1:
        return False
    status = re.fullmatch(r"Passed! - (\S.*\.dll) \(net10\.0\|x64\)", headers[0].strip())
    return (
        status is not None
        and Path(status[1]).name == expected_assembly
        and not mtp_failure(stdout)
        and len(re.findall(r"(?m)(?:^|Test run summary:[ \t]*)[ \t]*Passed!", stdout)) == 1
    )


def detector_records(log):
    """Read Rill records even if test progress precedes the record."""
    instrumented = []
    diagnostics = []
    errors = []
    for line in log.splitlines():
        for record in re.split(r"race:[ \t]+", line)[1:]:
            record = record.strip()
            if re.match(r"\S+[ \t]+races?\b", record) or re.search(
                r"hidden in the framework|words evicted|stacks \(", record
            ):
                summary = re.fullmatch(DIAGNOSTICS, record)
                if not summary:
                    errors.append("Invalid detector summary")
                else:
                    diagnostics.append(summary.groups())
            elif re.search(r"\b(?:methods|accesses|atomics|skipped|failed)\b", record):
                module = re.fullmatch(
                    r"([^:]+): (\d+) methods, (\d+) accesses, (\d+) atomics, (\d+) skipped, (\d+) failed",
                    record,
                )
                if not module:
                    errors.append("Invalid instrumentation record")
                else:
                    instrumented.append(module.groups())
    return instrumented, diagnostics, errors


def check(raw, stdout, stderr, code, minimum, assemblies=ASSEMBLIES, expected_assembly="Prosody.Tests.dll"):
    """Reject incomplete evidence, even if the test process exits with code zero."""
    stdout = ANSI.sub("", stdout)
    stderr = ANSI.sub("", stderr)
    errors = []
    records = []
    seen = set()
    for number, line in enumerate(raw.splitlines(), 1):
        if not line.strip():
            errors.append(f"Empty report at line {number}")
            continue
        try:
            record = json.loads(line, object_pairs_hook=unique_fields, parse_constant=invalid_constant)
            key = json.dumps(record, sort_keys=True, separators=(",", ":"))
            if key in seen:
                errors.append("Duplicate raw report")
            seen.add(key)
            records.append(record)
        except ValueError:
            errors.append(f"Invalid report at line {number}")
    if raw and not raw.endswith("\n"):
        errors.append("Incomplete report line")

    allowed = sum(known_xunit(record) for record in records)
    if allowed != len(records):
        errors.append("Unexpected raw report")
    if code not in (0, 66) or (code == 66) != bool(records):
        errors.append(f"Unexpected exit code or missing report: {code}")

    printed = re.findall(r"(?m)^Found (\d+) data races?\.$", stderr)
    warnings = len(re.findall(r"(?m)^WARNING: DATA RACE$", stderr))
    if records:
        if len(printed) != 1 or not 0 < int(printed[0]) <= len(records) or warnings != int(printed[0]):
            errors.append("Raw reports do not match the detector output")
    elif printed or warnings:
        errors.append("Missing raw race reports")

    if (
        not passed_mtp_summary(stdout, expected_assembly)
        or mtp_failure(stderr)
        or "Test run summary:" in stderr
    ):
        errors.append("Missing, ambiguous or unsuccessful MTP summary")

    counts = {}
    for label in ("total", "failed", "succeeded", "skipped"):
        matches = re.findall(rf"(?mi)^\s*{label}:\s*(\d+)\s*$", stdout)
        if len(matches) == 1:
            counts[label] = int(matches[0])
    if len(counts) != 4:
        errors.append("Missing or ambiguous test counts")
    elif (
        counts["succeeded"] < minimum
        or counts["failed"]
        or counts["skipped"]
        or counts["total"] != counts["succeeded"]
    ):
        errors.append("Insufficient or unsuccessful tests")

    # A report in the wrong stream cannot establish detector coverage.
    if any(detector_records(stdout)) or re.search(
        r"(?mi)^(?:WARNING: DATA RACE|WARNING: POSSIBLE DEADLOCK|DEADLOCK:|Found \d+ .*races?\.|Found \d+ .*deadlocks?\.)", stdout
    ):
        errors.append("Detector output appeared on stdout")
    instrumented, diagnostics, detector_errors = detector_records(stderr)
    errors.extend(detector_errors)
    for name, _, _, _, skipped, failed in instrumented:
        if int(skipped) or int(failed):
            errors.append(f"Incomplete instrumentation: {name}")
    for assembly in assemblies:
        results = [entry for entry in instrumented if entry[0] == assembly]
        if len(results) != 1 or not int(results[0][1]) or not int(results[0][2]):
            errors.append(f"Missing, ambiguous or zero instrumentation: {assembly}")

    summary = {}
    if len(diagnostics) != 1:
        errors.append("Missing or ambiguous detector summary")
    else:
        summary = dict(zip(
            ("races", "frameworkHidden", "gcs", "wordsEvicted", "stacks", "stacksLost"),
            map(int, diagnostics[0]),
        ))
        if summary["races"] != len(records) or not summary["stacks"] or summary["stacksLost"]:
            errors.append("Detector summary does not match complete raw reports")
    if any(
        "race: something may be missed" in stream or "race: the detector never started" in stream
        for stream in (stdout, stderr)
    ):
        errors.append("Detector reported incomplete coverage")
    if re.search(r"(?mi)^(?:WARNING: POSSIBLE DEADLOCK|DEADLOCK:|Found \d+ .*deadlocks?\.)", stderr):
        errors.append("Detector reported a deadlock")

    return {
        "passed": not errors,
        "exitCode": code,
        "testCounts": counts,
        "knownXunitReports": allowed,
        "unexpectedReports": len(records) - allowed,
        "detector": summary,
        "errors": errors,
    }


def match_test_counts(first, second):
    return bool(first) and first == second


def run(rill, output):
    if sys.platform != "linux" or platform.machine() not in ("x86_64", "amd64"):
        raise ValueError("This gate requires Linux x64")
    revision = subprocess.check_output(["git", "-C", str(rill), "rev-parse", "HEAD"], text=True).strip()
    if revision != RILL_COMMIT:
        raise ValueError(f"Use Rill at {RILL_COMMIT}")
    if subprocess.check_output(["git", "-C", str(rill), "status", "--porcelain", "--untracked-files=no"]).strip():
        raise ValueError("Rill contains changes to tracked files")

    cli = rill / "tools/race/bin/race.dll"
    library = cli.with_name("librace.so")
    root = Path(__file__).resolve().parents[1]
    tests = root / "test/Prosody.Tests/bin/Release/net10.0/Prosody.Tests.dll"
    for path in (cli, library, tests, tests.with_name("libprosody_ffi.so")):
        if not path.is_file():
            raise ValueError(f"Build the required file first: {path}")

    # Use local test services. Do not use application connection settings.
    env = {
        key: value for key, value in os.environ.items()
        if not key.startswith("RACE_") and key.upper() != "TESTINGPLATFORM_EXITCODE_IGNORE"
    }
    env.update(
        DOTNET_ROLL_FORWARD="LatestPatch",
        TESTINGPLATFORM_UI_LANGUAGE="en-US",
        PROSODY_BOOTSTRAP_SERVERS="127.0.0.1:9094",
        PROSODY_CASSANDRA_NODES="127.0.0.1:9042",
        PROSODY_CASSANDRA_KEYSPACE="prosody_race_test",
    )
    # Reject stale artifacts. Keep the raw report and both output streams.
    output.mkdir(parents=True, exist_ok=False)
    all_passed = True
    for name, minimum in TEST_CLASSES.items():
        normal_counts = None
        for mode, flags in (("normal", []), ("delay", ["--delay=100"])):
            stem = output / f"{name}-{mode}"
            report = stem.with_suffix(".jsonl")
            stdout = stem.with_suffix(".stdout.log")
            stderr = stem.with_suffix(".stderr.log")
            command = [
                "timeout", "--kill-after=10s", "300s", "dotnet", str(cli),
                "--verbose", "--stop-on-deadlock", "--json", str(report), *flags,
                str(tests), "--output", "Detailed", "--filter-class", f"Prosody.Tests.Unit.{name}",
            ]
            with stdout.open("w") as out, stderr.open("w") as err:
                result = subprocess.run(command, cwd=root, env=env, stdout=out, stderr=err)
            try:
                verdict = check(report.read_text(), stdout.read_text(), stderr.read_text(), result.returncode, minimum)
            except (OSError, UnicodeError) as error:
                verdict = {"passed": False, "exitCode": result.returncode, "errors": [str(error)]}
            if mode == "normal":
                normal_counts = verdict.get("testCounts")
            elif not match_test_counts(normal_counts, verdict.get("testCounts")):
                verdict["passed"] = False
                verdict["errors"].append("Normal and delay test counts differ")
            stem.with_suffix(".result.json").write_text(json.dumps(verdict, indent=2) + "\n")
            print(f"{name} {mode}: {json.dumps(verdict)}", flush=True)
            all_passed &= verdict["passed"]
    return 0 if all_passed else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--rill", type=Path, required=True, help="Pinned, built Rill checkout")
    parser.add_argument("--output", type=Path, required=True, help="New directory for test evidence")
    args = parser.parse_args()
    try:
        return run(args.rill.resolve(), args.output.resolve())
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        print(error, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
