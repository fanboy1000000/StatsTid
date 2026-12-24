#!/usr/bin/env python3
"""Generate docs/generated/db-schema.md from docker/postgres/init.sql.

This makes the "generated" guarantee in the schema doc TRUE. The doc had
drifted to a hand-maintained snapshot ("32 tables", last touched S17) while
init.sql had grown to 50+ tables. Rather than hand-patch forever, this script
derives the schema doc mechanically so it can never silently diverge again.

Usage:
    python tools/generate_db_schema.py            # regenerate the doc in place
    python tools/generate_db_schema.py --check    # exit 1 if the doc is stale
    python tools/generate_db_schema.py --selftest # exit 1 if it misreads prepared SQL; writes nothing

Design notes:
  - Deterministic: output depends only on init.sql content (no timestamps),
    so --check is a clean byte comparison and CI diffs are meaningful.
  - Structural, not prose: it emits columns/keys/indexes/constraints, not the
    curated "Purpose:" sentences the old doc carried. A correct structural doc
    beats a curated doc that lies.
  - Reads the statements in file order, as a new database would run them:
    CREATE/DROP TABLE, ALTER TABLE, CREATE/DROP INDEX, also inside DO blocks.
    Not a general PG parser: it handles the shapes init.sql has. An ALTER TABLE,
    ALTER INDEX or added rule in another shape, and any EXECUTE outside S157's
    segment, stops it, because a doc that
    differs from the database would still pass --check. Conditions around a
    statement are not evaluated.
  - Every rule is listed once, under the name the database holds (PostgreSQL's
    automatic name when init.sql gives none).
"""
from __future__ import annotations

import re
import sys
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parent.parent
INIT_SQL = REPO_ROOT / "docker" / "postgres" / "init.sql"
SCHEMA_DOC = REPO_ROOT / "docs" / "generated" / "db-schema.md"

# The words that start a clause in a column definition; the type ends at the first of them.
CLAUSE_WORD = re.compile(
    r"\b(CONSTRAINT\s+\w+|NOT\s+NULL|NULL|DEFAULT|CHECK|UNIQUE|PRIMARY\s+KEY|REFERENCES|GENERATED|COLLATE)\b", re.I)
RULE_HEAD = re.compile(
    r"(?:CONSTRAINT\s+(?P<name>\w+)\s+)?(?P<kind>PRIMARY\s+KEY|UNIQUE|CHECK|FOREIGN\s+KEY|EXCLUDE)"
    r"\s*(?:USING\s+\w+\s*)?\(", re.I)
STATEMENT = re.compile(
    r"\b(?:CREATE\s+(?:(?:GLOBAL|LOCAL|TEMP|TEMPORARY|UNLOGGED|FOREIGN)\s+)*TABLE"
    r"|CREATE\s+(?:UNIQUE\s+)?INDEX|ALTER\s+INDEX|ALTER\s+TABLE|DROP\s+TABLE|DROP\s+INDEX|EXECUTE"
    r"|DO(?=\s*(?:LANGUAGE\s+(?:\w+|'~*')\s*)?(?:E|U&)?'))\b", re.I)


def opens_code(clean: list[str], end: int) -> bool:
    """True when the dollar quote at `end` follows DO, DO LANGUAGE x or AS: its text is SQL.

    `clean` has the comments before `end` blanked, so only whitespace is stepped over.
    """
    words: list[str] = []
    while len(words) < 3:
        while end and clean[end - 1].isspace():
            end -= 1
        start = end
        while start and (clean[start - 1].isalnum() or clean[start - 1] in "_'\""):
            start -= 1
        words.append("".join(clean[start:end]).upper())
        end = start
    return words[0] in ("DO", "AS") or words[1:] == ["LANGUAGE", "DO"]


def mask(sql: str) -> tuple[str, str]:
    """Return (clean, flat), both as long as sql, so that offsets fit all three.

    clean has the comments blanked. flat also has the inside of quoted text filled with "~",
    so that a bracket, comma, semicolon, space or keyword found in flat is one that SQL sees.
    The body of a DO block or function is dollar-quoted but is SQL: it is read through, and
    its statements are read like any other. Every other dollar quote is quoted text.
    """
    clean, flat = list(sql), list(sql)

    def fill(chars: list[str], start: int, end: int, filler: str) -> None:
        chars[start:end] = [c if filler == " " and c == "\n" else filler for c in chars[start:end]]

    token = re.compile(r"""--[^\n]*|/\*.*?\*/|'(?:[^']|'')*'|"(?:[^"]|"")*"|\$(?:[A-Za-z_]\w*)?\$|/\*|'|\"""", re.S)
    bodies: list[str] = []
    pos = 0
    while m := token.search(sql, pos):
        found, pos = m[0], m.end()
        unclosed = found in ("/*", "'", '"')
        if found[0] == "$":
            if bodies and bodies[-1] == found:
                bodies.pop()
            elif opens_code(clean, m.start()):
                bodies.append(found)
            else:
                end = sql.find(found, pos)
                if end < 0:
                    unclosed, end = True, len(sql)
                fill(flat, pos, end, "~")
                pos = end + len(found)
        elif found[0] in "-/":
            fill(clean, *m.span(), " ")
            fill(flat, *m.span(), " ")
        else:
            fill(flat, m.start() + 1, m.end() - 1, "~")
        if unclosed:
            raise UnreadableRules(f"a quote or comment is not closed: {sql[m.start():m.start() + 80]}")
    return "".join(clean), "".join(flat)


def collapse(text: str) -> str:
    """Make each run of whitespace in comment-free SQL one space, except inside quoted text."""
    out, last = [], 0
    for m in re.finditer(r"\s+", mask(text)[1]):
        out += [text[last:m.start()], " "]
        last = m.end()
    return "".join(out + [text[last:]]).strip()


