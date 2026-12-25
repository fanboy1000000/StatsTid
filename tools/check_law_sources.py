#!/usr/bin/env python3
"""Check of the list of law sources (docs/references/legal-sources.md).

    python tools/check_law_sources.py             offline; also run by check_docs.py
    python tools/check_law_sources.py --online    `eli` rows: status and later texts at the site
    python tools/check_law_sources.py --selftest  prepared cases, no network, no files changed

--online exits 0 when everything answered and agrees, 1 when something differs from the
list, 2 when nothing differs but something was not answered (or the list cannot be read).
The status says nothing about later amendments, so those are asked for separately. That
lookup is not a documented interface of the site: anything unexpected is "not checked".
"""
from __future__ import annotations

import json
import queue
import re
import sys
import threading
import time
import urllib.request
from datetime import date
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
LIST_PATH = "docs/references/legal-sources.md"
ROOTS = ("docs/references", "docs/knowledge-base", "docs/ARCHITECTURE.md", "docs/SECURITY.md",
         "SYSTEM_TARGET.md", "src", "docker/postgres/init.sql")
HEADING = "## The sources"
COLUMNS = ["id", "text", "link", "check", "state", "status checked", "amendments checked",
           "our research"]
TOP_LINES = 20  # how far down a research dossier its file-level note may stand
STALE_DAYS = 90
AT_A_TIME, PER_REQUEST_SECONDS, TOTAL_SECONDS = 4, 20.0, 60.0

NEAR = 80  # how far round a number the pattern is tried; the longest form is about 40
WORK = [0]  # characters handed to the citation patterns, for the self-test
OFFICIAL_ID = re.compile(r"([A-Z][A-Z0-9]*)-(\d+)-(\d{4})")
CIRCULAR_ID = re.compile(r"MEDST-(\d+-\d{2})")  # a state circular: 043-19
SECOND_NAME = re.compile(r"\(=\s*([^)]*)\)")  # in the text cell: (= Medst. 022-26)
REFERENCES = "https://www.retsinformation.dk/api/document/{}/references/0"
# The words that name a type of text, short and long; matched without regard to case.
TYPE_WORDS = {
    "LBK": (r"lbk\.?", "lovbekendtgørelse(?:n)?"),
    "BEK": (r"bek\.?", "bekendtgørelse(?:n)?"),
    "LOV": (r"lov(?:en)?",),
    "CIR": (r"cir(?:1h)?\.?", "cirkulære(?:t)?"),
    "VEJ": (r"vej\.?", "vejledning(?:en)?"),
}
# One lookbehind each (they must be of fixed width): `nr.` after another type is another text.
AFTER_A_TYPE = "".join(
    rf"(?<!(?<!\w)(?i:{word}{end}) )"
    for word in ("lbk", "bek", "lov", "loven", "cir", "cir1h", "vej", "lovbekendtgørelse",
                 "lovbekendtgørelsen", "bekendtgørelse", "bekendtgørelsen", "cirkulære",
                 "cirkulæret", "vejledning", "vejledningen")
    for end in ("", r"\."))
ELI_ADDRESS = re.compile(r"https://www\.retsinformation\.dk/eli/(?:lta|retsinfo)/\d{4}/\d+(?!\d)")
ELI_PATH = re.compile(r"eli/(lta|retsinfo)/(\d{4})/(\d+)")
IN_FORCE = re.compile(r"in force")
REPLACED = re.compile(r"replaced by (\S+) on (\d{4}-\d{2}-\d{2})")
APPLIES = re.compile(r"applies to OK\d+(?:, ?OK\d+)*")
NOT_YET = re.compile(r"not in force until (\d{4}-\d{2}-\d{2})")


def is_date(text: str) -> bool:
    try:
        date.fromisoformat(text)
        return True
    except ValueError:
        return False


def leading_date(cell: str) -> date | None:
    m = re.match(r"\d{4}-\d{2}-\d{2}(?!\d)", cell)
    return date.fromisoformat(m.group(0)) if m and is_date(m.group(0)) else None


