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
reg="$m/MigrationSqlFiles.cs"
# Writes the registry: $1 is text placed right after the last published list, $2 a line appended to ByPrefix.
write_registry() {
  {
    cat <<'CS'
namespace Genesis.Migrator.Migrations;

public static class MigrationSqlFiles
{
    public const string InitialPrefix = "Genesis.Migrator.Migrations.Sql.Initial.";

    public static IReadOnlyList<string> Initial { get; } =
    [
        "0010_context_functions.sql",
        "0100_institution_and_faculties.sql",
    ];

    public const string ReviewHardeningPrefix = "Genesis.Migrator.Migrations.Sql.ReviewHardening.";

    public static IReadOnlyList<string> ReviewHardening { get; } =
    [
        "0010_x.sql",
    ];
CS
    if [ -n "${1:-}" ]; then printf '%s\n' "$1"; fi
    cat <<'CS'

    /// <summary>The closed list for each resource prefix.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> ByPrefix { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [InitialPrefix] = Initial,
            [ReviewHardeningPrefix] = ReviewHardening,
CS
    if [ -n "${2:-}" ]; then printf '%s\n' "$2"; fi
    cat <<'CS'
        };
}
CS
  } > "$reg"
}
write_registry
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

# Inserts the text $2 (with \n escapes) after the first line of the registry matching the fixed string $1.
# shellcheck disable=SC2329
insert_after() {
  awk -v anchor="$1" -v text="$2" '{ print } !done && index($0, anchor) { printf "%s\n", text; done = 1 }' "$reg" > "$reg.new"
  mv "$reg.new" "$reg"
}
new_list='
    public const string CalendarGuardsPrefix = "Genesis.Migrator.Migrations.Sql.CalendarGuards.";

    public static IReadOnlyList<string> CalendarGuards { get; } =
    [
        "0010_a.sql",
    ];'
new_entry='            [CalendarGuardsPrefix] = CalendarGuards,'

# shellcheck disable=SC2329
c_new_list() { write_registry "$new_list" "$new_entry"; }
# shellcheck disable=SC2329
c_new_list_without_blank_line() { write_registry "${new_list#$'\n'}" "$new_entry"; }
# shellcheck disable=SC2329
c_new_list_twice() { write_registry "$new_list${new_list//CalendarGuards/Later}" "$new_entry"$'\n'"${new_entry//CalendarGuards/Later}"; }
# shellcheck disable=SC2329
c_change_line() { sed -i.bak 's/0100_institution/0101_institution/' "$reg"; rm -f "$reg.bak"; }
# shellcheck disable=SC2329
c_delete_line() { sed -i.bak '/0100_institution/d' "$reg"; rm -f "$reg.bak"; }
# shellcheck disable=SC2329
c_mid_list() { insert_after '"0010_context_functions.sql",' '        "0500_reference_data.sql",'; }
# shellcheck disable=SC2329
c_end_of_published_list() { insert_after '"0010_x.sql",' '        "0020_y.sql",'; }
# shellcheck disable=SC2329
c_open_comment() { insert_after '"0010_x.sql",' '/*'; }
# shellcheck disable=SC2329
c_new_constant_in_published() { insert_after 'ReviewHardeningPrefix = ' '    public const string Extra = "x";'; }
# shellcheck disable=SC2329
c_byprefix_not_at_end() { insert_after '[InitialPrefix] = Initial,' "$new_entry"; }
# shellcheck disable=SC2329
c_after_byprefix() { insert_after '        };' '    public static int Extra => 1;'; }
# shellcheck disable=SC2329
c_modify_migration() { printf 'changed\n' >> "$m/20261222090000_InitialSchema.cs"; }
# shellcheck disable=SC2329
c_delete_migration() { git rm --quiet "$m/20261222090000_InitialSchema.cs"; }
# shellcheck disable=SC2329
c_rename_migration() { git mv "$m/20261222090000_InitialSchema.cs" "$m/20261222090001_InitialSchema.cs"; }
# shellcheck disable=SC2329
c_rename_sql() { git mv "$m/Sql/ReviewHardening/0010_x.sql" "$m/Sql/ReviewHardening/0011_x.sql"; }
# shellcheck disable=SC2329
c_add_to_published_dir() { printf 'select 2;\n' > "$m/Sql/ReviewHardening/0020_y.sql"; }
# shellcheck disable=SC2329
c_new_sql_dir() { mkdir -p "$m/Sql/NewDir"; printf 'select 3;\n' > "$m/Sql/NewDir/x.sql"; }

run_case "append a new list and its ByPrefix entry" 0 c_new_list
run_case "append a new list without a blank line before it" 0 c_new_list_without_blank_line
run_case "append two new lists and their entries" 0 c_new_list_twice
run_case "change a registry line" 1 c_change_line
run_case "delete a registry line" 1 c_delete_line
run_case "insert an entry in the middle of a published list" 1 c_mid_list
run_case "append an entry to the last published list" 1 c_end_of_published_list
run_case "insert a comment opener inside a published list" 1 c_open_comment
run_case "insert a constant between published lists" 1 c_new_constant_in_published
run_case "insert a ByPrefix entry before the last one" 1 c_byprefix_not_at_end
run_case "add a member after ByPrefix" 1 c_after_byprefix
run_case "modify a published migration" 1 c_modify_migration
run_case "delete a published migration" 1 c_delete_migration
run_case "rename a published migration" 1 c_rename_migration
run_case "rename a published SQL file" 1 c_rename_sql
run_case "add a file to a published SQL directory" 1 c_add_to_published_dir
run_case "add a new SQL directory" 0 c_new_sql_dir

actual=0
bash scripts/check-migrations-immutable.sh no-such-ref >/dev/null 2>&1 || actual=$?
if [ "$actual" = "2" ]; then
  echo "ok   unresolvable base ref (exit 2)"
else
  echo "FAIL unresolvable base ref: expected exit 2, got ${actual}"
  fail=1
fi

# A base that shares no history with HEAD: the gate must say so and use its own exit code.
g checkout --quiet --orphan unrelated
g commit --quiet -m unrelated
g checkout --quiet -B "case" base
actual=0
message="$(bash scripts/check-migrations-immutable.sh unrelated 2>&1 >/dev/null)" || actual=$?
if [ "$actual" = "3" ] && [[ "$message" == *"no merge base"* ]]; then
  echo "ok   no merge base with the base ref (exit 3)"
else
  echo "FAIL no merge base: expected exit 3 with a message, got ${actual}: ${message}"
  fail=1
fi

exit "$fail"