def closing(flat: str, opening: int) -> int:
    """Offset of the bracket that closes the one at `opening`."""
    depth = 0
    for i in range(opening, len(flat)):
        depth += {"(": 1, ")": -1}.get(flat[i], 0)
        if depth == 0:
            return i
    raise UnreadableRules(f"a bracket is not closed: {flat[opening:opening + 80]}")


def top_level(flat: str) -> str:
    """flat with everything inside brackets blanked; the brackets stay."""
    out, depth = [], 0
    for ch in flat:
        depth -= ch == ")"
        out.append(" " if depth > 0 else ch)
        depth += ch == "("
    return "".join(out)


def split_top_level(text: str) -> list[str]:
    """Split comment-free SQL on the commas that are outside brackets and quotes."""
    top = top_level(mask(text)[1])
    cuts = [-1] + [i for i, ch in enumerate(top) if ch == ","] + [len(text)]
    items = [collapse(text[a + 1:b]) for a, b in zip(cuts, cuts[1:])]
    return [i for i in items if i]


def parse_column(item: str) -> tuple[dict, list[tuple]]:
    """Return the column and its rules as (kind, given name, definition, columns)."""
    name = re.match(r"(\w+)\s+", item)
    if not name:
        raise UnreadableRules(f"cannot read the column: {item}")
    col = name[1]
    top = top_level(mask(item)[1])
    words = []
    for m in CLAUSE_WORD.finditer(top, name.end()):
        before = top[:m.start()].rstrip()
        # Not clause words: SET NULL, SET DEFAULT, GENERATED BY DEFAULT, and the value NULL or a
        # function after DEFAULT.
        if re.search(r"\b(SET|BY)$", before, re.I) or (re.search(r"\bDEFAULT$", before, re.I)):
            continue
        words.append(m)
    ends = [m.start() for m in words[1:]] + [len(item)]
    given, rules, keys, default, not_null = None, [], {}, "", False
    for m, end in zip(words, ends):
        word = " ".join(m[1].upper().split())
        body = item[m.end():end].strip()
        if word in ("GENERATED", "COLLATE"):
            raise UnreadableRules(f"the doc cannot show {word} on the column: {item}")
        if word.startswith("CONSTRAINT "):
            given = word.split()[1].lower()
            continue
        if word == "DEFAULT":
            default = body
        elif word == "NOT NULL":
            not_null = True
        elif word == "CHECK":
            rules.append(("CHECK", given, f"CHECK {body}", None))
        elif word == "PRIMARY KEY":
            keys["PK"] = "PK"
            rules.append(("PRIMARY KEY", given, f"PRIMARY KEY ({col}) {body}".strip(), [col]))
        elif word == "UNIQUE":
            keys["UNIQUE"] = "UNIQUE"
            rules.append(("UNIQUE", given, f"UNIQUE ({col}) {body}".strip(), [col]))
        elif word == "REFERENCES":
            keys["FK"] = f"FK→{re.match(r'[A-Za-z_]+', body)[0]}"
            rules.append(("FOREIGN KEY", given, f"FOREIGN KEY ({col}) REFERENCES {body}", [col]))
        given = None
    coltype = item[name.end():words[0].start() if words else len(item)].strip() or "?"
    # A PRIMARY KEY column is implicitly NOT NULL in PostgreSQL.
    column = {"name": col, "type": coltype, "default": default,
              "nullable": "No" if not_null or "PK" in keys else "Yes",
              "key": ", ".join(keys[k] for k in ("PK", "FK", "UNIQUE") if k in keys)}
    return column, rules


def table_rule(table: str, item: str) -> tuple:
    """Read a rule written for the table as (kind, given name, definition, columns)."""
    flat = mask(item)[1]
    m = RULE_HEAD.match(flat)
    if not m:
        raise UnreadableRules(f"cannot read a rule added to {table}: {item}")
    closing(flat, m.end() - 1)
    kind = " ".join(m["kind"].upper().split())
    given = m["name"].lower() if m["name"] else None
    columns = None
    if kind in ("PRIMARY KEY", "UNIQUE", "FOREIGN KEY"):
        columns = [c.strip() for c in item[m.end():closing(flat, m.end() - 1)].split(",")]
    return kind, given, item[m.start("kind"):], columns


def automatic_name(first: str, second: str, label: str) -> str:
    """PostgreSQL's makeObjectName: the parts are cut, the longer first, to fit 63 characters."""
    room = 63 - len(label) - 1 - (1 if second else 0)
    a, b = len(first), len(second)
    while a + b > room:
        if a > b:
            a -= 1
        else:
            b -= 1
    return "_".join(p for p in (first[:a], second[:b], label) if p)


def add_rule(table: dict, rule: tuple) -> None:
    kind, name, definition, columns = rule
    if name is None:
        label = {"PRIMARY KEY": "pkey", "UNIQUE": "key", "CHECK": "check", "FOREIGN KEY": "fkey"}.get(kind)
        if not label:
            raise UnreadableRules(f"an unnamed {kind} rule on {table['name']}: {definition}")
        if kind == "PRIMARY KEY":
            second = ""
        elif kind == "CHECK":
            # Named after the one column it reads; after no column when it reads several.
            flat = mask(definition)[1].lower()
            read = {w for w in re.findall(r"(?<!::)\b([a-z_]\w*)\b(?!\s*\()", flat)}
            read &= {c["name"].lower() for c in table["columns"]}
            second = read.pop() if len(read) == 1 else ""
        else:
            second = "_".join(columns)
        name, n = automatic_name(table["name"], second, label), 0
        while name in table["rules"]:
            n += 1
            name = automatic_name(table["name"], second, f"{label}{n}")
    name = name[:63]
    # A guarded ADD under a standing name leaves the old rule in the database.
    if name in table["rules"]:
        raise UnreadableRules(f"the rule {name} is added to {table['name']} while one of that name stands")
    table["rules"][name] = definition
    # PostgreSQL makes every column of a primary key NOT NULL.
    if kind == "PRIMARY KEY":
        for column in table["columns"]:
            if column["name"] in columns:
                column["nullable"] = "No"


