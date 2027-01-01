import json
import unittest

from race_gate import ACCESS, ASSEMBLIES, FIELD, check, match_test_counts


def frame(method):
    return {
        "module": "/tests/xunit.v3.core.dll",
        "token": 100663958,
        "offset": 11,
        "name": method,
        "framework": False,
    }


def access(method, write):
    return {
        "write": write,
        "thread": 1 if write else 2,
        "threadName": "",
        "member": FIELD,
        "frames": [frame(method)],
    }


def report():
    accesses = [access(method, write) for method, write in sorted(ACCESS)]
    return {"address": "0x1234", "pid": 1, "current": accesses[0], "previous": accesses[1]}


def raw(*records):
    return "".join(json.dumps(record) + "\n" for record in records)


def log(races=1):
    return (
        "\n".join(f"race: {name}: 18 methods, 154 accesses, 10 atomics, 0 skipped, 0 failed" for name in ASSEMBLIES)
        + "\nTest run summary: Passed! - /tests/Prosody.Tests.dll (net10.0|x64)\n"
        + "total: 5\nfailed: 0\nsucceeded: 5\nskipped: 0\n"
        + f"race: {races} races, 1 hidden in the framework, 1 GCs, 513 words evicted, 14 stacks (0 lost)\n"
        + ("WARNING: DATA RACE\n" * races + f"Found {races} data race" + ("s" if races != 1 else "") + ".\n" if races else "")
    )


