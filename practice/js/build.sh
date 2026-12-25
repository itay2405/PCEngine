#!/bin/sh
# unpacks the official Electron and NW.js builds in build/js/zip next to the practice game (run from the PCEngine folder)
for z in build/js/zip/*.zip; do n=$(basename $z .zip); d=build/js/$n; [ -d $d ] || { mkdir -p $d.tmp; unzip -q $z -d $d.tmp; case $n in nw-*) mv $d.tmp/nwjs-* $d; rmdir $d.tmp;; *) mv $d.tmp $d;; esac; }
case $n in nw-*) a=$d;; *) mkdir -p $d/resources/app; a=$d/resources/app;; esac; cp practice/js/*.js practice/js/index.html practice/js/package.json $a/; case $n in nw-*) cp practice/js/nw.json $a/package.json;; esac; done
