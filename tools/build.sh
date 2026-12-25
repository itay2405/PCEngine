# the .NET helper for both bitnesses, and the .NET practice game in four versions
cd "$(dirname "$0")/.."; for a in x86 x64; do dotnet build tools/NetRead -c Release -p:PlatformTarget=$a -p:IntermediateOutputPath=obj/$a/ -o build/net/${a#x} --nologo -v q 2>&1 | grep -E "error|warn" | sort -u | cut -c1-260; done
dotnet build tools/NetCall -c Release -o build/net/call --nologo -v q 2>&1 | grep -E "error|warn" | sort -u | cut -c1-260
for f in net48 net8.0; do for a in x86 x64; do dotnet build practice/net -c Release -f $f -r win-$a --no-self-contained -p:IntermediateOutputPath=obj/$f$a/ -o build/practice/$f-$a --nologo -v q 2>&1 | grep -E "error|warn" | sort -u | cut -c1-260; done; done; ls build/net/86 build/net/64 | grep -c .
