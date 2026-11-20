#!/bin/sh
# Compiles wizard_box.ino against a mock Arduino core and runs the protocol/timing tests on this computer.
# Needs a C++ compiler (clang++ or g++). No Arduino or board needed.
set -e
cd "$(dirname "$0")"
CXX=${CXX:-c++}
OUT=${TMPDIR:-/tmp}/wizard_box_test
$CXX -std=c++14 -Wall -Wno-unused-function -I. -o "$OUT" test_box.cpp
"$OUT"
