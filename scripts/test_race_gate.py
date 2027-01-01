import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

import race_gate
from race_gate import check, match_test_counts


def report():
    # Sanitized top frames from the measured xUnit 4.0.4 runner report.
    # Keep this independent of the allowlist in the gate.
    return {
        "address": "0x1234",
        "pid": 1,
        "current": {
            "write": True,
            "thread": 131,
            "threadName": ".NET TP Worker",
            "member": "Xunit.Internal.MessageBus.disposed",
            "frames": [{
                "module": "/tests/xunit.v3.core.dll",
                "token": 100663958,
                "offset": 11,
                "name": "Xunit.Internal.MessageBus.Dispose",
                "framework": False,
            }],
        },
        "previous": {
            "write": False,
            "thread": 84,
            "threadName": ".NET TP Worker",
            "member": "Xunit.Internal.MessageBus.disposed",
            "frames": [{
                "module": "/tests/xunit.v3.core.dll",
                "token": 100663960,
                "offset": 21,
                "name": "Xunit.Internal.MessageBus.ReporterWorker",
                "framework": False,
            }],
        },
    }


def raw(*records):
    return "".join(json.dumps(record) + "\n" for record in records)


def mtp_log(count=5):
    return (
        "Test run summary: Passed! - /tests/Prosody.Tests.dll (net10.0|x64)\n"
        f"total: {count}\nfailed: 0\nsucceeded: {count}\nskipped: 0\n"
    )


def detector_log(races=1, printed=None):
    # These are the three modules that must have instrumentation.
    names = ("Prosody", "Prosody.Tests", "xunit.v3.core")
    if printed is None:
        printed = races
    return (
        "\n".join(f"race: {name}: 18 methods, 154 accesses, 10 atomics, 0 skipped, 0 failed" for name in names)
        + f"\nrace: {races} races, 1 hidden in the framework, 1 GCs, 513 words evicted, 14 stacks (0 lost)\n"
        + ("WARNING: DATA RACE\n" * printed
           + f"Found {printed} data race" + ("s" if printed != 1 else "") + ".\n" if printed else "")
    )


