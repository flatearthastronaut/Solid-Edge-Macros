"""Read-only Design Search adapter. The Windows executable embeds this module."""
import base64
import importlib.util
import json
import math
import os
import re
import sys
from datetime import date, timedelta
from pathlib import Path, PureWindowsPath
from typing import NamedTuple


def design_search():
    skill = Path(os.environ.get("COOP_DESIGN_SEARCH_SKILL")
                 or Path(os.environ.get("CODEX_HOME") or Path.home() / ".codex")
                 / "skills" / "coop-design-search")
    script = skill / "scripts" / "search.py"
    if not script.is_file():
        raise ValueError("Install the Co-op Design Search skill or set "
                         "COOP_DESIGN_SEARCH_SKILL to its installation folder.")
    spec = importlib.util.spec_from_file_location("coop_design_search", script)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class Criteria(NamedTuple):
    args: list
    component: str
    grip: float | None
    outside: float | None
    air: bool


# A bare "O.D. wedge grip" describes the way the chuck grips. Only an O.D.
# paired with a numeric size is an outside-diameter target. Likewise, the
# word "grip" in "wedge grip" is part of the mechanism name.
NEAR = r"(?:closest\s+to|nearest(?:\s+to)?|close\s+to|near|approx(?:imately)?\.?|about|around)"
LEAD = rf"(?:(?:with|having|at|of|and)\s+)?(?:{NEAR}\s+)?(?:(?:a|an)\s+)?"
SIZE = r'(\d+(?:\.\d+)?|\.\d+)(?:\s*(?:-?inch(?:es)?\b|in\b\.?|["″”]))?'
OD = r"(?:o\.?\s*d\b\.?|(?:outside|outer)\s+dia(?:meter)?\b\.?)"
OD_AFTER = re.compile(rf"(?<![\w.-]){LEAD}{SIZE}\s*(?:(?:chuck|body)\s+)?{OD}", re.I)
OD_BEFORE = re.compile(rf"\b{LEAD}(?:chuck\s+)?{OD}\s*{LEAD}{SIZE}(?!\w|\.\d)", re.I)
GRIP_SIZE = re.compile(rf"\b{LEAD}grip(?:ping)?\s+(?:dia(?:meter)?\b\.?\s*)?"
                       rf"(?:of\s+)?(?:{NEAR}\s*)?{SIZE}(?!\w|\.\d)", re.I)
AIR = re.compile(r"\bair[\s-]*(?:sensing|sensors?|sense)\b", re.I)


def extract_size(query, supplied, patterns, label):
    values = [supplied.strip()] if supplied.strip() else []

    def collect(match):
        values.append(match[1])
        return " "

    for pattern in patterns:
        query = pattern.sub(collect, query)
    if not values:
        return query, None
    try:
        sizes = {float(v) for v in values}
    except ValueError:
        raise ValueError(f"Enter a positive {label} in inches.") from None
    if any(not math.isfinite(v) or v <= 0 for v in sizes):
        raise ValueError(f"Enter a positive {label} in inches.")
    if len(sizes) != 1:
        raise ValueError(f"Conflicting values for {label}. Enter one target in inches.")
    return query, sizes.pop()