def parse_table(text: str) -> tuple[list[dict[str, str]], list[str]]:
    """Rows of the first table under HEADING, and what is wrong with them."""
    lines = text.split("\n")
    start = next((i for i, l in enumerate(lines) if l.strip() == HEADING), None)
    if start is None:
        return [], [f"{LIST_PATH}: no heading `{HEADING}`"]
    table: list[tuple[int, list[str]]] = []
    for n, line in enumerate(lines[start + 1:], start + 2):
        stripped = line.strip()
        if stripped.startswith("|"):
            cells = re.split(r"(?<!\\)\|", stripped.strip("|"))
            table.append((n, [c.strip() for c in cells]))
        elif table or stripped.startswith("## "):
            break
    if not table or [c.lower() for c in table[0][1]] != COLUMNS:
        return [], [f"{LIST_PATH}: the table under `{HEADING}` must have the columns "
                    + " | ".join(COLUMNS)]
    if len(table) <= 2:
        return [], [f"{LIST_PATH}: the table under `{HEADING}` has no rows"]

    rows: list[dict[str, str]] = []
    errors: list[str] = []
    seen: set[str] = set()
    for n, cells in table[2:]:
        where = f"{LIST_PATH}:{n}"
        if len(cells) != len(COLUMNS):
            errors.append(f"{where}: {len(cells)} cells, not {len(COLUMNS)}")
            continue
        row = dict(zip(COLUMNS, cells))
        for key in ("id", "check", "state"):
            row[key] = row[key].strip("`* ")
        rows.append(row)
        rid, check, state = row["id"], row["check"], row["state"]
        where = f"{where} ({rid})"
        if not rid or " " in rid:
            errors.append(f"{where}: the id must be one word")
        if rid in seen:
            errors.append(f"{where}: the id is used twice")
        seen.add(rid)
        row["second"] = []
        for name in SECOND_NAME.findall(row["text"]):
            other = second_id(name.strip("`* "))
            if other:
                row["second"].append(other)
            else:
                errors.append(f"{where}: the second name `{name}` is not understood")
        if not re.search(r"https?://", row["link"]):
            errors.append(f"{where}: no link")
        if check not in ("eli", "hand"):
            errors.append(f"{where}: check must be `eli` or `hand`")
        elif check == "eli" and not ELI_ADDRESS.search(row["link"]):
            errors.append(f"{where}: an `eli` row links to https://www.retsinformation.dk/eli/...")
        elif check == "eli":
            # A circular's own number (043-19) is not the site's: then its second name counts.
            named = (OFFICIAL_ID.fullmatch(rid) or next(
                filter(None, map(OFFICIAL_ID.fullmatch, row["second"])), None))
            link = ELI_PATH.search(ELI_ADDRESS.search(row["link"]).group(0))
            if named and (named[3], named[2]) != (link[2], link[3]):
                errors.append(f"{where}: the link is to {link[3]}/{link[2]}, "
                              f"not {named[2]}/{named[3]}")
        replaced, not_yet = REPLACED.fullmatch(state), NOT_YET.fullmatch(state)
        state_date = replaced.group(2) if replaced else not_yet.group(1) if not_yet else None
        if not (IN_FORCE.fullmatch(state) or APPLIES.fullmatch(state) or replaced or not_yet):
            errors.append(f"{where}: unknown state `{state}`")
        elif state_date and not is_date(state_date):
            errors.append(f"{where}: `{state_date}` is not a date")
        if not leading_date(row["status checked"]):
            errors.append(f"{where}: `status checked` must begin with a date")
        may_skip = row["amendments checked"] == "n/a" and (check == "hand" or replaced)
        if not leading_date(row["amendments checked"]) and not may_skip:
            errors.append(f"{where}: `amendments checked` must begin with a date "
                          "(`n/a` only for a `hand` or a replaced row)")
    for row in rows:
        m = REPLACED.fullmatch(row["state"])
        if m and m.group(1) not in seen:
            errors.append(f"{LIST_PATH} ({row['id']}): replaced by {m.group(1)}, which has no row")
    return rows, errors


def second_id(name: str) -> str | None:
    """`Medst. 022-26` -> MEDST-022-26, `CIR1H 9594/2026` -> CIR1H-9594-2026."""
    m = re.fullmatch(r"[Mm]edst\.? (\d+-\d{2})", name)
    if m:
        return f"MEDST-{m[1]}"
    m = re.fullmatch(r"([A-Z][A-Z0-9]*) (?:nr\.? )?(\d+)/(\d{4})", name)
    return f"{m[1]}-{m[2]}-{m[3]}" if m else None


def forms(row_id: str) -> re.Pattern[str]:
    """The ways a line can name the text with this id."""
    literal = rf"(?<![\w-]){re.escape(row_id)}(?![\w-])"
    circular = CIRCULAR_ID.fullmatch(row_id)
    if circular:
        # Also a file name in a link (/043-19.pdf), but no part of a longer number or word.
        return re.compile(rf"{literal}|(?<![\w-]){circular[1]}(?![\w-])")
    m = OFFICIAL_ID.fullmatch(row_id)
    if not m:
        return re.compile(literal)
    kind, number, year = m.groups()
    words = TYPE_WORDS.get("CIR" if kind.startswith("CIR") else kind, (re.escape(kind),))
    word = f"(?i:{'|'.join(words)})"
    register = "retsinfo" if kind.startswith("CIR") else "lta"
    # What may stand between `af`/`of` and the year: 12/02/, 29. juni, 20 February.
    day = r"(?:\d{1,2}(?:[./-]\d{1,2}[./-]|\.?\s+[^\W\d_]+\s+))?"
    other_year = rf"(?!/(?!{year})\d{{4}}|\s+(?:af|of)\s+{day}(?!{year})\d{{4}})"
    return re.compile("|".join([
        literal,
        rf"(?<![\w-]){word}[\s-]+(?:(?i:nr)\.?\s*)?{number}(?!\d){other_year}",
        # `nr. 230 of ... 2021` without a type; another type before `nr` is another text.
        rf"{AFTER_A_TYPE}(?<![\w-])(?i:nr)\.?\s*{number}"
        rf"(?:/|\s+(?:af|of)\s+{day}){year}(?!\d)",
        rf"(?<!\w){register}/{year}/{number}(?!\d)",
    ]))


