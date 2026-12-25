# tools/pack.sh [version]: one PCEngine.exe with everything inside, in build/pack (run tools/build.sh and the practice builds first)
# It carries .NET 10, from an SDK of its own in build/sdk10 (Microsoft's dotnet-install.ps1 -Channel 10.0 -InstallDir build/sdk10 -NoPath); daily builds use the installed .NET 8
cd "$(dirname "$0")/.." || exit 1; O=build/pack${1:+-$1}; D=build/sdk10/dotnet.exe; [ -x "$D" ] || { echo "The .NET 10 SDK is missing: see the top of this file."; exit 1; }; rm -rf "$O"
export DOTNET_ROOT="$PWD/build/sdk10" DOTNET_MULTILEVEL_LOOKUP=0 DOTNET_CLI_TELEMETRY_OPTOUT=1
"$D" publish src -c Release -r win-x64 --self-contained -o "$O" -p:Net=net10.0-windows "-p:BaseIntermediateOutputPath=$(cygpath -m "$PWD")/build/obj10/" ${1:+-p:Version=$1} --nologo -v q -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none 2>&1 | grep -E "error|warn" | sort -u | head -20
[ -f "$O/PCEngine.exe" ] || exit 1; ls -la "$O"; sha256sum "$O/PCEngine.exe"