def create_table(name: str, body: str) -> dict:
    table = {"name": name, "columns": [], "rules": {}}
    rules = []
    for item in split_top_level(body):
        upper = item.upper()
        if re.match(r"(CONSTRAINT|PRIMARY\s+KEY|FOREIGN\s+KEY|UNIQUE|CHECK|EXCLUDE)\b", upper):
            rules.append(table_rule(name, item))
        elif upper.startswith("LIKE "):
            raise UnreadableRules(f"cannot read a part of table {name}: {item}")
        else:
            column, own = parse_column(item)
            table["columns"].append(column)
            rules += own
    # Listed in the order PostgreSQL makes them (CHECK, keys, foreign keys); no name depends on it.
    order = {"CHECK": 0, "PRIMARY KEY": 1, "UNIQUE": 2, "EXCLUDE": 2, "FOREIGN KEY": 3}
    for rule in sorted(rules, key=lambda r: order[r[0]]):
        add_rule(table, rule)
    return table


def alter_column(table: dict, action: str) -> None:
    m = re.fullmatch(r"ALTER\s+COLUMN\s+(\w+)\s+(SET|DROP)\s+(NOT\s+NULL|DEFAULT)\b\s*(.*)", action, re.I)
    # SET DEFAULT takes a value; the three other forms take nothing.
    if not m or bool(m[4]) != (m[2].upper() == "SET" and m[3].upper() == "DEFAULT"):
        raise UnreadableRules(f"cannot read a column change on {table['name']}: {action}")
    column = next((c for c in table["columns"] if c["name"] == m[1]), None)
    if column is None:
        raise UnreadableRules(f"{table['name']} has no column {m[1]} to change")
    if m[3].upper() == "DEFAULT":
        column["default"] = m[4]
    else:
        column["nullable"] = "No" if m[2].upper() == "SET" else "Yes"


def alter_table(table: dict, actions: str) -> None:
    for action in split_top_level(actions):
        column = re.match(r"ADD\s+COLUMN\s+(IF\s+NOT\s+EXISTS\s+)?", action, re.I)
        drop = re.fullmatch(r"DROP\s+CONSTRAINT\s+(IF\s+EXISTS\s+)?(\w+)(?:\s+(?:CASCADE|RESTRICT))?", action, re.I)
        if column:
            new, rules = parse_column(action[column.end():])
            if new["name"] not in {c["name"] for c in table["columns"]}:
                table["columns"].append(new)
                for rule in rules:
                    add_rule(table, rule)
            elif not column[1]:
                raise UnreadableRules(f"a column is added twice to {table['name']}: {action}")
        elif drop:
            if table["rules"].pop(drop[2].lower()[:63], None) is None and not drop[1]:
                raise UnreadableRules(f"{table['name']} has no rule {drop[2]} to drop")
        elif re.match(r"ADD\s", action, re.I):
            add_rule(table, table_rule(table["name"], action[3:].strip()))
        elif re.match(r"ALTER\s+COLUMN\s", action, re.I):
            alter_column(table, action)
        else:
            raise UnreadableRules(f"cannot read an action on {table['name']}: {action}")


RULES_BEGIN = "-- S157-DATED-ROW-RULES-SEGMENT-BEGIN"
RULES_END = "-- S157-DATED-ROW-RULES-SEGMENT-END"
SQL_STRING = r"'(?:[^']|'')*'(?!')"


class UnreadableRules(Exception):
    """init.sql holds something that cannot be read in full, so the doc would be wrong."""


def sql_unquote(literal: str) -> str:
    return literal[1:-1].replace("''", "'")


