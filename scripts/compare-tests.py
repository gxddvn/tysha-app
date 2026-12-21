#!/usr/bin/python3
"""Compares the tests of the Mac and Windows versions by name, so that they behave the same (ADR-006). Only reads.

  scripts/compare-tests.py           what is missing on each side, and what is on one system only
  scripts/compare-tests.py --all     also every pair of twins
  scripts/compare-tests.py --check   the same, but ends with status 1 if anything is not explained

A test of the Mac (Tests/TyshaCoreTests, Swift) and its twin on Windows (windows/TyshaCore.Tests, C#) have the same
suite and the same name; only the first letter of the name is capital in C#:

  LaunchCommandTests.noArgumentsStartTheNormalRun   LaunchCommandTests.NoArgumentsStartTheNormalRun

A test without a twin is explained in windows/tests-on-one-system.md, and so are twins whose names differ.
"""
import argparse
import re
import sys
from collections import OrderedDict
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MAC = ROOT / "Tests/TyshaCoreTests"
WINDOWS = ROOT / "windows/TyshaCore.Tests"
TABLE = ROOT / "windows/tests-on-one-system.md"


def blank(text):
    """Keeps the line breaks of what is cut out, so that nothing moves to another line."""
    return "".join("\n" if c == "\n" else " " for c in text)


def strip_swift(source):
    """The code without comments and the insides of strings, also inside interpolations."""
    out, i, n = [], 0, len(source)
    # Each entry is a string being read ("string", hashes, triple) or an interpolation inside one ("code", depth).
    stack = []
    while i < n:
        top = stack[-1] if stack else None
        if top is None or top[0] == "code":
            if source.startswith("//", i):
                end = source.find("\n", i)
                end = n if end < 0 else end
                out.append(blank(source[i:end]))
                i = end
            elif source.startswith("/*", i):
                depth, j = 1, i + 2
                while j < n and depth:
                    if source.startswith("/*", j):
                        depth, j = depth + 1, j + 2
                    elif source.startswith("*/", j):
                        depth, j = depth - 1, j + 2
                    else:
                        j += 1
                out.append(blank(source[i:j]))
                i = j
            elif re.match(r'#*"', source[i:i + 8]):
                hashes = len(re.match(r"#*", source[i:]).group(0))
                triple = source.startswith('"""', i + hashes)
                opening = hashes + (3 if triple else 1)
                stack.append(("string", hashes, triple))
                out.append(" " * opening)
                i += opening
            elif top is not None and source[i] == "(":
                stack[-1] = ("code", top[1] + 1)
                out.append("(")
                i += 1
            elif top is not None and source[i] == ")":
                if top[1] == 0:
                    stack.pop()
                    out.append(" ")
                else:
                    stack[-1] = ("code", top[1] - 1)
                    out.append(")")
                i += 1
            else:
                out.append(source[i])
                i += 1
        else:
            _, hashes, triple = top
            escape = "\\" + "#" * hashes
            closing = ('"""' if triple else '"') + "#" * hashes
            if source.startswith(escape + "(", i):
                stack.append(("code", 0))
                out.append(" " * (len(escape) + 1))
                i += len(escape) + 1
            elif source.startswith(escape, i):
                out.append(blank(source[i:i + len(escape) + 1]))
                i += len(escape) + 1
            elif source.startswith(closing, i):
                stack.pop()
                out.append(" " * len(closing))
                i += len(closing)
            else:
                out.append(blank(source[i]))
                i += 1
    return "".join(out)


def strip_csharp(source):
    """The code without comments, characters and the insides of strings, also inside interpolations."""
    out, i, n = [], 0, len(source)
    # ("string", verbatim, interpolated, quotes) for a string being read, ("code", depth) for an interpolation in one.
    stack = []
    while i < n:
        top = stack[-1] if stack else None
        if top is None or top[0] == "code":
            string = re.match(r'(\$*)(@?)(\$*)("{3,}|")', source[i:i + 12])
            if source.startswith("//", i):
                end = source.find("\n", i)
                end = n if end < 0 else end
                out.append(blank(source[i:end]))
                i = end
            elif source.startswith("/*", i):
                end = source.find("*/", i + 2)
                end = n if end < 0 else end + 2
                out.append(blank(source[i:end]))
                i = end
            elif string and (string.group(1) or string.group(2) or string.group(3) or source[i] == '"'):
                interpolated = bool(string.group(1) or string.group(3))
                stack.append(("string", bool(string.group(2)), interpolated, string.group(4)))
                out.append(" " * len(string.group(0)))
                i += len(string.group(0))
            elif source[i] == "'":
                literal = re.match(r"'(\\.[^']*|[^'\\])'", source[i:i + 12])
                length = len(literal.group(0)) if literal else 1
                out.append(" " * length)
                i += length
            elif top is not None and source[i] == "{":
                stack[-1] = ("code", top[1] + 1)
                out.append("{")
                i += 1
            elif top is not None and source[i] == "}":
                if top[1] == 0:
                    stack.pop()
                    out.append(" ")
                else:
                    stack[-1] = ("code", top[1] - 1)
                    out.append("}")
                i += 1
            else:
                out.append(source[i])
                i += 1
        else:
            _, verbatim, interpolated, quotes = top
            raw = len(quotes) >= 3
            if not raw and not verbatim and source[i] == "\\":
                out.append(blank(source[i:i + 2]))
                i += 2
            elif not raw and verbatim and source.startswith('""', i):
                out.append("  ")
                i += 2
            elif source.startswith(quotes, i):
                stack.pop()
                out.append(" " * len(quotes))
                i += len(quotes)
            elif interpolated and source.startswith("{{", i) and not raw:
                out.append("  ")
                i += 2
            elif interpolated and source[i] == "{":
                stack.append(("code", 0))
                out.append(" ")
                i += 1
            else:
                out.append(blank(source[i]))
                i += 1
    return "".join(out)