def criteria(request):
    query = request.get("query", "").strip().rstrip("?")
    query = re.sub(r"^(?:(?:i(?:'m| am) looking for|find|show me|looking for)\s+)"
                   r"(?:(?:a|an|the)\s+)?", "", query, flags=re.I)
    if (re.search(r"\d\s*(?:mm|millimet(?:er|re)s?)\b", query, re.I)
            and re.search(rf"\b(?:{OD}|grip(?:ping)?\s+dia(?:meter)?\b)", query, re.I)):
        raise ValueError("Enter diameter targets in inches.")
    if re.search(r"\b(?:without|no|exclude)\s+" + AIR.pattern, query, re.I):
        raise ValueError("This search supports positive air-sensing evidence only.")
    air = bool(request.get("air") or AIR.search(query))
    query = re.sub(r"(?:(?:\bwith|\bhaving|\band|\bw/)\s*)?" + AIR.pattern, " ", query, flags=re.I)
    query, outside = extract_size(query, request.get("outside", ""), (OD_AFTER, OD_BEFORE), "chuck O.D.")
    query, grip = extract_size(query, request.get("grip", ""), (GRIP_SIZE,), "grip diameter")
    if grip and outside:
        raise ValueError("Choose one diameter to rank by, either grip or chuck O.D.")
    if re.search(r"\bgrip(?:ping)?\s+dia(?:meter)?\b", query, re.I):
        raise ValueError('Include the size in the request, for example "grip diameter 8 inches".')
    query = re.sub(r"[\s,]+", " ", query).strip(" .")
    query = re.sub(r"\s+(?:with|and|having)$", "", query, flags=re.I)
    drawing = request.get("drawing", "").strip()
    # The same text box now accepts a description or a design number. Leave
    # numbers within descriptions alone so sizes and customer part IDs survive.
    if not drawing and re.fullmatch(r"[0-9]{5}", query):
        drawing, query = query, ""
    if drawing and not re.fullmatch(r"\d{5}", drawing):
        raise ValueError("A design drawing number has five digits.")
    component = request.get("component", "").strip()
    # Recognize a component attached to a mechanism, while preserving actual
    # workpiece names (for example, "case body") in the Jobs filter.
    part = re.search(r"\b(grip|chuck|fixture|mandrel|collet)\s+"
                     r"(body|part stop|adapter|piston|puller|master jaw|top jaw)$", query, re.I)
    if part:
        if component and tokens(component) != tokens(part[2]):
            raise ValueError("The request specifies two different BOM components.")
        component = part[2].lower()
        query = query[:part.end(1)]
    if not component and re.search(r"\bcollet\b", query, re.I):
        component = "collet"
    args = ["shortlist", "--limit", "0"]
    for field, value in (("type", query), ("drawing", drawing),
                         ("customer", request.get("customer", "")),
                         ("designer", request.get("designer", ""))):
        if value.strip():
            args.extend(["--" + field, value.strip()])
    if len(args) == 3 and not (grip or outside or air):
        if not component:
            raise ValueError("Enter a design description, drawing number or search criterion.")
        args.extend(["--type", component])
    return Criteria(args, component, grip, outside, air)


def diameter_for(design, features, criteria):
    target = criteria.outside or criteria.grip
    name = "chuck_diameter" if criteria.outside else "part_piece_grip_diameter"
    eligible = [f for f in features if f["feature_name"] == name and f.get("units") == "in"
                and isinstance(f.get("value_number"), (int, float))
                and math.isfinite(f["value_number"]) and f["value_number"] > 0]
    if not eligible or not target:
        return
    f = min(eligible, key=lambda item: abs(item["value_number"] - target))
    source = PureWindowsPath(f.get("source_path") or f.get("source_filename") or "").name
    page = f.get("source_page") or 0
    design.update(size=f.get("value_text") or str(f["value_number"]),
                  distance=abs(f["value_number"] - target), preferred=source, preferredPage=page,
                  evidence="{}  p.{}  |  {}".format(source, page or "?", f.get("source_excerpt") or ""))


def air_evidence(body, feature):
    """An explicit provision for later installation is a review item."""
    if feature and feature.get("reviewed_override"):
        return "Indexed", feature.get("source_excerpt") or "Reviewed air sensing"
    flat = " ".join(body.split())
    signals = list(AIR.finditer(flat))
    if not signals:
        if feature and feature.get("value_number") == 1:
            return "Indexed", feature.get("source_excerpt") or "Check air sensing on the assembly."
        return None
    negative = re.compile(r"\b(?:no|without|does not have)\s+$", re.I)
    positive = [m for m in signals if not negative.search(flat[:m.start()])]
    if not positive:
        return None
    conditional = re.search(r"(?:if\s+|future\s+|optional\s+|feasibility of (?:the )?)air[\s-]*sens"
                            r"|for future clamp detection|air[\s-]*sensing (?:optional|if|not used)", flat, re.I)
    if conditional:
        return "Review", flat[conditional.start():conditional.end()+68]
    status = "Review" if len(positive) != len(signals) else "Indexed"
    # Prefer the actual annotation line to a run of unrelated dimensions
    # bordering it in the extracted PDF text.
    lines = [s.strip() for s in body.splitlines() if s.strip()]
    for i, line in enumerate(lines):
        signal = AIR.search(line)
        if signal and not negative.search(line[:signal.start()]):
            if i and re.match(r"^W/\s+", line, re.I):
                line = lines[i-1] + " " + line
            if len(line) <= 155:
                return status, line
    return status, flat[positive[0].start():positive[0].end()+65]