def parse_dated_row_rules(sql: str) -> list[tuple[str, str]]:
    """Return [(table, constraint)] for the rules that init.sql adds in its dated-row segment.

    Those rules are built at run time from a VALUES list, so no other parser here sees them.
    The whole segment must match the shape below: whatever does not raises, because a rule
    left out of the doc would still pass --check.
    """
    lines = [l.strip() for l in sql.splitlines()]
    begins, ends = lines.count(RULES_BEGIN), lines.count(RULES_END)
    if begins == 0 and ends == 0:
        segment, rest = "", lines
    elif begins == 1 and ends == 1 and lines.index(RULES_BEGIN) < lines.index(RULES_END):
        b, e = lines.index(RULES_BEGIN), lines.index(RULES_END)
        segment, rest = "\n".join(lines[b + 1:e]), lines[:b] + lines[e + 1:]
    else:
        raise UnreadableRules("the BEGIN and END markers must each occur once, in that order")

    outside = mask("\n".join(rest))[0]
    if re.search(r"ADD\s+CONSTRAINT\s+\S+\s+EXCLUDE\b", outside, re.I):
        raise UnreadableRules("an EXCLUDE rule is added outside the segment")
    if not segment:
        return []

    text = collapse(mask(segment)[0])
    row = rf"\(\s*{SQL_STRING}(?:\s*,\s*{SQL_STRING})*\s*\)"
    shape = re.fullmatch(
        r"CREATE EXTENSION IF NOT EXISTS btree_gist; DO \$\$ DECLARE r RECORD; BEGIN "
        rf"FOR r IN SELECT \* FROM \(VALUES (?P<rows>{row}(?:\s*,\s*{row})*) \) AS t\((?P<cols>[\w, ]+)\) "
        r"LOOP (?P<loop>.+) END LOOP; (?P<single>.+) END \$\$;", text)
    if not shape:
        raise UnreadableRules("the segment does not have the expected shape")

    cols = [c.strip() for c in shape["cols"].split(",")]
    rows = []
    for r in re.findall(row, shape["rows"]):
        values = [sql_unquote(v) for v in re.findall(SQL_STRING, r)]
        if len(values) != len(cols):
            raise UnreadableRules(f"a row has {len(values)} values for {len(cols)} columns: {r}")
        rows.append(dict(zip(cols, values)))

    def blocks(body: str, pattern: str) -> list[re.Match]:
        """Split body into guarded statements, with nothing left over."""
        found, pos = [], 0
        while pos < len(body):
            m = re.compile(pattern).match(body, pos)
            if not m:
                raise UnreadableRules(f"cannot read: {body[pos:pos + 120]}")
            found.append(m)
            pos = m.end()
        return found

    in_loop = blocks(shape["loop"],
        r"IF NOT EXISTS \(SELECT 1 FROM pg_constraint WHERE conrelid = r\.table_name::regclass "
        rf"AND conname = r\.table_name \|\| (?P<suffix>{SQL_STRING})\) THEN "
        rf"EXECUTE format\( ?(?P<fmt>{SQL_STRING}), (?P<args>[^;]+)\); END IF; ?")
    single = blocks(shape["single"],
        r"IF NOT EXISTS \(SELECT 1 FROM pg_constraint WHERE conrelid = '(?P<table>\w+)'::regclass "
        r"AND conname = '(?P<name>\w+)'\) THEN "
        r"(?P<ddl>ALTER TABLE [^;]+); END IF; ?")

    def constraint(ddl: str, table: str, name: str) -> tuple[str, str]:
        m = re.fullmatch(r"ALTER TABLE (\w+) ADD (CONSTRAINT (\w+) (?:CHECK|EXCLUDE) .+)", collapse(ddl))
        if not m or (m[1], m[3]) != (table, name):
            raise UnreadableRules(f"the guard for {name} on {table} does not fit its statement: {ddl}")
        return table, m[2]

    rules = []
    for r in rows:
        table = r.get("table_name", "")
        for b in in_loop:
            name = table + sql_unquote(b["suffix"])
            args = []
            for a in b["args"].split(","):
                m = re.fullmatch(rf"\s*r\.(\w+)(?: \|\| ({SQL_STRING}))?\s*", a)
                if not m or m[1] not in r:
                    raise UnreadableRules(f"cannot read the format argument: {a.strip()}")
                args.append(r[m[1]] + (sql_unquote(m[2]) if m[2] else ""))
            parts = re.split(r"%[Is]", sql_unquote(b["fmt"]))
            if len(parts) != len(args) + 1 or any("%" in p for p in parts):
                raise UnreadableRules(f"the format text and its arguments do not fit: {b['fmt']}")
            ddl = parts[0] + "".join(a + p for a, p in zip(args, parts[1:]))
            rules.append(constraint(ddl, table, name))
    rules += [constraint(b["ddl"], b["table"], b["name"]) for b in single]
    return rules


def read_schema(sql: str) -> tuple[list[dict], dict[str, list[str]]]:
    """Return (tables, indexes by table) as a new database holds them after `sql`."""
    segment_rules = parse_dated_row_rules(sql)
    clean, flat = mask(sql)
    begin = re.search(rf"^[ \t]*{RULES_BEGIN}[ \t\r]*$", sql, re.M)
    end = re.search(rf"^[ \t]*{RULES_END}[ \t\r]*$", sql, re.M)
    # The segment's rules are built at run time: they are taken from parse_dated_row_rules,
    # at the segment's place in the file, and its statements are not read a second time.
    skip = (begin.start(), end.end()) if begin else (len(sql), len(sql))
    events = [(m.start(), m) for m in STATEMENT.finditer(flat) if not skip[0] <= m.start() < skip[1]]
    if begin:
        events.append((skip[0], None))
    tables: dict[str, dict] = {}
    indexes: dict[str, tuple[str, str]] = {}

    for start, m in sorted(events, key=lambda e: e[0]):
        if m is None:
            for name, rule in segment_rules:
                if name not in tables:
                    raise UnreadableRules(f"a rule names a table that init.sql does not create: {name}")
                add_rule(tables[name], table_rule(name, rule))
            continue
        semicolon = flat.find(";", start)
        stop = len(flat) if semicolon < 0 else semicolon
        text, plain = clean[start:stop], flat[start:stop]
        verb = " ".join(m[0].upper().split())
        if verb == "ALTER INDEX":
            raise UnreadableRules(f"cannot read a change to an index: {' '.join(text.split())}")
        elif verb == "DO":
            raise UnreadableRules(f"cannot read a DO block in single quotes: {' '.join(text.split())[:120]}")
        elif verb == "EXECUTE":
            # What it runs may be anything, also a text that cannot be seen here. None is read,
            # so every one stops, apart from S157's (skipped above).
            raise UnreadableRules("an EXECUTE it does not read (a trigger, a grant, or SQL built at "
                                  f"run time): {' '.join(text.split())}")
        elif verb.endswith("TABLE") and verb.startswith("CREATE"):
            head = re.match(r"CREATE\s+TABLE\s+(IF\s+NOT\s+EXISTS\s+)?(\w+)\s*\(", plain, re.I)
            if not head:
                raise UnreadableRules(f"cannot read: {' '.join(text.split())[:120]}")
            body = text[head.end():closing(plain, head.end() - 1)]
            if head[2] not in tables:
                tables[head[2]] = create_table(head[2], body)
        elif verb == "ALTER TABLE":
            head = re.match(r"ALTER\s+TABLE\s+(IF\s+EXISTS\s+)?(\w+)\s+", plain, re.I)
            if not head or (head[2] not in tables and not head[1]):
                raise UnreadableRules(f"cannot read, or the table is unknown: {' '.join(text.split())[:120]}")
            if head[2] in tables:
                alter_table(tables[head[2]], text[head.end():])
        elif verb.startswith("DROP"):
            head = re.match(r"DROP\s+(?:TABLE|INDEX)\s+(?:IF\s+EXISTS\s+)?(\w+)(?:\s+CASCADE)?\s*$", plain, re.I)
            if not head:
                raise UnreadableRules(f"cannot read: {' '.join(text.split())[:120]}")
            if verb == "DROP INDEX":
                indexes.pop(head[1], None)
            else:
                tables.pop(head[1], None)
                indexes = {k: v for k, v in indexes.items() if v[0] != head[1]}
        else:
            head = re.match(
                r"CREATE\s+(UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+EXISTS\s+)?(\w+)\s+ON\s+(\w+)\s*(?:USING\s+\w+\s*)?\(",
                plain, re.I)
            if not head:
                raise UnreadableRules(f"cannot read the index: {' '.join(text.split())[:120]}")
            last = closing(plain, head.end() - 1)
            rest = collapse(text[last + 1:])
            if rest and not re.match(r"(NULLS\s+(NOT\s+)?DISTINCT\b\s*)?(WHERE\s|$)", rest, re.I):
                raise UnreadableRules(f"cannot read the index {head[2]} after its columns: {rest}")
            label = f"`{head[2]}`{' (UNIQUE)' if head[1] else ''} on ({collapse(text[head.end():last])})"
            if rest:
                label += f" {rest}"
            indexes.setdefault(head[2], (head[3], label))

    by_table: dict[str, list[str]] = {}
    for table, label in indexes.values():
        by_table.setdefault(table, []).append(label)
    return list(tables.values()), by_table


