#!/usr/bin/env bash
# From a clean directory with phase/ and pinned checkouts in prosody-cs/ and rill/.
set -euo pipefail
source phase/buildenv
test "$(git -C prosody-cs rev-parse HEAD)" = c90b919a99d2d8730bda4a52df10bb1a71c64048
test "$(git -C rill rev-parse HEAD)" = eb9d61cda7b869bdaf16712bb355449a71f20f60
for tree in guard throw; do
 git -C prosody-cs worktree add --detach ../"$tree" HEAD
done
for tree in guard throw prosody-cs; do
 git -C "$tree" apply ../phase/tests.patch
 cp phase/{CallbackTrial,ClassifierTrial}.cs "$tree/test/Prosody.Tests/Unit/"
done
git -C guard apply ../phase/guard.patch
git -C throw apply ../phase/proposal.patch
(cd rill && bash tools/race/build.sh)
dotnet build phase/control
dotnet build phase/Solo
cargo install --locked uniffi-bindgen-cs --git https://github.com/NordSecurity/uniffi-bindgen-cs.git --rev 7b1aaae16388a8d1e739114a632f357e1926296e --debug -j1
(cd prosody-cs && make build)
git -C prosody-cs diff --exit-code -- Cargo.lock

