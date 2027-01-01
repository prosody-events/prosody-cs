# Managed race detection

This experimental gate uses Rill to check the managed cancellation and disposal paths.
It does not replace the normal tests or run on each pull request.

## Run locally

Use Linux x64 with the .NET 11 SDK, the .NET 10 runtime, and clang.
Use a local Docker Engine 28.0 or later and Docker Compose 2.24.4 or later.
Install the Prosody build dependencies as for `make build-ci`.
Start disposable Kafka and Cassandra containers on the local machine.
Do not use a production broker or database.

Run these commands from the Prosody checkout:

```sh
(
  set -eu
  git clone https://github.com/davidfowl/rill.git ../rill
  git -C ../rill checkout --detach eb9d61cda7b869bdaf16712bb355449a71f20f60
  (cd ../rill && bash tools/race/build.sh)
  make build-ci
  race_project="prosody-race-$(python3 -c 'import uuid; print(uuid.uuid4().hex)')"
  printf 'Race Compose project: %s\n' "$race_project"
  race_compose() {
    docker compose --project-name "$race_project" \
      --file docker-compose.yaml --file scripts/race-compose.yaml "$@"
  }
  trap 'race_compose down --volumes' EXIT
  race_compose up -d --wait --wait-timeout 300 kafka cassandra
  python3 -B scripts/race_gate.py --rill ../rill --output TestResults/race
)
```

Use a new output directory for each run.
The command uses the IPv4 loopback Kafka and Cassandra endpoints and the `prosody_race_test` keyspace.
The test uses a new Compose project and project-specific volumes.
The published ports bind to 127.0.0.1 only. The ports must be free before the test starts.
The command removes only its own project and volumes when it exits.
If the process is forcibly stopped, use the printed project name for cleanup:

```sh
race_project='<printed-project-name>'
docker compose --project-name "$race_project" \
  --file docker-compose.yaml --file scripts/race-compose.yaml down --volumes
```

Run the report gate tests separately:

```sh
python3 -B -m unittest discover -s scripts -p test_race_gate.py -v
```

## Reports and limits

The gate runs three test classes in separate processes, with and without Rill's delay option.
Each run has a timeout and a minimum test count.
The normal and delay runs must report the same test counts.
Each test run must report a successful MTP summary for `Prosody.Tests.dll` on `net10.0|x64`.
The test process uses English output and does not inherit the MTP exit code ignore setting.
The output includes the raw JSON lines, separate stdout and stderr logs, and the gate result.
The gate reads test results from stdout and detector diagnostics from stderr.

xUnit 4.0.4 has a reproducible runner report for the field
`Xunit.Internal.MessageBus.disposed`.
The gate admits only writes from `Dispose` paired with reads from `ReporterWorker`
in the same `xunit.v3.core.dll` module.
Duplicate raw reports fail the gate.
The gate does not use Rill's suppression option.
A different report, deadlock, missed event, lost stack, or incomplete test fails the gate.

Review the raw reports and the detector counts even if the gate passes.
The gate rejects incomplete evidence. A canceled job can also prevent artifact upload.
Rill can miss races across garbage collections, when it evicts words, and in framework code.
It does not prove the Rust library is safe.

Run the **Managed race detection** workflow manually to retain the reports from a Linux x64 runner.
This workflow does not run on a schedule or on a pull request.
Unit tests check the separate output streams with a fake child process.
The split-output mode still needs a live test with the pinned detector.
The gate does not yet have validation on ARM64.

GitHub can register the new manual workflow only after it is on the default branch.
Use the local command to test a draft checkout before that time.
