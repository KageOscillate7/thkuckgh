#!/bin/sh
# Builds PCTweaker.exe with Mono and runs the tests against a throwaway registry.
set -e
cd "$(dirname "$0")"
mcs -langversion:5 -target:winexe -out:PCTweaker.exe -r:System.Windows.Forms,System.Drawing,System.Management src/*.cs
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
mcs -langversion:5 -out:"$tmp/tests.exe" src/Tweaks.cs src/Display.cs tests/Tests.cs
MONO_REGISTRY_PATH="$tmp/machine" HOME="$tmp" mono "$tmp/tests.exe"