def needle(row_id: str) -> str:
    """The plain text that every form of this id holds."""
    official, circular = OFFICIAL_ID.fullmatch(row_id), CIRCULAR_ID.fullmatch(row_id)
    return official[2] if official else circular[1] if circular else row_id


def cites(pattern: re.Pattern[str], needles: set[str], line: str) -> bool:
    """pattern.search(line), tried only near a needle: the whole pattern at every position of
    every file takes minutes."""
    for word in needles:
        at = line.find(word)
        while at >= 0:
            start, end = max(0, at - NEAR), at + len(word) + NEAR
            WORK[0] += min(end, len(line)) - start
            if pattern.search(line, start, end):
                return True
            at = line.find(word, at + 1)
    return False


def replacements(rows: list[dict[str, str]]) -> dict[str, list[str]]:
    """Replaced id -> the ids that follow it, to the end of the chain."""
    after = {r["id"]: m.group(1) for r in rows if (m := REPLACED.fullmatch(r["state"]))}
    chains = {}
    for old in after:
        chain, at = [], old
        while at in after and after[at] not in chain + [old]:
            at = after[at]
            chain.append(at)
        chains[old] = chain
    return chains


def is_dossier(path: str) -> bool:
    return re.fullmatch(r"docs/references/[^/]*-research\.md", path) is not None


def is_checked(path: str) -> bool:
    if path.startswith("src/"):
        return path.endswith(".cs") and not {"bin", "obj"} & set(path.split("/"))
    if path.startswith(("docs/references/", "docs/knowledge-base/")):
        return path.endswith(".md")
    return path in ROOTS


def line_findings(rows: list[dict[str, str]], files: dict[str, str]) -> list[tuple[str, int, str, str]]:
    """(path, line, replaced id, its replacement) for each line that names only the old text."""
    chains = replacements(rows)
    second = {r["id"]: r["second"] for r in rows}
    names = {i: [i, *second.get(i, [])] for old, chain in chains.items() for i in [old, *chain]}
    patterns = {i: (re.compile("|".join(forms(n).pattern for n in ns)), {needle(n) for n in ns})
                for i, ns in names.items()}
    # A guide's id has no number, so only a numbered text can be found stale.
    old_ids = [old for old in chains
               if OFFICIAL_ID.fullmatch(old) or CIRCULAR_ID.fullmatch(old)]
    found = []
    for path, text in sorted(files.items()):
        if path == LIST_PATH or not is_checked(path):
            continue
        lines = text.split("\n")
        for old in old_ids:
            if not any(word in text for word in patterns[old][1]):
                continue

            def names_old(line: str) -> bool:
                return cites(*patterns[old], line)

            def names_successor(line: str) -> bool:
                return any(cites(*patterns[new], line) for new in chains[old])
            if is_dossier(path) and any(names_old(l) and names_successor(l)
                                        for l in lines[:TOP_LINES]):
                continue
            found += [(path, n, old, chains[old][0]) for n, line in enumerate(lines, 1)
                      if names_old(line) and not names_successor(line)]
    return sorted(found)


def link_findings(rows: list[dict[str, str]], files: dict[str, str]) -> list[str]:
    known = {m.groups() for r in rows for m in ELI_PATH.finditer(r["link"])}
    return [f"{path}:{n}: {m.group(0)} has no row in {LIST_PATH}"
            for path, text in sorted(files.items()) if is_checked(path) and not is_dossier(path)
            for n, line in enumerate(text.split("\n"), 1)
            for m in ELI_PATH.finditer(line) if m.groups() not in known]


def offline(files: dict[str, str]) -> list[str]:
    if LIST_PATH not in files:
        return [f"{LIST_PATH} is missing: there is no list of law sources to check against"]
    rows, errors = parse_table(files[LIST_PATH])
    errors += [f"{path}:{n}: names {old}, replaced by {new}, without naming the new text"
               for path, n, old, new in line_findings(rows, files)]
    return errors + link_findings(rows, files)


def read_files(repo: Path = REPO) -> dict[str, str]:
    files = {}
    for root in ROOTS:
        base = repo / root
        for p in [base] if base.is_file() else base.rglob("*"):
            rel = p.relative_to(repo).as_posix()
            if is_checked(rel) and p.is_file():
                files[rel] = p.read_text(encoding="utf-8-sig", errors="replace")
    return files


