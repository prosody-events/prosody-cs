# Managed race detection

This experimental gate uses Rill to check the managed cancellation and disposal paths.
It does not replace the normal tests or run on each pull request.

## Run locally

Use Linux x64 with the .NET 11 SDK, the .NET 10 runtime, and clang.
Install the Prosody build dependencies as for `make build-ci`.
Start disposable Kafka and Cassandra containers on the local machine.
Do not use a production broker or database.

Run these commands from the Prosody checkout:

```sh
git clone https://github.com/davidfowl/rill.git ../rill
git -C ../rill checkout --detach eb9d61cda7b869bdaf16712bb355449a71f20f60
(cd ../rill && bash tools/race/build.sh)
make build-ci
docker compose up -d --wait --wait-timeout 300 kafka cassandra
python3 -B scripts/race_gate.py --rill ../rill --output TestResults/race
```

Use a new output directory for each run.
The command uses the local Kafka and Cassandra endpoints and the `prosody_race_test` keyspace.
Stop the disposable containers when the test completes.

Run the report gate tests separately:

```sh
python3 -B -m unittest discover -s scripts -p test_race_gate.py -v
```

## Reports and limits

The gate runs three test classes in separate processes, with and without Rill's delay option.
Each run has a timeout and a minimum test count.
The normal and delay runs must report the same test counts.
The output includes the raw JSON lines, the test log, and the gate result for each run.

xUnit 4.0.4 has a reproducible runner report for the field
`Xunit.Internal.MessageBus.disposed`.
The gate admits only writes from `Dispose` paired with reads from `ReporterWorker`
in `xunit.v3.core.dll`.
The gate does not use Rill's suppression option.
A different report, deadlock, missed event, lost stack, or incomplete test fails the gate.

Review the raw reports and the detector counts even if the gate passes.
Rill can miss races across garbage collections, when it evicts words, and in framework code.
It does not prove the Rust library is safe.

Run the **Managed race detection** workflow manually to retain the reports from a Linux x64 runner.
This workflow does not run on a schedule or on a pull request.
The gate does not yet have validation on ARM64.

GitHub can register the new manual workflow only after it is on the default branch.
Use the local command to test a draft checkout before that time.