def md_escape(s: str) -> str:
    return s.replace("|", "\\|")


def render(tables: list[dict], indexes: dict[str, list[str]]) -> str:
    primary = [t for t in tables if not t["name"].endswith("_audit")]
    audit = [t for t in tables if t["name"].endswith("_audit")]
    out = []
    out.append("# StatsTid Database Schema")
    out.append("")
    out.append("> **GENERATED FILE — do not edit by hand.**")
    out.append("> Produced by `tools/generate_db_schema.py` from `docker/postgres/init.sql`.")
    out.append("> Update the schema in `init.sql`, then run `python tools/generate_db_schema.py`.")
    out.append("> CI fails (`tools/check_docs.py`) if this file drifts from init.sql.")
    out.append("")
    out.append(f"**Total: {len(tables)} tables** "
               f"({len(primary)} primary, {len(audit)} audit).")
    out.append("")
    out.append("---")
    out.append("")
    for t in tables:
        out.append(f"## {t['name']}")
        out.append("")
        out.append("| Column | Type | Null | Key | Default |")
        out.append("|--------|------|------|-----|---------|")
        for c in t["columns"]:
            out.append(
                f"| {md_escape(c['name'])} | {md_escape(c['type'])} | {c['nullable']} "
                f"| {md_escape(c['key'])} | {md_escape(c['default'])} |"
            )
        out.append("")
        if t["rules"]:
            out.append("**Constraints:**")
            for name, definition in t["rules"].items():
                out.append(f"- {md_escape(f'CONSTRAINT {name} {definition}')}")
            out.append("")
        if indexes.get(t["name"]):
            out.append("**Indexes:**")
            for ix in indexes[t["name"]]:
                out.append(f"- {ix}")
            out.append("")
    out.append("---")
    out.append("")
    out.append("## Table Summary")
    out.append("")
    out.append("| # | Table | Audit? |")
    out.append("|---|-------|--------|")
    for n, t in enumerate(tables, 1):
        out.append(f"| {n} | {t['name']} | {'audit' if t['name'].endswith('_audit') else '--'} |")
    out.append("")
    for line in out:
        if "\n" in line or "\r" in line:
            raise UnreadableRules(f"cannot print a line break inside quoted text: {line!r}")
    return "\n".join(out) + "\n"


