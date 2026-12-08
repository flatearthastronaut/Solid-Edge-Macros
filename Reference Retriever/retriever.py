"""Read-only Design Search adapter. The Windows executable embeds this module."""
import base64
import importlib.util
import json
import math
import os
import re
import sys
from pathlib import Path, PureWindowsPath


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


def criteria(request):
    query = request.get("query", "").strip().rstrip("?")
    query = re.sub(r"^(?:(?:i(?:'m| am) looking for|find|show me|looking for)\s+)"
                   r"(?:(?:a|an|the)\s+)?", "", query, flags=re.I)
    grip = request.get("grip", "").strip()
    specified = re.search(
        r"\s+(?:(?:with|having|at)\s+)?(?:a\s+)?grip(?:ping)?\s*(?:diameter|dia\.?)?"
        r"\s*(?:(?:of|near|approx(?:imately)?\.?|about|around)\s*)*"
        r"(\d+(?:\.\d+)?|\.\d+)\s*(?:in(?:ch(?:es)?)?\.?|[\"″])?\.?\s*$", query, re.I)
    if specified:
        if grip and float(grip) != float(specified[1]):
            raise ValueError("The request and the Grip near field specify different diameters.")
        grip = specified[1]
        query = query[:specified.start()].strip()
    if re.search(r"\bgrip(?:ping)?\s+(?:dia(?:meter)?\b)", query, re.I):
        raise ValueError("Enter the design description and put the target diameter in Grip near (in.).")
    diameter = float(grip) if grip else None
    if diameter is not None and (not math.isfinite(diameter) or diameter <= 0):
        raise ValueError("Enter a positive grip diameter in inches.")
    drawing = request.get("drawing", "").strip()
    if drawing and not re.fullmatch(r"\d{5}", drawing):
        raise ValueError("A design drawing number has five digits.")
    component = request.get("component", "").strip()
    if not component and re.search(r"\bcollet\b", query, re.I):
        component = "collet"
    args = ["shortlist", "--limit", "0"]
    for field, value in (("type", query), ("drawing", drawing),
                         ("customer", request.get("customer", "")),
                         ("designer", request.get("designer", ""))):
        if value.strip():
            args.extend(["--" + field, value.strip()])
    if len(args) == 3 and diameter is None:
        if not component:
            raise ValueError("Enter a design description, drawing number or search criterion.")
        args.extend(["--type", component])
    return args, component, diameter