def air_layout(lib, record, criteria):
    """Join sensing, component and diameter within one assembly layout."""
    features = record["features"]
    air = [f for f in features if f["feature_name"] == "air_sensing"]
    if any(f.get("reviewed_override") and f.get("value_number") != 1
           and f.get("value_text") != "present" for f in air):
        return None
    candidates = []
    for pdf in record["pdf_evidence"]:
        filename = pdf["filename"]
        layout = [f for f in features if f["source_filename"].casefold() == filename.casefold()]
        feature = next((f for f in layout if f["feature_name"] == "air_sensing"), None)
        data = lib.conn.execute("SELECT text FROM pdf_text WHERE path=?", (pdf["path"],)).fetchone()
        if not data:
            continue
        text = data[0] or ""
        signal = air_evidence(text, feature)
        if not signal:
            continue
        status, excerpt = signal
        result = dict(air=status, detail="", preferred=filename, preferredPage=0,
                      distance=None, size="", evidence="")
        diameter_for(result, layout, criteria)
        detail_line = ""
        if criteria.component:
            rows = [(page, item) for page, body in pages(text)
                    for item in bom_rows(body, record["dwg_no"], criteria.component)]
            if rows:
                page, item = min(rows, key=lambda r: tokens(r[1]["description"]) != tokens(criteria.component))
                result["detail"] = item["number"] + "-" + item["detail"]
                result["componentDrawing"] = item["number"]
                result["requestedDetail"] = item["detail"]
                result["preferredPage"] = page
                detail_line = item["line"]
            else:
                result["detail"] = "Review BOM"
        if not result["preferredPage"]:
            result["preferredPage"] = next((p for p, body in pages(text) if AIR.search(body)), 1)
        notes = [filename, detail_line, excerpt]
        if criteria.outside:
            notes.append("The indexed chuck O.D. can differ from the individual body diameter.")
        result["evidence"] = "\r\n".join(line for line in notes if line)
        candidates.append(result)
    return min(candidates, key=rank, default=None)


def rank(design):
    # Review flags and an explicit nearest-size request take priority.
    # Stable sorting retains the newest-first order for equivalent matches.
    return (design.get("air") == "Review", design.get("detail") == "Review BOM",
            design["distance"] if design["distance"] is not None else math.inf)


def release_date(job):
    """The Jobs snapshot stores Excel dates. An order date is not a release."""
    value = job.get("DateReleased")
    if isinstance(value, (int, float)) and 20000 < value < 90000:
        return (date(1899, 12, 30) + timedelta(days=int(value))).isoformat()
    return None


def active_job(job):
    return str(job.get("Status") or "").strip().casefold() not in {"cancelled", "canceled", "not used"}


def first_releases(lib, designs):
    # A matching spreadsheet description can occur only on a replacement
    # order. Retrieve all job rows for just the shortlisted design numbers
    # so a later match cannot advance the underlying drawing in the list.
    numbers = list(designs)
    for offset in range(0, len(numbers), 400):
        batch = numbers[offset:offset+400]
        placeholders = ",".join("?" for _ in batch)
        for row in lib.conn.execute("SELECT dwg_no, metadata_json FROM designs "
                                    f"WHERE dwg_no IN ({placeholders})", batch):
            jobs = json.loads(row["metadata_json"])
            dates = (release_date(j) for j in jobs if active_job(j))
            designs[row["dwg_no"]]["firstRelease"] = min(filter(None, dates), default=None)


