# ARM64 race-detector experiment

Only a push to experiment/rill-arm64 in prosody-events/prosody-cs starts this workflow. It uses separate source checkouts, mock clients and disposable worktrees. Production sources on the branch remain untouched. Never run integration tests from the patched working copies. The test patch removes their global fixture to avoid connecting to external services.

For a local trial, use a clean directory containing this phase directory, the Prosody checkout in prosody-cs and Rill in rill at the commits in prepare.sh. Install the dependencies specified in the workflow for your platform and put cargo binaries on PATH. Run from the parent directory.

    bash phase/prepare.sh
    bash phase/variants.sh
    source phase/buildenv
    python3 phase/run.py controls
    python3 phase/verify.py race safe dead
    python3 phase/run.py solo source guard live plain oldclass newclass throwclass
    python3 phase/verify.py

Do not reuse output directories. The driver appends runs.ndjson and writes one combined log per launch and a raw JSON-lines report per profiled launch. Modes 0, 1, 2 mean baseline, stop on deadlock, and stop on deadlock with delay 100. Each workload rotates input order across three repetitions. Maximum RSS is per-process from wait4. Sampled process-group RSS at 100 ms can count shared memory twice or miss peaks.

The verifier checks an experiment with expected red tests. The unmodified bridge should fail the two pre-cancel cases and the old and throwing versions should each fail the custom classifier probe. The direct-return guard must pass. This guard only covers a completed cancellation task. It does not implement the native flag in draft 153. The verifier records the exact known xUnit shutdown pair separately and flags other stack pairs for review. No detector suppressions. Green here means expected observations, not production safety.