# Prepared SQL for --selftest: the shapes the reader must get right.
SELFTEST_SQL = """
CREATE TABLE IF NOT EXISTS periods (
    period_id UUID PRIMARY KEY,
    status    TEXT NOT NULL DEFAULT 'DRAFT' CHECK (status IN ('DRAFT', 'SENT')), -- a ) in a comment
    note      TEXT NOT NULL DEFAULT '); --' CONSTRAINT periods_note_rule CHECK (note <> ''),
    low       INT  DEFAULT 0,
    high      INT  CHECK (high > low),
    CHECK (low < high),
    CHECK (low >= 0),
    UNIQUE (low, high)
);
CREATE TABLE IF NOT EXISTS maps (
    mapping_id UUID NOT NULL,
    code       TEXT NOT NULL REFERENCES periods(period_id),
    PRIMARY KEY (mapping_id)
);
CREATE TABLE IF NOT EXISTS entitlement_configurations_for_a_long_name (
    entitlement_type TEXT NOT NULL,
    agreement_code   TEXT NOT NULL,
    ok_version       TEXT NOT NULL,
    UNIQUE (entitlement_type, agreement_code, ok_version)
);
CREATE UNIQUE INDEX IF NOT EXISTS idx_long
    ON periods (note, COALESCE(low, '0'), lower(status)) WHERE low IS NULL;
CREATE UNIQUE INDEX IF NOT EXISTS idx_long ON periods (note);
CREATE UNIQUE INDEX IF NOT EXISTS idx_nulls ON periods (low, high) NULLS NOT DISTINCT WHERE low > 0;
DO $$
BEGIN
    ALTER TABLE periods DROP CONSTRAINT IF EXISTS periods_status_check;
    ALTER TABLE periods ADD CONSTRAINT periods_status_check
        CHECK (status IN ('DRAFT', 'SENT', 'DONE'));
END $$;
ALTER TABLE periods DROP CONSTRAINT IF EXISTS periods_note_rule;
ALTER TABLE maps DROP CONSTRAINT IF EXISTS maps_pkey;
ALTER TABLE maps ADD CONSTRAINT maps_pkey PRIMARY KEY (mapping_id);
ALTER TABLE periods
    ADD COLUMN IF NOT EXISTS mode TEXT CHECK (mode IN ('A', 'B')),
    ADD COLUMN IF NOT EXISTS status TEXT CHECK (status = 'ignored');
ALTER TABLE periods ALTER COLUMN low SET NOT NULL, ALTER COLUMN low SET DEFAULT 5;
ALTER TABLE periods ALTER COLUMN status DROP NOT NULL, ALTER COLUMN status DROP DEFAULT;
ALTER TABLE periods ADD CONSTRAINT periods_a_given_name_that_is_longer_than_the_sixty_three_characters_kept CHECK (low < 9);
CREATE TABLE gone (a INT);
CREATE INDEX idx_gone ON gone (a);
DROP TABLE IF EXISTS gone;
CREATE TABLE gone (b INT);
CREATE INDEX idx_dropped ON periods (high);
DROP INDEX IF EXISTS idx_dropped;
CREATE TABLE keyed (k1 INT, PRIMARY KEY (k1));
CREATE TABLE keyed_later (k2 INT);
ALTER TABLE keyed_later ADD CONSTRAINT keyed_later_pkey PRIMARY KEY (k2);
CREATE TABLE quoted (
    a TEXT DEFAULT 'A  B' CHECK (a <> 'C  D'),
    b TEXT DEFAULT $q$E  -- F,  ); G$q$,
    c TEXT,
    CHECK (c   <>   "H  I")
);
ALTER TABLE quoted ADD CONSTRAINT quoted_added CHECK (c <> 'J\t K');
ALTER TABLE quoted ALTER COLUMN c SET DEFAULT   'L  M';
CREATE INDEX idx_quoted ON quoted (COALESCE(a,   'N  O')) WHERE a <> 'P  Q';
"""

# DO blocks whose dollar quote stands far from its DO, behind comments.
GAP = " " * 30 + "--" + "x" * 223 + "\n"
SELFTEST_SQL += "".join(
    f"DO{between}$$ BEGIN ALTER TABLE keyed ADD CONSTRAINT {name} CHECK (k1 <> {n}); END $$;\n"
    for n, (name, between) in enumerate((("keyed_far", GAP), ("keyed_language", f"{GAP}LANGUAGE{GAP}plpgsql{GAP}"),
                                         ("keyed_quoted_language", " LANGUAGE 'plpgsql' /* */ "))))

# A dated-row segment in S157's shape whose rows name a table that nothing creates.
SELFTEST_SEGMENT = f"""
{RULES_BEGIN}
CREATE EXTENSION IF NOT EXISTS btree_gist;
DO $$ DECLARE r RECORD; BEGIN
FOR r IN SELECT * FROM (VALUES ('nowhere') ) AS t(table_name) LOOP
IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = r.table_name::regclass AND conname = r.table_name || '_c') THEN
EXECUTE format('ALTER TABLE %I ADD CONSTRAINT %I CHECK (true)', r.table_name, r.table_name || '_c'); END IF;
END LOOP;
IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conrelid = 'nowhere'::regclass AND conname = 'n') THEN
ALTER TABLE nowhere ADD CONSTRAINT n CHECK (true); END IF;
END $$;
{RULES_END}
"""

def faulty_segment(old: str, new: str) -> str:
    return SELFTEST_SEGMENT.replace(old, new)


