#!/usr/bin/env bash
# Regression test of scripts/check-migrations-immutable.sh: builds a throwaway repository and checks the exit code of
# the gate for each kind of change. Needs git only; no network.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

cd "$work"
git init --quiet --initial-branch=base .
g() { git -c user.name=test -c user.email=test@example.invalid -c commit.gpgsign=false -c core.hooksPath=/dev/null "$@"; }

mkdir -p scripts src/Genesis.Migrator/Migrations/Sql/ReviewHardening
cp "$here/check-migrations-immutable.sh" scripts/
m=src/Genesis.Migrator/Migrations
printf 'one\ntwo\nthree\n' > "$m/MigrationSqlFiles.cs"
printf 'initial\n' > "$m/20261222090000_InitialSchema.cs"
printf 'select 1;\n' > "$m/Sql/ReviewHardening/0010_x.sql"
git add -A
g commit --quiet -m base

fail=0
run_case() { # name expected-exit change-command
  local name="$1" expected="$2"
  shift 2
  g checkout --quiet -B "case" base
  "$@"
  git add -A
  g commit --quiet -m "case"
  local actual=0
  bash scripts/check-migrations-immutable.sh base >/dev/null 2>&1 || actual=$?
  if [ "$actual" = "$expected" ]; then
    echo "ok   ${name} (exit ${actual})"
  else
    echo "FAIL ${name}: expected exit ${expected}, got ${actual}"
    fail=1
  fi
}

# shellcheck disable=SC2329
c1() { printf 'four\n' >> "$m/MigrationSqlFiles.cs"; }
# shellcheck disable=SC2329
c2() { sed -i.bak 's/two/TWO/' "$m/MigrationSqlFiles.cs"; rm -f "$m/MigrationSqlFiles.cs.bak"; }
# shellcheck disable=SC2329
c3() { sed -i.bak '/two/d' "$m/MigrationSqlFiles.cs"; rm -f "$m/MigrationSqlFiles.cs.bak"; }
# shellcheck disable=SC2329
c4() { printf 'changed\n' >> "$m/20261222090000_InitialSchema.cs"; }
# shellcheck disable=SC2329
c5() { printf 'select 2;\n' > "$m/Sql/ReviewHardening/0020_y.sql"; }
# shellcheck disable=SC2329
c6() { mkdir -p "$m/Sql/NewDir"; printf 'select 3;\n' > "$m/Sql/NewDir/x.sql"; }

run_case "append a line to the registry" 0 c1
run_case "change a registry line" 1 c2
run_case "delete a registry line" 1 c3
run_case "modify a published migration" 1 c4
run_case "add a file to a published SQL directory" 1 c5
run_case "add a new SQL directory" 0 c6

actual=0
bash scripts/check-migrations-immutable.sh no-such-ref >/dev/null 2>&1 || actual=$?
if [ "$actual" = "2" ]; then
  echo "ok   unresolvable base ref (exit 2)"
else
  echo "FAIL unresolvable base ref: expected exit 2, got ${actual}"
  fail=1
fi

exit "$fail"
