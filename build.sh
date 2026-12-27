#!/bin/sh
# Builds PCTweaker.exe with Mono and runs the tests against a throwaway registry.
set -e
cd "$(dirname "$0")"

# Mono's own libraries have methods that real .NET Framework lacks, so an exe built against them
# can crash on Windows. Compile against Microsoft's reference assemblies instead.
ref=.ref/build/.NETFramework/v4.8
if [ ! -f "$ref/mscorlib.dll" ]; then
    mkdir -p .ref
    curl -sSfL -o .ref/net48.zip https://api.nuget.org/v3-flatcontainer/microsoft.netframework.referenceassemblies.net48/1.0.3/microsoft.netframework.referenceassemblies.net48.1.0.3.nupkg
    unzip -qo .ref/net48.zip -d .ref
fi
compile() {
    mcs -codepage:utf8 -langversion:5 -nostdlib -noconfig -lib:"$ref" \
        -r:mscorlib.dll,System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Management.dll "$@"
}

compile -target:winexe -win32icon:assets/app.ico -resource:assets/app.ico,app.ico -out:PCTweaker.exe src/*.cs
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
compile -out:"$tmp/tests.exe" src/Tweaks.cs src/Settings.cs src/Power.cs src/GameFile.cs src/Checks.cs src/Display.cs src/Lang*.cs tests/Tests.cs
MONO_REGISTRY_PATH="$tmp/machine" HOME="$tmp" mono "$tmp/tests.exe"