def search_designs(lib, skill, request):
    filters = criteria(request)
    target = filters.outside or filters.grip
    shortlist = lib.shortlist(skill.parser().parse_args(filters.args))
    designs = {}
    for entry in shortlist["results"]:
        eligible = [job for job in entry["matching_jobs"] if active_job(job)]
        if not eligible:
            continue
        job = min(eligible, key=lambda j: release_date(j) or "9999-12-31")
        number = entry["dwg_no"]
        designs[number] = dict(number=number, description=job.get("Description") or "",
                               customer=job.get("Customer") or "", endUser=job.get("EndUser") or "",
                               size="", evidence="", preferred="", preferredPage=0, distance=None,
                               air="", detail="")
    if filters.air and designs:
        # The full Design Search pass is restricted to the Jobs matches. An empty
        # --drawing list would instead request every drawing in the library.
        args = ["search", "--limit", "0"]
        for number in designs:
            args.extend(["--drawing", number])
        records = lib.search(skill.parser().parse_args(args))["results"]
        matches = {}
        for record in records:
            layout = air_layout(lib, record, filters)
            if layout:
                n = record["dwg_no"]
                matches[n] = dict(designs[n], **layout)
        designs = matches
    elif target is not None:
        # Apply the same reviewed field replacements as Design Search. Only the
        # shortlisted numbers' chosen diameter features are needed for ranking.
        numbers = list(designs)
        for start in range(0, len(numbers), 400):
            batch = numbers[start:start+400]
            placeholders = ",".join("?" for _ in batch)
            name = "chuck_diameter" if filters.outside else "part_piece_grip_diameter"
            rows = lib.conn.execute("SELECT * FROM design_features WHERE feature_name=? "
                                    "AND dwg_no IN (" + placeholders + ")", [name, *batch])
            features = {n: [] for n in batch}
            for row in rows:
                features[row["dwg_no"]].append(dict(row))
            for n, items in features.items():
                corrections = lib.overrides.get(n, {}).get("features", {})
                if name in corrections:
                    items = [dict(corrections[name], feature_name=name)]
                diameter_for(designs[n], items, filters)
    first_releases(lib, designs)
    recent = sorted(designs.values(), key=lambda d: (d.get("firstRelease") or "", d["number"]), reverse=True)
    return dict(designs=sorted(recent, key=rank), component=filters.component,
                air=filters.air, outside=bool(filters.outside), shortlisted=shortlist["total_candidates"],
                scope=", ".join(str(v) for v in shortlist["spreadsheet_filters"].values())
                      or request.get("drawing") or request.get("query", "").strip() or "all jobs",
                target="" if target is None else str(target))


# Source stamps can be on one line, and some older PDFs clipped the start of
# the server name. The preserved Coop\cad files suffix is relative to H:.
STAMP = re.compile(r'(?P<path>(?:[A-Z]:\\|\\\\|(?<![\w])Coop\\cad files\\)'
                   r'(?:(?![A-Z]:\\|\\\\)[^:\r\n<>|"*?])+?\.(?:asm|dft))\b', re.I)
H_SHARE = PureWindowsPath(r"\\NU-COOP-GIBBS\new-coop\CO-OP-TOOl\solid_edge")


def job_folders(text, drawing):
    found = []
    for match in STAMP.finditer(text.replace("/", "\\")):
        stamp = match["path"]
        p = PureWindowsPath(stamp)
        if not re.search(r"(?<!\d)" + re.escape(drawing) + r"(?!\d)", stamp):
            continue
        if ".." in p.parts or any(s.endswith((".", " ")) for s in p.parts):
            continue
        anchor = re.search(r"(?:^|\\)(Coop\\cad files\\.+)$", stamp, re.I)
        if p.is_relative_to(H_SHARE):
            mapped = PureWindowsPath("H:/") / p.relative_to(H_SHARE)
        elif anchor:
            mapped = PureWindowsPath("H:/") / anchor[1]
        elif p.drive.upper() == "H:" and p.is_absolute():
            mapped = p
        else:
            continue
        folder = mapped.parent
        if (folder == PureWindowsPath("H:/") or
                "design search" in [s.casefold() for s in folder.parts]):
            continue
        if folder not in found:
            found.append(folder)
    # Staged drawings also carry a second stamp pointing at a test workspace.
    # Prefer the production job folder whenever the model stamp identifies it.
    production = [p for p in found if p.is_relative_to(PureWindowsPath("H:/Coop/cad files"))]
    return [str(p) for p in (production or found)]


REF = re.compile(r"(?:(?:STD|DWG|DRAWING)\s*(?:NO\.?|#)?\s*)?"
                 r"(?<!\d)(?P<drawing>\d{5})\s*[-_]\s*(?P<detail>\d{1,4}[A-Z]?)(?![\w-])", re.I)