class RaceGateTests(unittest.TestCase):
    def assert_pass(self, evidence, stdout=None, stderr=None, code=66):
        result = check(
            evidence, mtp_log() if stdout is None else stdout,
            detector_log() if stderr is None else stderr, code, 5,
        )
        self.assertTrue(result["passed"], result)

    def assert_fail(self, evidence, stdout=None, stderr=None, code=66):
        result = check(
            evidence, mtp_log() if stdout is None else stdout,
            detector_log() if stderr is None else stderr, code, 5,
        )
        self.assertFalse(result["passed"], result)

    def test_exact_pair_in_either_order(self):
        record = report()
        self.assert_pass(raw(record))
        record["current"], record["previous"] = record["previous"], record["current"]
        self.assert_pass(raw(record))

    def test_no_report_can_pass(self):
        self.assert_pass("", stderr=detector_log(0), code=0)

    def test_ansi_test_counts(self):
        self.assert_pass(raw(report()), stdout=mtp_log().replace("total: 5", "\x1b[32mtotal: 5\x1b[0m"))

    def test_mtp_summary_must_report_success(self):
        for output in (
            mtp_log().replace("Passed!", "Failed!"),
            mtp_log().replace("Passed!", "Cancelled!"),
            mtp_log().replace("Passed!", "Unknown!"),
            mtp_log().replace("Test run summary:", "Missing summary:"),
            mtp_log() + "Test run summary: Failed! - /tests/Prosody.Tests.dll (net10.0|x64)\n",
            mtp_log() + "progress: Test run summary: Unknown!\n",
            mtp_log() + "Failed! - /tests/Prosody.Tests.dll (net10.0|x64)\n",
            mtp_log() + "failed Prosody.Tests.SomeTest (1ms)\n",
        ):
            self.assert_fail(raw(report()), stdout=output)

    def test_mtp_summary_must_name_expected_assembly_framework_and_architecture(self):
        for output in (
            mtp_log().replace("Prosody.Tests.dll", "Wrong.Tests.dll"),
            mtp_log().replace("net10.0", "net11.0"),
            mtp_log().replace("x64", "arm64"),
        ):
            self.assert_fail(raw(report()), stdout=output)

    def test_application_warning_is_not_a_failed_mtp_test(self):
        warning = "failed to initialize OpenTelemetry OTLP exporter\n"
        self.assert_pass(raw(report()), stdout=warning + mtp_log())
        self.assert_pass(raw(report()), stderr=warning + detector_log())

    def test_mtp_and_rill_streams_are_independent(self):
        # Interleaved historical output cannot verify the new split contract.
        combined = mtp_log().replace(
            "Test run summary: Passed!",
            "Test run summary: ==================\n"
            "WARNING: DATA RACE\n"
            "Write of Xunit.Internal.MessageBus.disposed by thread 1:\n"
            "==================\n"
            "Passed!",
        )
        self.assert_fail(raw(report()), stdout=combined)
        self.assert_fail(raw(report()), stdout=mtp_log() + detector_log(), stderr="")
        self.assert_fail(raw(report()), stdout="", stderr=mtp_log() + detector_log())
        self.assert_fail(raw(report()), stderr=detector_log() + "Test run summary: Failed!\n")
        self.assert_fail(raw(report()), stderr=detector_log() + "failed Prosody.Tests.SomeTest (1ms)\n")
        self.assert_pass(raw(report()))

    def test_other_reports_fail_even_with_known_pair(self):
        for field, value in (
            ("member", "ProsodyClient.disposed"),
            ("write", False),
            ("atomic", True),
        ):
            with self.subTest(field=field):
                record = report()
                record["current"][field] = value
                self.assert_fail(raw(report(), record), stderr=detector_log(2))

        for field, value in (
            ("module", "/tests/Prosody.dll"),
            ("module", "/other/xunit.v3.core.dll"),
            ("name", "Xunit.Internal.MessageBus.QueueMessage"),
            ("framework", True),
            ("token", 0),
            ("offset", -1),
        ):
            with self.subTest(field=field, value=value):
                record = report()
                record["current"]["frames"][0][field] = value
                self.assert_fail(raw(record))

    def test_duplicate_raw_reports_fail_but_cli_dedup_is_valid(self):
        record = report()
        reordered = dict(reversed(list(record.items())))
        self.assert_fail(raw(record, reordered), stderr=detector_log(2, printed=1))
        second = report()
        second["address"] = "0x2345"
        self.assert_pass(raw(record, second), stderr=detector_log(2, printed=1))

    def test_unknown_deadlock_and_malformed_reports_fail(self):
        for record in (
            {"stuck": True, "pid": 1, "steps": []},
            {"missed": "too many reports"},
            {"future": "report"},
            {**report(), "extra": 1},
        ):
            self.assert_fail(raw(record))

        for evidence in (
            "not JSON\n", raw(report()).rstrip(), "\n",
            raw(report()).replace('"pid": 1', '"pid": NaN'),
            raw(report()).replace('"pid": 1', '"pid": 1, "pid": 2'),
        ):
            self.assert_fail(evidence)

    def test_abnormal_exit_and_missing_reports_fail(self):
        for code in (-11, 1, 124, 137, 139):
            self.assert_fail(raw(report()), code=code)
        self.assert_fail("", stderr=detector_log(0), code=66)
        self.assert_fail(raw(report()), code=0)

    def test_zero_failed_skipped_and_missing_tests_fail(self):
        for output in (
            mtp_log().replace("total: 5", "total: 0").replace("succeeded: 5", "succeeded: 0"),
            mtp_log().replace("failed: 0", "failed: 1"),
            mtp_log().replace("skipped: 0", "skipped: 1"),
            mtp_log().replace("succeeded: 5", "succeeded: 4"),
            mtp_log().replace("total: 5\n", ""),
            mtp_log() + "total: 5\n",
        ):
            self.assert_fail(raw(report()), stdout=output)

    def test_counts_must_match_modes(self):
        counts = {"total": 5, "succeeded": 5, "failed": 0, "skipped": 0}
        self.assertTrue(match_test_counts(counts, dict(counts)))
        self.assertFalse(match_test_counts(counts, None))
        self.assertFalse(match_test_counts({}, {}))
        self.assertFalse(match_test_counts(counts, {**counts, "total": 6, "succeeded": 6}))

    def test_instrumentation_must_cover_each_assembly(self):
        for name in ("Prosody", "Prosody.Tests", "xunit.v3.core"):
            self.assert_fail(raw(report()), stderr=detector_log().replace(f"race: {name}:", f"race: Missing{name}:"))
        for output in (
            detector_log().replace("18 methods", "0 methods"),
            detector_log().replace("154 accesses", "0 accesses"),
            detector_log().replace("0 skipped", "1 skipped"),
            detector_log().replace("0 failed", "1 failed"),
            detector_log() + "race: Other: 5 methods, 5 accesses, 0 atomics, 0 skipped, 1 failed\n",
        ):
            self.assert_fail(raw(report()), stderr=output)

    def test_prefixed_instrumentation_records(self):
        record = "race: Other: 5 methods, 5 accesses, 0 atomics, 0 skipped, 0 failed\n"
        self.assert_pass(raw(report()), stderr=detector_log() + "Test progress: " + record)
        self.assert_fail(raw(report()), stderr=detector_log() + "Test progress: " + record.replace("0 skipped", "1 skipped"))
        self.assert_fail(raw(report()), stderr=detector_log() + "Test progress: " + record.replace("0 failed", "1 failed"))
        self.assert_fail(raw(report()), stderr=detector_log() + "Test progress: " + record.replace("5 methods", "invalid methods"))
        self.assert_fail(raw(report()), stderr=detector_log() + "Test progress: " + record.rstrip() + " race: Other: 5 methods, 5 accesses, 0 atomics, 1 skipped, 0 failed\n")

    def test_summary_and_missing_events_fail(self):
        for output in (
            detector_log().replace("1 races", "2 races"),
            detector_log().replace("14 stacks", "0 stacks"),
            detector_log().replace("(0 lost)", "(1 lost)"),
            detector_log().split("race: 1 races")[0],
            detector_log() + "race: something may be missed: too many reports.\n",
            detector_log() + "WARNING: POSSIBLE DEADLOCK: lock order\n",
            detector_log().replace("Found 1 data race.\n", ""),
            detector_log().replace("WARNING: DATA RACE\n", ""),
            detector_log() + "Test progress: race: invalid races, incomplete summary\n",
            detector_log() + "Test progress: race: 1 races, 0 hidden in the framework, 0 GCs, 0 words evicted, 14 stacks (0 lost)\n",
        ):
            self.assert_fail(raw(report()), stderr=output)

    def test_run_passes_safe_environment_to_child_and_retains_both_streams(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            rill = root / "rill"
            cli = rill / "tools/race/bin/race.dll"
            tests = root / "test/Prosody.Tests/bin/Release/net10.0/Prosody.Tests.dll"
            for path in (cli, cli.with_name("librace.so"), tests, tests.with_name("libprosody_ffi.so")):
                path.parent.mkdir(parents=True, exist_ok=True)
                path.touch()
            fake_bin = root / "fake-bin"
            fake_bin.mkdir()
            dotnet = fake_bin / "dotnet"
            dotnet.write_text(
                f"#!{sys.executable}\n"
                "import os, sys\nfrom pathlib import Path\n"
                "assert os.environ['PROSODY_BOOTSTRAP_SERVERS']=='127.0.0.1:9094'\n"
                "assert os.environ['PROSODY_CASSANDRA_NODES']=='127.0.0.1:9042'\n"
                "assert os.environ['TESTINGPLATFORM_UI_LANGUAGE']=='en-US'\n"
                "assert 'TESTINGPLATFORM_EXITCODE_IGNORE' not in os.environ\n"
                "assert 'RACE_EXCLUDE' not in os.environ\n"
                "args=sys.argv[1:]\n"
                "name=args[args.index('--filter-class')+1].split('.')[-1]\n"
                "count={'EventHandlerBridgeCancellationTests':10,'DisposalTests':5,'ProsodyClientSendTests':13}[name]\n"
                f"Path(args[args.index('--json')+1]).write_text({raw(report())!r})\n"
                f"sys.stdout.write({mtp_log(1)!r}.replace('total: 1',f'total: {{count}}').replace('succeeded: 1',f'succeeded: {{count}}'))\n"
                f"sys.stderr.write({detector_log()!r})\n"
                "sys.exit(66)\n"
            )
            dotnet.chmod(0o700)
            inherited = {
                "PATH": str(fake_bin) + os.pathsep + os.environ["PATH"],
                "PROSODY_BOOTSTRAP_SERVERS": "invalid.example:9094",
                "PROSODY_CASSANDRA_NODES": "invalid.example:9042",
                "TESTINGPLATFORM_UI_LANGUAGE": "fr-FR",
                "TESTINGPLATFORM_EXITCODE_IGNORE": "2;8",
                "RACE_EXCLUDE": "Prosody",
            }
            output = root / "results"
            # The child is a fake dotnet, not a live test or broker process.
            with (
                patch.dict(os.environ, inherited),
                patch.object(race_gate, "__file__", str(root / "scripts/race_gate.py")),
                patch.object(race_gate.subprocess, "check_output", side_effect=[
                    "eb9d61cda7b869bdaf16712bb355449a71f20f60\n", b""
                ]),
            ):
                self.assertEqual(race_gate.run(rill, output), 0)
            self.assertEqual(len(list(output.glob("*.stdout.log"))), 6)
            self.assertEqual(len(list(output.glob("*.stderr.log"))), 6)
            self.assertEqual(len(list(output.glob("*.jsonl"))), 6)
            results = list(output.glob("*.result.json"))
            self.assertEqual(len(results), 6)
            for file in results:
                self.assertTrue(json.loads(file.read_text())["passed"], file)

    def test_documented_build_failures_stop_before_the_gate(self):
        docs = Path(__file__).with_name("race-gate.md").read_text()
        block = re.search(r"```sh\n([\s\S]*?)\n```", docs)[1]
        for command in ("git", "bash", "make"):
            with self.subTest(command=command), tempfile.TemporaryDirectory() as tmp:
                root = Path(tmp)
                repo = root / "repo"
                repo.mkdir()
                fake_bin = root / "fake-bin"
                fake_bin.mkdir()
                fake = fake_bin / "record-command"
                fake.write_text(
                    "#!/bin/sh\n"
                    "name=${0##*/}\n"
                    "printf '%s\\n' \"$name $*\" >> \"$COMMAND_LOG\"\n"
                    "if [ \"$name\" = \"$FAIL_COMMAND\" ]; then exit 17; fi\n"
                    "if [ \"$name\" = git ] && [ \"$1\" = clone ]; then mkdir -p ../rill; fi\n"
                )
                fake.chmod(0o700)
                for name in ("git", "bash", "make", "docker", "python3"):
                    (fake_bin / name).symlink_to(fake)
                record = root / "commands.log"
                env = {
                    **os.environ,
                    "PATH": str(fake_bin) + os.pathsep + os.environ["PATH"],
                    "COMMAND_LOG": str(record),
                    "FAIL_COMMAND": command,
                }
                result = subprocess.run(["/bin/bash", "-c", block], cwd=repo, env=env, capture_output=True)
                self.assertNotEqual(result.returncode, 0)
                commands = record.read_text()
                self.assertNotIn("docker ", commands)
                self.assertNotIn("python3 ", commands)
                self.assertIn(command + " ", commands)


if __name__ == "__main__":
    unittest.main()