# (case, SQL added to SELFTEST_SQL, what the message must say): one for each way the reader stops.
SELFTEST_STOPS = (
    ("an open quote", "SELECT 'odd;", "not closed: 'odd"),
    ("an open comment", "/* odd", "not closed: /* odd"),
    ("an open bracket", "CREATE TABLE odd (a INT;", "a bracket is not closed"),
    ("an unreadable column", 'CREATE TABLE odd ("a b" INT);', "cannot read the column"),
    ("a generated column", "CREATE TABLE odd (a INT GENERATED ALWAYS AS (1) STORED);", "cannot show GENERATED"),
    ("a collation", 'CREATE TABLE odd (a TEXT COLLATE "C");', "cannot show COLLATE"),
    ("an added rule it cannot read", "ALTER TABLE periods ADD CONSTRAINT odd_rule UNIQUE USING INDEX idx_long;",
     "cannot read a rule added to periods: CONSTRAINT odd_rule"),
    ("an unnamed EXCLUDE rule", "ALTER TABLE periods ADD EXCLUDE USING gist (low WITH =);", "an unnamed EXCLUDE rule"),
    ("a rule added under a standing name", "ALTER TABLE periods ADD CONSTRAINT periods_status_check CHECK (true);",
     "the rule periods_status_check is added"),
    ("LIKE in a table", "CREATE TABLE odd (LIKE periods);", "cannot read a part of table odd"),
    ("a column added twice", "ALTER TABLE periods ADD COLUMN low INT;", "a column is added twice"),
    ("a drop of a missing rule", "ALTER TABLE periods DROP CONSTRAINT odd_rule;", "has no rule odd_rule"),
    ("an action it cannot read", "ALTER TABLE periods RENAME CONSTRAINT periods_status_check TO odd_rule;",
     "cannot read an action on periods"),
    ("a new column type", "ALTER TABLE periods ALTER COLUMN low TYPE BIGINT;", "cannot read a column change"),
    ("SET DEFAULT without a value", "ALTER TABLE periods ALTER COLUMN low SET DEFAULT;", "cannot read a column change"),
    ("a change to a missing column", "ALTER TABLE periods ALTER COLUMN odd SET NOT NULL;", "has no column odd"),
    ("a change to an index", "ALTER INDEX idx_long RENAME TO odd;", "a change to an index"),
    ("a rule built at run time", "DO $$ BEGIN EXECUTE format('ALTER TABLE %I ADD CHECK (true)', 'periods'); END $$;",
     "an EXECUTE it does not read"),
    ("a table built at run time", "DO $$ BEGIN EXECUTE 'CREATE TABLE hidden (a INT)'; END $$;", "an EXECUTE it does not read"),
    ("a variable run at run time", "DO $$ BEGIN EXECUTE statement_text; END $$;", "an EXECUTE it does not read"),
    ("a format text run at run time", "DO $$ BEGIN EXECUTE format(template, 'periods'); END $$;",
     "an EXECUTE it does not read"),
    ("a trigger", "CREATE TRIGGER t BEFORE INSERT ON periods FOR EACH ROW EXECUTE FUNCTION f();",
     "an EXECUTE it does not read (a trigger, a grant, or SQL built at run time)"),
    ("a grant", "GRANT EXECUTE ON FUNCTION f() TO someone;",
     "an EXECUTE it does not read (a trigger, a grant, or SQL built at run time)"),
    ("a single-quoted DO block", "DO 'BEGIN ALTER TABLE periods ADD CHECK (low < 1); END';", "a DO block in single quotes"),
    ("a single-quoted DO block with a language", "DO LANGUAGE plpgsql E'BEGIN NULL; END';", "a DO block in single quotes"),
    ("a line break in a printed default", "CREATE TABLE odd (a TEXT DEFAULT 'b\nc');", "a line break inside quoted text"),
    ("a line break in a printed index", "CREATE INDEX odd ON periods (note) WHERE note <> 'b\nc';",
     "a line break inside quoted text"),
    ("an open dollar quote", "SELECT $q$odd;", "not closed: $q$odd"),
    ("a table made another way", "CREATE TABLE odd AS SELECT 1;", "cannot read: CREATE TABLE odd"),
    ("a change to an unknown table", "ALTER TABLE odd ADD CHECK (true);", "the table is unknown"),
    ("a drop it cannot read", "DROP TABLE periods, maps;", "cannot read: DROP TABLE"),
    ("an index it cannot read", "CREATE INDEX ON periods (low);", "cannot read the index: CREATE INDEX"),
    ("more after an index's columns", "CREATE INDEX odd ON periods (low) INCLUDE (high);", "after its columns"),
    ("a segment rule on a missing table", SELFTEST_SEGMENT, "does not create: nowhere"),
    ("a marker twice", SELFTEST_SEGMENT + RULES_BEGIN, "must each occur once"),
    ("an EXCLUDE rule added outside the segment",
     "ALTER TABLE periods ADD CONSTRAINT odd EXCLUDE USING gist (low WITH =);", "added outside the segment"),
    ("a segment of another shape", faulty_segment("btree_gist", "other"), "does not have the expected shape"),
    ("a segment row with a missing value", faulty_segment("t(table_name)", "t(table_name, extra)"),
     "a row has 1 values for 2 columns"),
    ("an extra statement in the segment's loop", faulty_segment("END LOOP;", "RAISE NOTICE 'x'; END LOOP;"),
     "cannot read: RAISE NOTICE 'x'"),
    ("an extra statement after the segment's loop", faulty_segment("END $$;", "RAISE NOTICE 'y'; END $$;"),
     "cannot read: RAISE NOTICE 'y'"),
    ("a segment guard naming another rule", faulty_segment("conname = 'n'", "conname = 'm'"),
     "the guard for m on nowhere"),
    ("a format argument it cannot read", faulty_segment("r.table_name || '_c'); END IF", "lower(r.table_name)); END IF"),
     "cannot read the format argument"),
    ("a format text with one argument too few", faulty_segment(", r.table_name || '_c'); END IF", "); END IF"),
     "its arguments do not fit"),
)