ROW = re.compile(r"^\s*(\d+[a-z]?)\*?\s+\d+\s+(?:(?:-|\d+)\s+)?(?=\S)(.+)$", re.I)
PAGE = re.compile(r"(?m)^\s*--- PAGE (\d+) ---[ \t]*\r?$")


def pages(text):
    parts = PAGE.split(text or "")
    if len(parts) == 1:
        return [(1, parts[0])]
    return [(int(n), body) for n, body in zip(parts[1::2], parts[2::2])]


def tokens(s):
    compact = re.sub(r"\b([io])\.\s*d\.?", r"\1d", s.casefold())
    # Use the same component vocabulary in assembly BOMs and filenames.
    # On the drawings, LOCATING PIN, DMD and DIAMOND PIN name the same part.
    compact = re.sub(r"\(\s*optional\s*\)", " ", compact)
    # Start a new token at a number regardless of the preceding separator.
    # Keep the entire number and any suffix together (1, 10 and 1A differ).
    words = ["diamond" if w == "dmd" else w for w in re.findall(r"[a-z]+|[0-9]+[a-z]*", compact)]
    if "diamond" in words and "pin" in words:
        words = [w for w in words if w != "locating"]
    return words


def component_matches(wanted, actual):
    """Compare component tokens after removing the drawing/detail identity."""
    if {"diamond", "pin"} <= set(wanted):
        # The same assembly may list both a pin and a riser or shim for it.
        accessories = {"riser", "shim", "holder"}
        if accessories.intersection(wanted) != accessories.intersection(actual):
            return False
    if any(word[0].isdigit() for word in wanted):
        # Keep numbers next to the words they qualify. For example, the 1
        # in CLAMP10_REV1 belongs to the revision, not the clamp.
        size = len(wanted)
        return any(actual[i:i+size] == wanted for i in range(len(actual) - size + 1))
    # Preserve the flexible word search for descriptions such as ID COLLET.
    return set(wanted) <= set(actual)


def bom_rows(body, drawing, component):
    wanted = tokens(component)
    lines = [s.strip() for s in body.splitlines() if s.strip()]
    headers = [i for i in range(len(lines)) if re.search(r"\bQTY\b", lines[i], re.I)
               and re.search(r"\b(?:NAME|DESCRIPTION)\b", " ".join(lines[i:i+3]), re.I)]
    for i, line in enumerate(lines):
        row = ROW.match(line)
        if row:
            item, name = row.groups()
            joined = name
            # Layout extraction can wrap the name, STD#, and drawing number
            # onto three successive lines. Never borrow the next BOM row.
            for follow in lines[i+1:i+4]:
                next_ref = REF.search(follow)
                starts_another_part = next_ref and bool(follow[:next_ref.start()].strip())
                if (REF.search(joined) or ROW.match(follow) or starts_another_part
                        or re.search(r"\bQTY\b", follow, re.I)):
                    break
                joined += " " + follow
            ref = REF.search(joined)
            if ref:
                name = joined[:ref.start()].strip()
            elif (not any(abs(i-h) <= 30 for h in headers)
                  or not wanted
                  or re.search(r"\b(?:STD|DWG|MMC)\s*#|[#/]", name, re.I)):
                continue
            line_evidence = line if not ref else line[:row.start(2)] + joined[:ref.end()]
        else:
            # Older BOMs print the reference either before or after NAME,
            # followed by quantity and item.
            ref = REF.search(line)
            if not ref:
                continue
            tail = re.fullmatch(r"\s+(?:(.+?)\s+)?\d+\s+(\d+[a-z]?)\*?\s*", line[ref.end():], re.I)
            if not tail:
                continue
            item, name, line_evidence = tail[2], line[:ref.start()].strip() or tail[1] or "", line
        if not re.search("[a-z]", name, re.I) or not component_matches(wanted, tokens(name)):
            continue
        yield dict(item=item, description=name, number=ref["drawing"] if ref else drawing,
                   detail=ref["detail"] if ref else item, line=line_evidence,
                   basis="BOM drawing number" if ref else "BOM item only")