SWIFT = {
    "strip": strip_swift,
    "type": re.compile(r"\b(?:struct|class|enum|actor|extension)\s+([A-Za-z_][\w.]*)"),
    "not_a_type": {"func", "var", "let", "subscript", "init"},
    "test": re.compile(r"@Test\b"),
    "function": re.compile(r"\bfunc\s+`?(\w+)"),
}
CSHARP = {
    "strip": strip_csharp,
    "type": re.compile(r"\b(?:record\s+(?:struct|class)|class|struct|record|interface)\s+([A-Za-z_]\w*)"),
    "not_a_type": set(),
    "test": re.compile(r"(?<![\w.])(?:Xunit\.)?(?:Fact|Theory)(?:Attribute)?\s*(?=[\](,])"),
    "function": re.compile(r"\b(?:void|Task|ValueTask)\s+(\w+)\s*\("),
}


def tests_in(path, language):
    """Every test of one file as Suite.name, in the order of the file. A suite inside another one is Outer.Inner."""
    code = language["strip"](path.read_text(encoding="utf-8"))
    events = []
    for kind in ("type", "test", "function"):
        events += [(match.start(), kind, match) for match in language[kind].finditer(code)]
    events += [(m.start(), m.group(0), m) for m in re.finditer(r"[{};]", code)]
    events.sort(key=lambda event: event[0])

    found, frames, pending_type, pending_test = [], [], None, False
    for _, kind, match in events:
        if kind == "type":
            name = match.group(1)
            if name not in language["not_a_type"]:
                pending_type = name
        elif kind == "{":
            frames.append(pending_type)
            pending_type = None
        elif kind == "}":
            if frames:
                frames.pop()
        elif kind == ";":
            pending_type = None
        elif kind == "test":
            pending_test = True
        elif kind == "function" and pending_test:
            pending_test = False
            suite = ".".join(frame for frame in frames if frame)
            found.append(f"{suite}.{match.group(1)}" if suite else match.group(1))
    return found


def tests_of(folder, pattern, language):
    names = []
    for path in sorted(folder.rglob(pattern)):
        if not {"bin", "obj"} & set(path.relative_to(folder).parts):
            names += tests_in(path, language)
    return names


def key(name):
    """The name both systems share: every part with a capital first letter."""
    return ".".join(part[:1].upper() + part[1:] for part in name.split("."))


class Row:
    """One row of windows/tests-on-one-system.md."""

    def __init__(self, line, mac, windows, why):
        self.line, self.mac, self.windows, self.why = line, mac, windows, why

    @staticmethod
    def covers(pattern, name):
        if pattern.endswith(".*"):
            return key(name).startswith(key(pattern[:-1]))
        return key(name) == key(pattern)


def read_table():
    """The rows of the table: Mac | Windows | Why. The header and the line under it are not rows."""
    rows = []
    for number, line in enumerate(TABLE.read_text(encoding="utf-8").splitlines(), 1):
        if not line.lstrip().startswith("|"):
            continue
        cells = [cell.strip() for cell in line.strip().strip("|").split("|")]
        if len(cells) != 3:
            continue
        mac, windows = (cell.strip("`").strip() for cell in cells[:2])
        if (mac, windows) == ("Mac", "Windows") or set(mac + windows) <= set("-: "):
            continue
        rows.append(Row(number, mac, windows, cells[2]))
    return rows