def selftest(build) -> list[str]:
    """Run the cases against `build` (SQL -> document) and return the names of those that fail."""
    failed = []

    def expect(name: str, ok: bool) -> None:
        print(f"{'pass' if ok else 'FAIL'}: {name}")
        if not ok:
            failed.append(name)

    lines = build(SELFTEST_SQL).splitlines()
    rules = [l[len("- CONSTRAINT "):] for l in lines if l.startswith("- CONSTRAINT ")]

    def only(name: str, definition: str) -> bool:
        return [r for r in rules if r.split()[0] == name] == [f"{name} {definition}"]

    def absent(*words: str) -> bool:
        return not any(w in l for l in lines for w in words)

    expect("a rule removed and added again shows once, with its last text",
           only("periods_status_check", "CHECK (status IN ('DRAFT', 'SENT', 'DONE'))")
           and absent("('DRAFT', 'SENT'))"))
    expect("a column's rule dropped by name is gone", bool(rules) and absent("periods_note_rule"))
    expect("a column's rule on an added column is printed", only("periods_mode_check", "CHECK (mode IN ('A', 'B'))"))
    expect("ADD COLUMN IF NOT EXISTS on an existing column adds nothing", absent("ignored"))
    expect("a key written for the table shows once",
           only("maps_pkey", "PRIMARY KEY (mapping_id)") and sum("PRIMARY KEY (mapping_id)" in l for l in lines) == 1)
    expect("a check over two columns is named after the table", only("periods_check", "CHECK (high > low)"))
    expect("a second one with the same name is numbered", only("periods_check1", "CHECK (low < high)"))
    expect("a check over one column is named after it", only("periods_low_check", "CHECK (low >= 0)"))
    expect("a unique rule gets its name", only("periods_low_high_key", "UNIQUE (low, high)"))
    expect("a foreign key gets its name",
           only("maps_code_fkey", "FOREIGN KEY (code) REFERENCES periods(period_id)"))
    expect("a long name is cut as PostgreSQL cuts it",
           any(r.split()[0] == "entitlement_configurations_fo_entitlement_type_agreement_co_key" for r in rules))
    expect("a default ends before CONSTRAINT, and quotes hide brackets and comments",
           "| note | TEXT | No |  | '); --' |" in lines)
    expect("a long index expression is whole",
           "- `idx_long` (UNIQUE) on (note, COALESCE(low, '0'), lower(status)) WHERE low IS NULL" in lines)
    expect("NULLS NOT DISTINCT stays on its index",
           "- `idx_nulls` (UNIQUE) on (low, high) NULLS NOT DISTINCT WHERE low > 0" in lines)
    expect("SET NOT NULL and SET DEFAULT reach the column", "| low | INT | No |  | 5 |" in lines)
    expect("DROP NOT NULL and DROP DEFAULT reach the column", "| status | TEXT | Yes |  |  |" in lines)
    expect("a given name over 63 characters is cut",
           only("periods_a_given_name_that_is_longer_than_the_sixty_three_charac", "CHECK (low < 9)"))
    expect("a dropped table is gone with its index", "| b | INT | Yes |  |  |" in lines and absent("idx_gone"))
    expect("a dropped index is gone", "## periods" in lines and absent("idx_dropped"))
    expect("a column of a key written for the table is not null", "| k1 | INT | No |  |  |" in lines)
    expect("a column of an added key is not null", "| k2 | INT | No |  |  |" in lines)
    expect("quoted text in a default is kept", "| a | TEXT | Yes |  | 'A  B' |" in lines)
    expect("dollar-quoted text is kept", "| b | TEXT | Yes |  | $q$E  -- F,  ); G$q$ |" in lines)
    expect("quoted text in a column rule is kept", only("quoted_a_check", "CHECK (a <> 'C  D')"))
    expect("a double-quoted name is kept, and spaces outside it are collapsed",
           any(r.endswith('CHECK (c <> "H  I")') for r in rules))
    expect("quoted text in an added rule is kept", only("quoted_added", "CHECK (c <> 'J\t K')"))
    expect("quoted text in a changed default is kept", "| c | TEXT | Yes |  | 'L  M' |" in lines)
    expect("quoted text in an index is kept",
           "- `idx_quoted` on (COALESCE(a, 'N  O')) WHERE a <> 'P  Q'" in lines)
    segment = build(SELFTEST_SQL + faulty_segment("'nowhere'", "'periods'").replace(
        "ADD CONSTRAINT n CHECK (true)", "ADD CONSTRAINT n CHECK (note <> 'R  S\tT')").replace("nowhere", "periods"))
    expect("quoted text in a segment rule is kept",
           "- CONSTRAINT n CHECK (note <> 'R  S\tT')" in segment.splitlines())
    for n, name in enumerate(("keyed_far", "keyed_language", "keyed_quoted_language")):
        expect(f"the DO block of {name} is read", only(name, f"CHECK (k1 <> {n})"))
    expect("an index created twice shows once", sum(l.startswith("- `idx_long`") for l in lines) == 1)
    for label, statement, said in SELFTEST_STOPS:
        try:
            build(SELFTEST_SQL + statement + "\n")
            message = ""
        except Exception as ex:
            message = str(ex)
        expect(f"{label} stops it", said in message)
    return failed


def build_document(sql: str) -> tuple[str, int]:
    """Return (document, number of tables)."""
    tables, indexes = read_schema(sql)
    return render(tables, indexes), len(tables)


def main() -> int:
    # A message quotes init.sql, which a Windows console may not be able to print.
    sys.stdout.reconfigure(errors="backslashreplace")
    if "--selftest" in sys.argv:
        failed = selftest(lambda sql: build_document(sql)[0])
        print(f"selftest: {len(failed)} failed")
        return 1 if failed else 0
    try:
        content, count = build_document(INIT_SQL.read_text(encoding="utf-8"))
    except UnreadableRules as ex:
        print(f"ERROR: init.sql: {ex}.")
        print("  Every rule must be in db-schema.md: write it in a shape that this tool reads,")
        print("  or teach it the new shape.")
        return 1
    check = "--check" in sys.argv
    if check:
        # Normalize newlines on both sides so the comparison is line-ending
        # agnostic (Windows autocrlf checkouts must not spuriously fail CI).
        current = ""
        if SCHEMA_DOC.exists():
            current = SCHEMA_DOC.read_text(encoding="utf-8").replace("\r\n", "\n")
        if current != content:
            print("db-schema.md is STALE vs init.sql.")
            print(f"  init.sql defines {count} tables; regenerate with:")
            print("  python tools/generate_db_schema.py")
            return 1
        print(f"db-schema.md is in sync ({count} tables).")
        return 0
    # Always write LF, regardless of platform, so committed output is stable.
    SCHEMA_DOC.write_text(content, encoding="utf-8", newline="\n")
    print(f"Wrote {SCHEMA_DOC.relative_to(REPO_ROOT)} ({count} tables).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