def local_pdf(lib, stored):
    """Resolve only this PDF. A lookup must never inventory the entire library."""
    p = Path(stored)
    legacy = lib.config.get("legacy_library_root")
    choices = [p] if p.is_absolute() else [lib.root / p]
    if legacy:
        try:
            choices.append(lib.root / PureWindowsPath(stored).relative_to(PureWindowsPath(legacy)))
        except ValueError:
            pass
    choices.append(lib.root / PureWindowsPath(stored).name)
    for choice in choices:
        q = choice.resolve()
        if q.is_relative_to(lib.root) and q.suffix.lower() == ".pdf" and q.is_file():
            return str(q)
    return ""


def inspect_design(lib, skill, request):
    n = request["number"]
    preferred = (request.get("preferred") or "").casefold()
    preferred_page = request.get("preferredPage")
    requested = (request.get("requestedDetail") or "").upper().lstrip("0")
    part = request.get("componentDrawing") or n
    # Recheck the skill's exclusions even when called with a specific drawing.
    allowed = lib.shortlist(skill.parser().parse_args(["shortlist", "--drawing", n]))
    if not re.fullmatch(r"\d{5}", n) or not allowed["results"]:
        raise ValueError("This design is unavailable in the configured index.")
    results = []
    for row in lib.conn.execute("SELECT dwg_no,path FROM pdf_text WHERE dwg_no=? OR path LIKE ?",
                                (n, "%" + n + "%")):
        file = PureWindowsPath(row["path"]).name
        if row["dwg_no"] != n and not re.search(r"(?<!\d)" + n + r"(?!\d)", file):
            continue
        data = lib.conn.execute("SELECT text FROM pdf_text WHERE path=?", (row["path"],)).fetchone()[0]
        sheets = pages(data)
        all_folders = job_folders(data or "", n)
        pdf = local_pdf(lib, row["path"])
        for page, body in sheets:
            folders = job_folders(body, n)
            if not folders and len(all_folders) == 1:
                folders = all_folders
            rows = list(bom_rows(body, n, request["component"]))
            if not rows:
                rows = [dict(item="", description=request["component"], number=n, detail="",
                             line="Inspect the PDF and enter the detail shown in its BOM.",
                             basis="Manual review")]
            # A returned filename is only a comparison key. Verify the actual
            # part and sheet against the library before suggesting a BOM row.
            same_sheet = ((not preferred or file.casefold() == preferred)
                          and (not preferred_page or page == preferred_page))
            for item in rows:
                item.update(pdf=pdf, file=file, page=page, folders=folders,
                            sourceSheet=bool(preferred and same_sheet),
                            requestedMatch=bool(requested and same_sheet and item["number"] == part
                                                and item["detail"].upper().lstrip("0") == requested))
                results.append(item)
    results.sort(key=lambda r: (not r["requestedMatch"], not r["sourceSheet"], not r["item"],
                                tokens(r["description"]) != tokens(request["component"]), r["file"].lower(), r["page"]))
    if part != n and any(r["requestedMatch"] for r in results):
        # A new assembly can reuse an earlier design's detail. Only follow
        # the cross-reference after confirming both numbers in its BOM.
        # Look up the original job's indexed stamps, never a supplied path.
        source = lib.shortlist(skill.parser().parse_args(["shortlist", "--drawing", part]))
        if any(s["dwg_no"] == part for s in source["results"]):
            originals = []
            for sheet in lib.conn.execute("SELECT text FROM pdf_text WHERE dwg_no=?", (part,)):
                originals.extend(job_folders(sheet["text"] or "", part))
            for row in results:
                if row["requestedMatch"]:
                    row["folders"] = list(dict.fromkeys(originals + row["folders"]))
    return dict(rows=results)