def show(title, names, notes=None, listing=True):
    """The names grouped by suite, in the order the files have them."""
    print(f"{title}: {len(names)}")
    if not listing:
        return
    suites = OrderedDict()
    for name in names:
        suite, _, test = name.rpartition(".")
        suites.setdefault(suite, []).append(name)
    for suite, members in suites.items():
        if suite:
            print(f"  {suite} ({len(members)})")
        for name in members:
            note = (notes or {}).get(name)
            print(f"    {name.rpartition('.')[2]}" + (f"  — {note}" if note else ""))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--all", action="store_true", help="also list every pair of twins and every explained test")
    parser.add_argument("--check", action="store_true", help="end with status 1 if anything is not explained")
    options = parser.parse_args()

    for place in (MAC, WINDOWS, TABLE):
        if not place.exists():
            sys.exit(f"compare-tests: {place.relative_to(ROOT)} is not there")
    mac = tests_of(MAC, "*.swift", SWIFT)
    windows = tests_of(WINDOWS, "*.cs", CSHARP)
    rows = read_table()
    problems = []

    for side, names in (("Mac", mac), ("Windows", windows)):
        seen = set()
        for name in names:
            if key(name) in seen:
                problems.append(f"{side}: two tests are named {name}, a twin could not tell them apart")
            seen.add(key(name))
    mac_keys = {key(name): name for name in mac}
    windows_keys = {key(name): name for name in windows}

    twins, missing_on_windows, missing_on_mac = [], [], []
    notes = {}
    # For every row on one system only, the tests it explains.
    alone = OrderedDict((row, []) for row in rows if bool(row.mac) != bool(row.windows))
    paired = set()
    for name in mac:
        pair = next((row for row in rows if row.mac and row.windows and Row.covers(row.mac, name)), None)
        mac_only = next((row for row in alone if row.mac and Row.covers(row.mac, name)), None)
        if key(name) in windows_keys:
            twins.append(name)
            paired.add(key(name))
        elif pair and key(pair.windows) in windows_keys:
            twins.append(name)
            notes[name] = f"twin: {windows_keys[key(pair.windows)]}"
            paired.add(key(pair.windows))
        elif pair:
            missing_on_windows.append(name)
            notes[name] = f"twin: {pair.windows}"
        elif mac_only:
            alone[mac_only].append(name)
        else:
            missing_on_windows.append(name)
    for name in windows:
        if key(name) in paired:
            continue
        windows_only = next((row for row in alone if row.windows and Row.covers(row.windows, name)), None)
        if windows_only:
            alone[windows_only].append(name)
        else:
            missing_on_mac.append(name)

    for row in rows:
        where = f"{TABLE.name}, line {row.line}"
        if not row.why:
            problems.append(f"{where}: no reason")
        if row.mac and row.windows:
            if row.mac.endswith(".*") or row.windows.endswith(".*"):
                problems.append(f"{where}: twins with other names are one test each, not a suite")
            elif key(row.mac) not in mac_keys:
                problems.append(f"{where}: the Mac has no test {row.mac}")
            elif key(row.mac) in windows_keys:
                problems.append(f"{where}: {row.mac} has a twin with the same name, the row is not needed")
        elif row.mac or row.windows:
            side, own, other = ("the Mac", mac, windows_keys) if row.mac else ("Windows", windows, mac_keys)
            pattern = row.mac or row.windows
            covered = [name for name in own if Row.covers(pattern, name)]
            if not covered:
                problems.append(f"{where}: {side} has no test {pattern}")
            for name in covered:
                if key(name) in other:
                    problems.append(f"{where}: {name} has a twin, it is not on {side} only")
        else:
            problems.append(f"{where}: names no test")

    print(f"Mac:     {len(mac)} tests in {MAC.relative_to(ROOT)}")
    print(f"Windows: {len(windows)} tests in {WINDOWS.relative_to(ROOT)}")
    print()
    show("Twins", twins, notes, listing=options.all)
    print()
    show("Missing on Windows", missing_on_windows, notes)
    print()
    show("Missing on the Mac", missing_on_mac)
    for side in ("the Mac", "Windows"):
        # A row that explains no test is among the problems below.
        rows_of_side = [(row, names) for row, names in alone.items() if names and (row.mac if side == "the Mac" else row.windows)]
        print()
        print(f"Only on {side}, as {TABLE.relative_to(ROOT)} explains: {sum(len(n) for _, n in rows_of_side)}")
        for row, names in rows_of_side:
            pattern = row.mac or row.windows
            count = f" ({len(names)})" if pattern.endswith(".*") else ""
            print(f"  {pattern}{count}  — {row.why}")
            if options.all and pattern.endswith(".*"):
                for name in names:
                    print(f"    {name.rpartition('.')[2]}")
    print()
    print(f"Problems in the names or the table: {len(problems)}")
    for problem in problems:
        print(f"  {problem}")

    unexplained = len(missing_on_windows) + len(missing_on_mac) + len(problems)
    if options.check and unexplained:
        sys.exit(1)


if __name__ == "__main__":
    main()
