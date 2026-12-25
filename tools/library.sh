# tools/library.sh: makes src/Library/library{64,32}.bin from the static libraries of every Visual Studio and Windows SDK on this PC. Needs a built build/dev
cd "$(dirname "$0")/.."; mkdir -p src/Library; vs="/c/Program Files/Microsoft Visual Studio"; sdk="/c/Program Files (x86)/Windows Kits/10/Lib"
for b in 64:x64 32:x86; do n=${b%:*}; a=${b#*:}
  find "$vs" "$sdk" \( -path "*/lib/$a/lib*.lib" -o -path "*/lib/$a/msvcrt.lib" -o -path "*/ucrt/$a/libucrt.lib" \) 2>/dev/null | grep -E "/(libcmt|libvcruntime|libcpmt|libconcrt|msvcrt|libucrt)\.lib$" | sort > build/libs$n.txt
  (tr '\n' '\0' < build/libs$n.txt | MSYS2_ARG_CONV_EXCL= xargs -0 build/dev/PCEngine.exe --library "src/Library/library$n.bin" $n; echo "$n: exit $?, $(wc -l < build/libs$n.txt) libraries, $(stat -c %s src/Library/library$n.bin) bytes") &
done; wait