def fetch(url: str) -> str:
    headers = {"User-Agent": "law-source-check"}
    if "/api/" in url:
        headers["Accept"] = "application/json"
    request = urllib.request.Request(url, headers=headers)
    with urllib.request.urlopen(request, timeout=PER_REQUEST_SECONDS) as response:
        return response.read(2_000_000).decode("utf-8", errors="replace")


def fetch_all(urls: dict[str, str], get=fetch, per_request: float = PER_REQUEST_SECONDS,
              total: float = TOTAL_SECONDS,
              whole: float | None = None) -> dict[str, tuple[str | None, str | None]]:
    """id -> (body, None) or (None, why not). A socket timeout bounds one read, not a whole
    answer, so the limits are kept here; a late worker is a daemon and is left behind."""
    results: dict[str, tuple[str | None, str | None]] = {}
    done: queue.Queue = queue.Queue()
    waiting = list(urls.items())
    running: dict[str, float] = {}

    def work(rid: str, url: str) -> None:
        try:
            done.put((rid, get(url), None))
        except Exception as e:  # noqa: BLE001 - any failure is "not answered"
            done.put((rid, None, f"{type(e).__name__}: {e}"[:120]))

    end = time.monotonic() + total
    while (waiting or running) and time.monotonic() < end:
        while waiting and len(running) < AT_A_TIME:
            rid, url = waiting.pop(0)
            running[rid] = time.monotonic() + per_request
            threading.Thread(target=work, args=(rid, url), daemon=True).start()
        try:
            wait = max(0.0, min(end, *running.values()) - time.monotonic())
            rid, body, why = done.get(timeout=wait)
            if running.pop(rid, None) is not None:
                results[rid] = (body, why)
        except queue.Empty:
            pass
        for rid, limit in list(running.items()):
            if time.monotonic() >= limit:
                del running[rid]
                results[rid] = (None, f"no answer in {per_request:g} s")
    for rid in urls:
        limit = total if whole is None else whole
        results.setdefault(rid, (None, f"the {limit:g} s for the whole run were used up"))
    return results


def judge(row: dict[str, str], body: str | None, why: str | None,
          today: date) -> tuple[str, str]:
    """("agrees" | "differs" | "not checked" | "by hand", detail) for one row."""
    not_yet = NOT_YET.fullmatch(row["state"])
    if not_yet and date.fromisoformat(not_yet.group(1)) < today:
        return "differs", f"`{row['state']}`, and that date has passed"
    if row["check"] != "eli":
        return "by hand", row["state"]
    if body is None:
        return "not checked", why or "no answer"
    status = re.search(r"<Status>\s*(Valid|Historic)\s*</Status>", body)
    if not status:
        return "not checked", "the answer holds no status that is known"
    mark = re.search(r"<DateOfHistoricMark>\s*([^<]*?)\s*</DateOfHistoricMark>", body)
    seen = status.group(1) + (f" since {mark.group(1)}" if mark else "")
    historic = status.group(1) == "Historic"
    if APPLIES.fullmatch(row["state"]):
        return "agrees", f"{seen}, fine for its period" if historic else seen
    expected = REPLACED.fullmatch(row["state"]) is not None
    if expected and historic:
        replaced = REPLACED.fullmatch(row["state"])
        return "agrees", (f"{seen}; the list says replaced on {replaced[2]} by {replaced[1]}, "
                          "which the site does not confirm")
    if historic == expected:
        return "agrees", seen
    return "differs", f"the list says `{row['state']}`, the site says {seen}"


def later_texts(row_id: str, body: str) -> list[dict] | None:
    """The documents that came after this one, or None when the answer cannot be trusted."""
    try:
        groups = {g["header"]: g["references"] for g in json.loads(body)["referenceGroups"]}
        later = [h for h in groups if h.startswith("Senere ændringer til ")]
        # Only acts and consolidated acts are answered with a consolidation group.
        wanted = ["Konsolideret ved"] if row_id.startswith(("LOV-", "LBK-")) else []
        if not later or any(w not in groups for w in wanted):
            return None
        found = [d for h in later + ["Konsolideret ved"] for d in groups.get(h, [])]
        return [{"name": str(d["shortName"]).strip(), "path": str(d["eliPath"]).strip("/"),
                 "date": str(d["offentliggoerelsesDato"])} for d in found]
    except (ValueError, KeyError, TypeError, AttributeError):
        return None


def is_named(document: dict, cell: str) -> bool:
    if re.search(re.escape(document["path"]) + r"(?!\d)", cell):
        return True
    path = ELI_PATH.search(document["path"])
    kind = document["name"].split(" ")[0]
    return bool(path) and forms(f"{kind}-{path[3]}-{path[2]}").search(cell) is not None


def old_checks(rows: list[dict[str, str]], today: date) -> list[str]:
    out = []
    for r in rows:
        for column in ("status checked", "amendments checked") if r["check"] == "hand" else ():
            when = leading_date(r[column])
            if when and (today - when).days > STALE_DAYS:
                out.append(f"{r['id']}: {column} {when.isoformat()}")
    return out


