#!/usr/bin/env bash
set -euo pipefail
source phase/buildenv
lib=prosody-cs/target/debug/libprosody_ffi.so
test -f "$lib"
for tree in guard throw; do
 mkdir -p "$tree/src/Prosody/Generated"
 cp prosody-cs/src/Prosody/Generated/ProsodyFfi.cs "$tree/src/Prosody/Generated/"
 (cd "$tree" && dotnet build test/Prosody.Tests -f net10.0 -p:RunAnalyzers=false)
 ln -f "$lib" "$tree/test/Prosody.Tests/bin/Debug/net10.0/"
done
dotnet build phase/Plain
ln -f "$lib" phase/Plain/bin/Debug/net10.0/
{
 uname -a
 cat /sys/fs/cgroup/{cpu,memory}.max || true
 rustc -Vv
 clang++ --version
 dotnet --info
 file "$lib" rill/tools/race/bin/librace.so prosody-cs/test/Prosody.Tests/bin/Debug/net10.0/Prosody.Tests
 sha256sum "$lib" {guard,throw,prosody-cs}/test/Prosody.Tests/bin/Debug/net10.0/{Prosody.dll,libprosody_ffi.so} phase/Plain/bin/Debug/net10.0/{Prosody.dll,libprosody_ffi.so} {guard,throw,prosody-cs}/src/Prosody/Generated/ProsodyFfi.cs
 grep -nE 'namespace Prosody.Native|class .*Client|class .*Context' prosody-cs/src/Prosody/Generated/ProsodyFfi.cs |head -30 || true
} >phase/native.log