def locate(request, *, exact_name=False):
    # Compare the full numeric detail and suffix so 7, 17 and 7A stay distinct.
    n, detail = request["number"], request["detail"].strip()
    m = re.fullmatch(r"0*(\d{1,4})([a-z]?)", detail, re.I)
    if not re.fullmatch(r"\d{5}", n) or not m or int(m[1]) == 0:
        raise ValueError("Enter a five-digit design and a component detail such as 7 or 02A.")
    identity = re.compile(r"(?<![a-z0-9])" + n + r"[\s_-]+0*" + str(int(m[1]))
                          + m[2] + r"(?![a-z0-9])", re.I)
    name = tokens(request["description"])
    files, issues = [], []
    folders = request.get("folders") or []
    for requested_folder in dict.fromkeys(folders):
        folder = Path(requested_folder)
        try:
            # A coworker's process may not inherit the H: mapping. The full
            # share is the same source, so retry only the exact job directory.
            try:
                entries = list(folder.iterdir())
            except OSError:
                windows = PureWindowsPath(requested_folder)
                if windows.anchor.casefold() != "h:\\":
                    raise
                folder = Path(H_SHARE / windows.relative_to("H:/"))
                entries = list(folder.iterdir())
            # No recursion: job folders often contain reference designs and archives.
            for f in entries:
                if f.suffix.lower() != ".dft" or not identity.search(f.stem) or not f.is_file():
                    continue
                remaining = tokens(identity.sub(" ", f.stem))
                matched = bool(name) and component_matches(name, remaining)
                # Manual review can show partial names. A batch has no one
                # inspecting each filename, so reject extra component words.
                if exact_name and matched:
                    matched = sorted(name) == sorted(remaining)
                files.append(dict(path=str(f), name=f.name, folder=str(folder), named=matched,
                                  match="Detail + description" if matched else "Detail only - review name"))
        except OSError as exc:
            issues.append(str(exc))
    files.sort(key=lambda f: (not f["named"], f["path"].casefold()))
    return dict(files=files, issues=issues)


def resolve_draft(lib, skill, request):
    """Choose a draft without a manual BOM or filename selection.

    Reuse inspection's exclusions, page and reused-part checks. A matches
    file can suggest a part but can never supply the folders for a copy.
    """
    wanted = sorted(tokens(request.get("component") or ""))
    if not wanted:
        raise ValueError("Choose a BOM component in Review selected design.")
    rows = inspect_design(lib, skill, request)["rows"]
    candidates = []
    for row in rows:
        if not row["detail"] or (request.get("preferred") and not row["sourceSheet"]):
            continue
        if request.get("preferredPage") and row["page"] != request["preferredPage"]:
            continue
        if request.get("requestedDetail") and not row["requestedMatch"]:
            continue
        if request.get("componentDrawing") and row["number"] != request["componentDrawing"]:
            continue
        # A broad search for COLLET also returns COLLET HOLDER. Require
        # the full component name here, allowing DMD and reordered words.
        if sorted(tokens(row["description"])) == wanted:
            candidates.append(row)
    if not candidates:
        raise ValueError("No verified BOM match. Review the assembly and detail.")
    parts = {(row["number"], row["detail"].upper().lstrip("0")) for row in candidates}
    if len(parts) != 1:
        raise ValueError("Multiple BOM details match. Review this design individually.")

    # A part can appear on several sheets. Search every distinct verified
    # folder once and never pick the first of two plausible files.
    folders = list(dict.fromkeys(folder for row in candidates for folder in row["folders"]))
    if not folders:
        raise ValueError("No source folder found. Choose the job folder manually.")
    row = candidates[0]
    found = locate(dict(number=row["number"], detail=row["detail"],
                        description=row["description"], folders=folders), exact_name=True)
    matches = {f["path"].casefold(): f for f in found["files"] if f["named"]}
    if not matches:
        if found["issues"]:
            raise ValueError(found["issues"][0])
        raise ValueError("No draft matched both the detail and description.")
    if len(matches) != 1:
        raise ValueError("Multiple draft filenames match. Select one manually.")
    return dict(files=list(matches.values()))


def run(request):
    if request["op"] == "locate":
        return locate(request)
    skill = design_search()
    class IndexedLibrary(skill.Library):
        def resolve(self, old):
            # In the ranking pass use the index key, including legacy roots.
            # Resolve actual files only on inspection via local_pdf. The skill's
            # general resolver may walk the entire library for a stale path.
            return old

    lib = IndexedLibrary(skill.load_config())
    try:
        if request["op"] == "search":
            if request.get("doctor"):
                lib.doctor()
            return search_designs(lib, skill, request)
        if request["op"] == "inspect":
            return inspect_design(lib, skill, request)
        if request["op"] == "resolve":
            return resolve_draft(lib, skill, request)
        raise ValueError("Unknown lookup operation.")
    finally:
        lib.conn.close()


if __name__ == "__main__":
    try:
        print(json.dumps(run(json.loads(base64.b64decode(sys.argv[1]))), allow_nan=False))
    except Exception as exc:
        print(str(exc), file=sys.stderr)
        sys.exit(1)