class RaceGateTests(unittest.TestCase):
    def assert_pass(self, evidence, output, code=66):
        result = check(evidence, output, code, 5)
        self.assertTrue(result["passed"], result)

    def assert_fail(self, evidence, output, code=66):
        result = check(evidence, output, code, 5)
        self.assertFalse(result["passed"], result)

    def test_exact_pair_in_either_order(self):
        record = report()
        self.assert_pass(raw(record), log())
        record["current"], record["previous"] = record["previous"], record["current"]
        self.assert_pass(raw(record), log())

    def test_no_report_can_pass(self):
        self.assert_pass("", log(0), 0)

    def test_ansi_test_counts(self):
        self.assert_pass(raw(report()), log().replace("total: 5", "\x1b[32mtotal: 5\x1b[0m"))

    def test_mtp_summary_must_report_success(self):
        for output in (
            log().replace("Passed!", "Failed!"),
            log().replace("Passed!", "Cancelled!"),
            log().replace("Passed!", "Unknown!"),
            log().replace("Test run summary:", "Missing summary:"),
            log() + "Test run summary: Failed! - /tests/Prosody.Tests.dll (net10.0|x64)\n",
            log() + "Failed! - /tests/Prosody.Tests.dll (net10.0|x64)\n",
            log() + "failed Prosody.Tests.SomeTest (1ms)\n",
        ):
            self.assert_fail(raw(report()), output)

    def test_application_warning_is_not_a_failed_mtp_test(self):
        output = "failed to initialize OpenTelemetry OTLP exporter\n" + log()
        self.assert_pass(raw(report()), output)

    def test_mtp_summary_can_be_interleaved_with_rill(self):
        output = log().replace("WARNING: DATA RACE\n", "")
        output = output.replace(
            "Test run summary: Passed!",
            "Test run summary: ==================\n"
            "WARNING: DATA RACE\n"
            "Write of Xunit.Internal.MessageBus.disposed by thread 1:\n"
            "==================\n"
            "Passed!",
        )
        self.assert_pass(raw(report()), output)
        self.assert_fail(raw(report()), output.replace("Passed!", "Failed!"))

    def test_other_reports_fail_even_with_known_pair(self):
        for field, value in (
            ("member", "ProsodyClient.disposed"),
            ("write", False),
            ("atomic", True),
        ):
            with self.subTest(field=field):
                record = report()
                record["current"][field] = value
                self.assert_fail(raw(report(), record), log(2))

        for field, value in (
            ("module", "/tests/Prosody.dll"),
            ("name", "Xunit.Internal.MessageBus.QueueMessage"),
            ("framework", True),
        ):
            with self.subTest(field=field):
                record = report()
                record["current"]["frames"][0][field] = value
                self.assert_fail(raw(record), log())

    def test_unknown_deadlock_and_malformed_reports_fail(self):
        for record in (
            {"stuck": True, "pid": 1, "steps": []},
            {"missed": "too many reports"},
            {"future": "report"},
            {**report(), "extra": 1},
        ):
            self.assert_fail(raw(record), log())

        for evidence in (
            "not JSON\n", raw(report()).rstrip(), "\n",
            raw(report()).replace('"pid": 1', '"pid": NaN'),
            raw(report()).replace('"pid": 1', '"pid": 1, "pid": 2'),
        ):
            self.assert_fail(evidence, log())

    def test_abnormal_exit_and_missing_reports_fail(self):
        for code in (-11, 1, 124, 137, 139):
            self.assert_fail(raw(report()), log(), code)
        self.assert_fail("", log(0), 66)
        self.assert_fail(raw(report()), log(), 0)

    def test_zero_failed_skipped_and_missing_tests_fail(self):
        for output in (
            log().replace("total: 5", "total: 0").replace("succeeded: 5", "succeeded: 0"),
            log().replace("failed: 0", "failed: 1"),
            log().replace("skipped: 0", "skipped: 1"),
            log().replace("succeeded: 5", "succeeded: 4"),
            log().replace("total: 5\n", ""),
            log() + "total: 5\n",
        ):
            self.assert_fail(raw(report()), output)

    def test_counts_must_match_modes(self):
        counts = {"total": 5, "succeeded": 5, "failed": 0, "skipped": 0}
        self.assertTrue(match_test_counts(counts, dict(counts)))
        self.assertFalse(match_test_counts(counts, None))
        self.assertFalse(match_test_counts({}, {}))
        self.assertFalse(match_test_counts(counts, {**counts, "total": 6, "succeeded": 6}))

    def test_instrumentation_must_cover_each_assembly(self):
        for name in ASSEMBLIES:
            self.assert_fail(raw(report()), log().replace(f"race: {name}:", f"race: Missing{name}:"))
        for output in (
            log().replace("18 methods", "0 methods"),
            log().replace("154 accesses", "0 accesses"),
            log().replace("0 skipped", "1 skipped"),
            log().replace("0 failed", "1 failed"),
            log() + "race: Other: 5 methods, 5 accesses, 0 atomics, 0 skipped, 1 failed\n",
        ):
            self.assert_fail(raw(report()), output)

    def test_prefixed_instrumentation_records(self):
        record = "race: Other: 5 methods, 5 accesses, 0 atomics, 0 skipped, 0 failed\n"
        self.assert_pass(raw(report()), log() + "Test progress: " + record)
        self.assert_fail(raw(report()), log() + "Test progress: " + record.replace("0 skipped", "1 skipped"))
        self.assert_fail(raw(report()), log() + "Test progress: " + record.replace("0 failed", "1 failed"))
        self.assert_fail(raw(report()), log() + "Test progress: " + record.replace("5 methods", "invalid methods"))
        self.assert_fail(raw(report()), log() + "Test progress: " + record.rstrip() + " race: Other: 5 methods, 5 accesses, 0 atomics, 1 skipped, 0 failed\n")

    def test_summary_and_missing_events_fail(self):
        for output in (
            log().replace("1 races", "2 races"),
            log().replace("14 stacks", "0 stacks"),
            log().replace("(0 lost)", "(1 lost)"),
            log().split("race: 1 races")[0],
            log() + "race: something may be missed: too many reports.\n",
            log() + "WARNING: POSSIBLE DEADLOCK: lock order\n",
            log().replace("Found 1 data race.\n", ""),
            log().replace("WARNING: DATA RACE\n", ""),
            log() + "Test progress: race: invalid races, incomplete summary\n",
            log() + "Test progress: race: 1 races, 0 hidden in the framework, 0 GCs, 0 words evicted, 14 stacks (0 lost)\n",
        ):
            self.assert_fail(raw(report()), output)


if __name__ == "__main__":
    unittest.main()