def online(list_text: str | None, get=fetch, today: date | None = None,
           per_request: float = PER_REQUEST_SECONDS,
           total: float = TOTAL_SECONDS) -> tuple[int, list[str]]:
    today = today or date.today()
    rows, errors = parse_table(list_text) if list_text is not None else (
        [], [f"{LIST_PATH} is missing"])
    if errors:
        return 2, ["not checked, the list cannot be read:"] + errors
    urls = {r["id"]: ELI_ADDRESS.search(r["link"]).group(0) + "/xml"
            for r in rows if r["check"] == "eli"}
    end = time.monotonic() + total
    answers = fetch_all(urls, get, per_request, total)
    verdicts = {r["id"]: judge(r, *answers.get(r["id"], (None, None)), today) for r in rows}

    # Later texts, for each answered row that the list does not already call replaced.
    ask, unasked = {}, {}
    for r in rows:
        body = answers.get(r["id"], (None, None))[0]
        status = re.search(r"<Status>\s*(Valid|Historic)\s*</Status>", body or "")
        if not status or REPLACED.fullmatch(r["state"]):
            continue
        number = re.search(r"<UniqueDocumentId>\s*(\d+)\s*</UniqueDocumentId>", body)
        if number:
            ask[r["id"]] = REFERENCES.format(number[1])
        else:
            unasked[r["id"]] = "the answer holds no document number"
    listed = fetch_all(ask, get, per_request, max(0.0, end - time.monotonic()), total)
    notes: dict[str, list[str]] = {}
    for r in rows:
        rid = r["id"]
        if rid not in ask and rid not in unasked:
            continue
        body, why = listed.get(rid, (None, unasked.get(rid)))
        later = None if body is None else later_texts(rid, body)
        verdict, detail = verdicts[rid]
        if later is None:
            if verdict != "differs":
                verdicts[rid] = ("not checked",
                                 f"{detail}; later texts: {why or 'the answer is not understood'}")
            continue
        historic = "<Status>Historic</Status>" in re.sub(r"\s", "", answers[rid][0])
        shown = later if historic else [d for d in later
                                        if not is_named(d, r["amendments checked"])]
        notes[rid] = [f"    {d['name']}, {d['date']}, https://www.retsinformation.dk/{d['path']}"
                      for d in shown]
        if shown and not historic:
            verdicts[rid] = ("differs", f"{detail}; later texts not named in `amendments checked`")
    out = [line for rid, (verdict, detail) in verdicts.items()
           for line in [f"{verdict:<11}  {rid}  {detail}", *notes.get(rid, [])]]
    for title, items in (
            ("differs from the list", [i for i, v in verdicts.items() if v[0] == "differs"]),
            ("not answered", [i for i, v in verdicts.items() if v[0] == "not checked"]),
            (f"checked more than {STALE_DAYS} days ago", old_checks(rows, today))):
        if items:
            out.append(f"{title}: " + ", ".join(items))
    out.append("checked for `eli` rows: the status and the later texts the site lists; "
               "`hand` rows are only as good as their date")
    states = {v for v, _ in verdicts.values()}
    return (1 if "differs" in states else 2 if "not checked" in states else 0), out


# --- self-test -------------------------------------------------------------------------

def _row(rid: str, state: str, check: str = "eli", status: str = "2026-12-01",
         amended: str = "2026-12-01", link: str | None = None) -> str:
    if link is None:
        m = OFFICIAL_ID.fullmatch(rid)
        register = "retsinfo" if rid.startswith("CIR") else "lta"
        link = (f"[x](https://www.retsinformation.dk/eli/{register}/{m[3]}/{m[2]})" if m
                else "https://example.org/guide.pdf")
    return f"| {rid} | name | {link} | {check} | {state} | {status} | {amended} | - |"


def _list(*rows: str) -> str:
    return "\n".join([HEADING, "", "| " + " | ".join(COLUMNS) + " |", "|---" * 8 + "|", *rows,
                      "", "## Other"])


