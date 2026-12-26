# tools/format.sh: brings every C# file into the project's layout (.editorconfig). Run it before a commit; it never changes what the program does
cd "$(dirname "$0")/.." || exit 1; for d in src labs practice/net tools; do dotnet format whitespace $d --folder --exclude $d/obj --exclude $d/bin ${1:+--verify-no-changes} || bad=1; done; exit ${bad:-0}