def search_designs(lib, skill, request):
    args, component, target = criteria(request)
    shortlist = lib.shortlist(skill.parser().parse_args(args))
    designs = {}
    for entry in shortlist["results"]:
        job = entry["matching_jobs"][0]
        number = entry["dwg_no"]
        designs[number] = dict(number=number, description=job.get("Description") or "",
                               customer=job.get("Customer") or "", endUser=job.get("EndUser") or "",
                               grip="", evidence="", preferred="", preferredPage=0, distance=None)
    if target is not None:
        # Apply the same reviewed field replacements as Design Search. Only the
        # shortlisted numbers' grip features are needed to rank the job rows.
        numbers = list(designs)
        for start in range(0, len(numbers), 400):
            batch = numbers[start:start+400]
            placeholders = ",".join("?" for _ in batch)
            name = "part_piece_grip_diameter"
            rows = lib.conn.execute("SELECT * FROM design_features WHERE feature_name=? "
                                    "AND dwg_no IN (" + placeholders + ")", [name, *batch])
            features = {n: [] for n in batch}
            for row in rows:
                features[row["dwg_no"]].append(dict(row))
            for n, items in features.items():
                corrections = lib.overrides.get(n, {}).get("features", {})
                if name in corrections:
                    items = [corrections[name]]
                eligible = [f for f in items if f.get("units") == "in"
                            and isinstance(f.get("value_number"), (int, float))
                            and math.isfinite(f["value_number"]) and f["value_number"] > 0]
                if eligible:
                    f = min(eligible, key=lambda item: abs(item["value_number"] - target))
                    source = PureWindowsPath(f.get("source_path") or "").name
                    page = f.get("source_page") or 0
                    designs[n].update(grip=f.get("value_text") or str(f["value_number"]),
                                      distance=abs(f["value_number"] - target),
                                      preferred=source, preferredPage=page,
                                      evidence="{}  p.{}  |  {}".format(source, page or "?",
                                               f.get("source_excerpt") or "Inspect grip contact."))
        results = sorted(designs.values(), key=lambda d: d["distance"]
                         if d["distance"] is not None else math.inf)
    else:
        results = list(designs.values())
    return dict(designs=results, component=component,
                scope=", ".join(str(v) for v in shortlist["spreadsheet_filters"].values())
                      or request.get("drawing") or "all jobs",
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
    return [str(p) for p in found]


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
    return re.findall(r"[a-z0-9]+", compact)


def bom_rows(body, drawing, component):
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
                  or not component or not set(tokens(component)) <= set(tokens(name))
                  or re.search(r"\b(?:STD|DWG|MMC)\s*#|[#/]", name, re.I)):
                continue
            line_evidence = line if not ref else line[:row.start(2)] + joined[:ref.end()]
        else:
            # An older BOM prints NAME, STD#, quantity, item in that order.
            ref = REF.search(line)
            if not ref:
                continue
            tail = re.fullmatch(r"\s+\d+\s+(\d+[a-z]?)\*?\s*", line[ref.end():], re.I)
            if not tail:
                continue
            item, name, line_evidence = tail[1], line[:ref.start()].strip(), line
        if not re.search("[a-z]", name, re.I) or not set(tokens(component)) <= set(tokens(name)):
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
            for item in rows:
                item.update(pdf=pdf, file=file, page=page, folders=folders,
                            gripSheet=(file.casefold() == request.get("preferred", "").casefold()
                                       and page == request.get("preferredPage")))
                results.append(item)
    results.sort(key=lambda r: (not r["gripSheet"], not r["item"], r["file"].lower(), r["page"]))
    return dict(rows=results)


def locate(request):
    # Compare the full numeric detail and suffix so 7, 17 and 7A stay distinct.
    n, detail = request["number"], request["detail"].strip()
    m = re.fullmatch(r"0*(\d{1,4})([a-z]?)", detail, re.I)
    if not re.fullmatch(r"\d{5}", n) or not m or int(m[1]) == 0:
        raise ValueError("Enter a five-digit design and a component detail such as 7 or 02A.")
    identity = re.compile(r"(?<![a-z0-9])" + n + r"[\s_-]+0*" + str(int(m[1]))
                          + m[2] + r"(?![a-z0-9])", re.I)
    name = set(tokens(request["description"]))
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
                remaining = set(tokens(identity.sub(" ", f.stem)))
                matched = bool(name) and name <= remaining
                files.append(dict(path=str(f), name=f.name, folder=str(folder), named=matched,
                                  match="Detail + description" if matched else "Detail only - review name"))
        except OSError as exc:
            issues.append(str(exc))
    files.sort(key=lambda f: (not f["named"], f["path"].casefold()))
    return dict(files=files, issues=issues)


def run(request):
    if request["op"] == "locate":
        return locate(request)
    skill = design_search()
    lib = skill.Library(skill.load_config())
    try:
        if request["op"] == "search":
            if request.get("doctor"):
                lib.doctor()
            return search_designs(lib, skill, request)
        if request["op"] == "inspect":
            return inspect_design(lib, skill, request)
        raise ValueError("Unknown lookup operation.")
    finally:
        lib.conn.close()


if __name__ == "__main__":
    try:
        print(json.dumps(run(json.loads(base64.b64decode(sys.argv[1]))), allow_nan=False))
    except Exception as exc:
        print(str(exc), file=sys.stderr)
        sys.exit(1)