def selftest() -> int:
    bad: list[str] = []

    def expect(name: str, got, want) -> None:
        if got != want:
            bad.append(f"{name}: got {got!r}, expected {want!r}")

    table = _list(
        _row("LBK-230-2021", "replaced by LBK-152-2024 on 2024-02-20", amended="n/a"),
        _row("LBK-152-2024", "in force"),
        _row("BEK-606-2026", "replaced by BEK-1017-2026 on 2026-11-27"),
        _row("BEK-1017-2026", "in force"),
        _row("LBK-1-2019", "replaced by LBK-2-2020 on 2020-01-01"),
        _row("LBK-2-2020", "replaced by LBK-3-2022 on 2022-01-01"),
        _row("LBK-3-2022", "in force"),
        _row("CIR1H-9298-2024", "applies to OK24, OK26"),
        _row("GUIDE-2019", "in force", "hand", amended="n/a"))

    def red(line: str, path: str = "docs/SECURITY.md") -> int:
        return len(offline({LIST_PATH: table, path: line}))

    expect("the prepared table is well formed", offline({LIST_PATH: table}), [])
    for form in ["LBK 230/2021", "LBK 230 § 8", "LBK 230", "LBK nr 230 af 12/02/2021",
                 "LBK nr. 230 of 12 February 2021", "nr. 230 of 12/02/2021", "nr 230 af 2021",
                 "see lta/2021/230", "BEK 606", "BEK nr. 606 af 29/06/2026",
                 "BEK nr. 606 of 29 June 2026", "BEK nr. 606 af 29. juni 2026"]:
        expect(f"stale line `{form}`", red(f"as {form} says"), 1)
    for other in ["SR-AC-230", "page 230", "§ 230", "606", "LBK 2301/2021", "LBK 230/2019",
                  "LBK nr 230 af 01/02/2019", "nr. 230 of 2019", "LOV nr. 230 af 01/02/2021",
                  "lta/2021/2301"]:
        expect(f"not the replaced text: `{other}`", red(f"as {other} says"), 0)
    for path in ["docs/references/a-research.md", "src/A/B.cs", "docker/postgres/init.sql",
                 "SYSTEM_TARGET.md", "docs/knowledge-base/decisions/A.md", "docs/ARCHITECTURE.md"]:
        expect(f"checked place {path}", red("LBK 230/2021", path), 1)
    for path in ["docs/sprints/SPRINT-1.md", "docs/QUALITY.md", "src/A/obj/B.cs", "src/A/b.json"]:
        expect(f"unchecked place {path}", red("LBK 230/2021", path), 0)
    expect("the bracket", red("LBK 230/2021 [S159: now LBK 152/2024]"), 0)
    expect("another text is no bracket", red("LBK 230/2021 and BEK 1017/2026"), 1)
    expect("chain, the end", red("LBK 1/2019, now LBK 3/2022"), 0)
    expect("chain, the middle also needs the end", red("LBK 1/2019, now LBK 2/2020"), 1)
    expect("applies to is never stale", red("CIR 9298/2024"), 0)

    circulars = _list(
        _row("MEDST-043-19", "replaced by MEDST-022-26 on 2026-06-18", "hand", amended="n/a"),
        _row("MEDST-022-26", "in force", "hand").replace("| name |", "| x (= CIR1H 9594/2026) |"),
        _row("CIR1H-9551-2021", "replaced by MEDST-022-26 on 2026-06-18", "hand",
             amended="n/a").replace("| name |", "| x (= Medst. 043-21) |"))

    def circular(line: str) -> int:
        return len(offline({LIST_PATH: circulars, "docs/SECURITY.md": line}))

    expect("the circular table is well formed", circular(""), 0)
    for form in ["043-19", "Medst. 043-19,", "(oes.dk/media/x/043-19.pdf)", "MEDST-043-19"]:
        expect(f"stale circular `{form}`", circular(form), 1)
    for other in ["SR-043-19x", "2043-19", "043-190", "SR-043-19"]:
        expect(f"not the circular: `{other}`", circular(other), 0)
    expect("second name is stale too", circular("Medst. 043-21"), 1)
    expect("first name of the same row", circular("CIR 9551/2021"), 1)
    expect("successor by id number", circular("043-19, now 022-26"), 0)
    expect("successor by second name", circular("043-19, now CIR1H 9594/2026"), 0)
    expect("second name not understood",
           len(parse_table(_list(_row("LBK-3-2022", "in force")
                                 .replace("| name |", "| x (= other) |")))[1]), 1)

    for form in ["Lovbekendtgørelse 230/2021", "lovbekendtgørelse nr. 230/2021", "lbk 230/2021",
                 "bekendtgørelse 606/2026", "BEK. 606", "Bekendtgørelsen nr. 606",
                 "nr. 230/2021", "Ferielov nr. 230 af 12. februar 2021"]:
        expect(f"stale Danish form `{form}`", red(f"as {form} says"), 1)
    for other in ["lov nr. 230 af 1. februar 2020", "lov nr. 230 af 1. februar 2021",
                  "Loven nr. 230/2021", "lov til 230 timer", "ferielov 230",
                  "lovbekendtgørelse 606/2026", "lovbekendtgørelse nr. 230/2020",
                  "bekendtgørelse 606/2025", "cirkulære nr. 230/2021"]:
        expect(f"not that Danish form: `{other}`", red(f"as {other} says"), 0)
    for kind, form in (("LOV", "lov 5/2019"), ("CIR", "cirkulære nr. 5/2019"),
                       ("VEJ", "Vejledning 5/2019")):
        rows5 = _list(_row(f"{kind}-5-2019", f"replaced by {kind}-6-2020 on 2020-01-01"),
                      _row(f"{kind}-6-2020", "in force"))
        expect(f"stale long name `{form}`",
               len(offline({LIST_PATH: rows5, "docs/SECURITY.md": form})), 1)

    expect("an emptied table, offline", len(offline({LIST_PATH: _list()})), 1)
    expect("an emptied table, online", online(_list(), lambda url: "")[0], 2)

    eli = "https://www.retsinformation.dk/eli/lta/2024/152"
    for name, row, want in (
            ("link of another year", _row("LBK-152-2023", "in force", link=eli), 1),
            ("link of another number", _row("LBK-15-2024", "in force", link=eli), 1),
            ("circular checked by its second name",
             _row("MEDST-022-26", "in force", link=eli)
             .replace("| name |", "| x (= CIR1H 9594/2026) |"), 1),
            ("circular with the link of its second name",
             _row("MEDST-022-26", "in force", link=eli)
             .replace("| name |", "| x (= LBK 152/2024) |"), 0),
            ("circular without a second name", _row("MEDST-022-26", "in force", link=eli), 0),
            ("a `hand` row is not compared", _row("LBK-1-2000", "in force", "hand", link=eli), 0)):
        expect(name, len(parse_table(_list(row))[1]), want)

    note = "Verified against BEK 606/2026; replaced by BEK 1017/2026 on 2026-11-27"
    dossier, body = "docs/references/a-research.md", "\nBEK 606 § 3"
    expect("exemption, right pair", red(note + body, dossier), 0)
    expect("exemption, wrong pair", red("LBK 230/2021 is now LBK 152/2024" + body, dossier), 1)
    expect("exemption outside a dossier", red(note + body, "docs/references/a.md"), 1)
    expect("exemption too far down", red("\n" * TOP_LINES + note + body, dossier), 1)

    for name, text in (("1 MB", "an ordinary line of text without any citation\n" * 22_000),
                       ("one line of 100,000 characters", "word " * 20_000)):
        before = WORK[0]
        expect(f"long text without hits, {name}", (red(text), WORK[0] - before), (0, 0))
    before = WORK[0]
    expect("one hit in a long line is found",
           red("word " * 20_000 + "LBK 230/2021" + " word" * 20_000), 1)
    expect("and only its surroundings are searched", WORK[0] - before < 1_000, True)

    link = "https://www.retsinformation.dk/eli/lta/2023/214/pdf"
    expect("link without a row", red(link), 1)
    expect("link without a row in a dossier", red(link, dossier), 0)
    expect("link with a row", red("https://www.retsinformation.dk/eli/lta/2024/152/pdf"), 0)

    expect("missing list", len(offline({})), 1)
    for name, rows in {
            "duplicate id": [_row("LBK-3-2022", "in force")] * 2,
            "replaced by no row": [_row("LBK-1-2019", "replaced by LBK-9-2020 on 2020-01-01")],
            "unknown state": [_row("LBK-3-2022", "valid")],
            "bad state date": [_row("LBK-3-2022", "not in force until 2027-13-01")],
            "unknown check": [_row("LBK-3-2022", "in force", "auto")],
            "eli row without eli link": [_row("LBK-3-2022", "in force",
                                              link="https://example.org")],
            "no link": [_row("GUIDE", "in force", "hand", link="none")],
            "id of two words": [_row("A GUIDE", "in force", "hand")],
            "no status date": [_row("LBK-3-2022", "in force", status="today")],
            "n/a on a live eli row": [_row("LBK-3-2022", "in force", amended="n/a")],
            "too few cells": ["| LBK-3-2022 | name |"]}.items():
        expect(name, len(parse_table(_list(*rows))[1]), 1)
    expect("wrong columns", len(parse_table(HEADING + "\n| id |\n|---|")[1]), 1)

    today = date(2026, 12, 25)
    valid = "<Meta><Status>Valid</Status></Meta>"
    historic = ("<Meta><Status>Historic</Status>"
                "<DateOfHistoricMark>2026-11-20</DateOfHistoricMark></Meta>")

    def refs(*documents: str, headers=("Senere ændringer til forskriften",
                                       "Konsolideret ved")) -> str:
        found = [{"shortName": f"LOV nr {n} af 20/06/2025 § 7", "eliPath": f"/eli/lta/2025/{n}",
                  "offentliggoerelsesDato": "21-06-2025"} for n in documents]
        return json.dumps({"referenceGroups": [
            {"header": h, "references": found if i == 0 else []} for i, h in enumerate(headers)]})

    def run(rows: list[str], answers: dict[str, object], later: dict[str, object] | None = None,
            **limits) -> tuple[int, str]:
        def get(url: str) -> str:
            if "/api/" in url:
                answer = (later or {}).get(url.split("/")[-3], refs())
                if isinstance(answer, Exception):
                    raise answer
                return answer
            number = url.split("/")[-2]
            answer = answers[number]
            if isinstance(answer, str) and answer.startswith("<Meta>"):
                answer += f"<UniqueDocumentId>{number}</UniqueDocumentId>"
            if isinstance(answer, float):
                time.sleep(answer)
                return valid
            if isinstance(answer, Exception):
                raise answer
            return answer
        code, out = online(_list(*rows), get, today, **limits)
        return code, "\n".join(out)

    a, b = _row("LBK-1-2024", "in force"), _row("LBK-2-2024", "in force")
    expect("online: all agree", run([a, b], {"1": valid, "2": valid})[0], 0)
    code, out = run([a, b], {"1": historic, "2": OSError("down")})
    expect("online: a difference wins over no answer", code, 1)
    expect("online: the mark and the unanswered are listed",
           ("since 2026-11-20" in out, "not answered: LBK-2-2024" in out), (True, True))
    expect("online: mixed answer", run([a, b], {"1": valid, "2": OSError("down")})[0], 2)
    expect("online: HTML with 200", run([a], {"1": "<html>busy</html>"})[0], 2)
    expect("online: unknown status", run([a], {"1": "<Status>Draft</Status>"})[0], 2)
    gone = _row("LBK-1-2024", "replaced by LBK-2-2024 on 2026-01-01")
    expect("online: replaced and historic", run([gone, b], {"1": historic, "2": valid})[0], 0)
    out = run([gone, b], {"1": historic, "2": valid})[1]
    expect("online: the site's date beside the list's, successor not confirmed",
           ("Historic since 2026-11-20; the list says replaced on 2026-01-01 by LBK-2-2024, "
            "which the site does not confirm" in out), True)
    expect("online: replaced but valid", run([gone, b], {"1": valid, "2": valid})[0], 1)
    code, out = run([_row("CIR1H-1-2024", "applies to OK24")], {"1": historic})
    expect("online: applies to and historic", (code, "fine for its period" in out), (0, True))
    for when, want in (("2026-12-24", 1), ("2026-12-25", 0)):
        row = _row("LBK-1-2024", f"not in force until {when}")
        expect(f"online: not in force until {when}", run([row], {"1": valid})[0], want)
    def amended(cell: str, answer: object, state: str = "in force",
                rid: str = "LBK-1-2024") -> tuple[int, str]:
        return run([_row(rid, state, amended=f"2026-12-01: {cell}")], {"1": valid}, {"1": answer})

    for cell in ("LOV 715/2025, changes § 44", "LOV nr 715 af 20/06/2025", "lta/2025/715"):
        expect(f"online: named amendment `{cell}`", amended(cell, refs("715"))[0], 0)
    code, out = amended("LOV 7150/2025", refs("715"))
    expect("online: an amendment not named",
           (code, "LOV nr 715 af 20/06/2025 § 7, 21-06-2025, https://www.retsinformation.dk/"
                  "eli/lta/2025/715" in out), (1, True))
    for name, answer in {"an error": OSError("down"), "HTML": "<html></html>",
                         "no referenceGroups": "{}", "no later group": refs(headers=()),
                         "no consolidation group":
                             refs(headers=("Senere ændringer til forskriften",))}.items():
        expect(f"online: later texts, {name}", amended("", answer)[0], 2)
    expect("online: a BEK has no consolidation group",
           amended("", refs(headers=("Senere ændringer til forskriften",)), rid="BEK-1-2024")[0], 0)
    code, out = run([_row("LBK-1-2024", "applies to OK24")], {"1": historic}, {"1": refs("715")})
    expect("online: a historic text shows what came after",
           (code, "eli/lta/2025/715" in out), (0, True))
    expect("online: no document number",
           online(_list(_row("LBK-1-2024", "in force")), lambda url: valid, today)[0], 2)

    code, out = run([_row("GUIDE", "in force", "hand", "2026-09-25", "2026-09-26"),
                     _row("LBK-1-2024", "in force", amended="2026-09-25")], {"1": valid})
    expect("online: old checks",
           ("GUIDE: status checked" in out, "LBK-1-2024: amendments checked" in out,
            "GUIDE: amendments" in out, "`hand` rows are only as good" in out),
           (True, False, False, True))
    expect("online: no list", online(None)[0], 2)

    # The hung answers come after 30 s, so only the limits can end these two in time.
    code, out = run([a, b], {"1": 30.0, "2": valid}, per_request=0.1, total=5)
    expect("limit per request", (code, "no answer in 0.1 s" in out), (2, True))
    code, out = run([_row(f"LBK-{n}-2024", "in force") for n in range(1, 7)],
                    {str(n): 30.0 for n in range(1, 7)}, per_request=5, total=0.1)
    expect("limit for the whole run", (code, out.count("for the whole run were used up")), (2, 6))

    for line in bad:
        print(f"FAIL {line}")
    print(f"selftest: {len(bad)} failure(s)")
    return 1 if bad else 0


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if argv == ["--selftest"]:
        return selftest()
    if argv == ["--online"]:
        path = REPO / LIST_PATH
        code, out = online(path.read_text(encoding="utf-8-sig") if path.is_file() else None)
        print("\n".join(out))
        return code
    if argv:
        print("usage: check_law_sources.py [--online | --selftest]")
        return 2
    errors = offline(read_files())
    print("\n".join(errors) if errors else "[ok] law sources")
    return 1 if errors else 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
