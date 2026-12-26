# tools/test.sh [name...]: builds PCEngine, runs its self-tests in 64 and 32 bit and walks through the app off screen. Without names: all of it, 2 to 4 minutes.
# Examples: tools/test.sh steer code      WALK=1 tools/test.sh steer (with the walk)      JOBS=2 tools/test.sh (a slow computer)
# Needs the practice programs: practice\build.cmd and tools/build.sh, once and after changes to them
cd "$(dirname "$0")/.." || exit 1; export PCEBUILD="$(cygpath -w "$PWD/build")"; X=build/dev/PCEngine.exe; L=build/test; mkdir -p $L
[ -f build/practice/Practice64.exe ] && [ -f build/net/64/PCEngine.NetRead.exe -o -d build/net/64 ] || { echo "Build the practice programs first: practice\\build.cmd, then bash tools/build.sh"; exit 1; }
dotnet build src -c Release -o build/dev --nologo -v q 2>&1 | grep -E "error|warn" | sort -u | cut -c1-240 | head -20; [ "${PIPESTATUS[0]}" = 0 ] || exit 1
T="${*:-twins laid osiris red words ai net pseudoall app re unreal stops hides hunt camera finds clock scan unknown clever text shapes layouts table paths together debug code flow pseudo asm script analysis file steer course}"; rm -f $L/*.log
if [ $# = 0 ] || [ -n "$WALK" ]; then ( timeout 150 $X --shots build/shots > $L/walk.log 2>&1; for k in a b c d e f; do timeout 150 $X --shots build/looks looks-$k > $L/walk-$k.log 2>&1; done; rm -rf build/looks/data-* ) & fi # beside the self-tests: one walk after the other, because they share what they write
for t in $T; do echo $t 64; echo $t 32; done | xargs -P ${JOBS:-5} -L 1 bash -c 'timeout 200 '$X' --selftest $0 $1 > '$L'/$0-$1.log 2>&1; [ $? = 124 ] && echo "FAIL took too long" >> '$L'/$0-$1.log'
wait
bad=0; for f in $L/*.log; do if grep -qE "^FAIL" $f || ! grep -qE "passed, 0 failed|good$" <(tail -1 $f); then bad=1; echo "== $(basename $f .log): $(tail -1 $f | cut -c1-200)"; grep -E "^FAIL" $f | cut -c1-300 | head -8; else echo "ok $(basename $f .log): $(tail -1 $f)"; fi; done; [ $bad = 0 ] && echo "All good." || echo "Something failed: the whole output is in $L."; exit $bad
