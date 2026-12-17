import json
import os
import sqlite3
import sys
import shutil
import unittest
import uuid
from contextlib import closing, contextmanager
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import retriever as rr


@contextmanager
def workspace():
    parent = Path(__file__).resolve().parent / ".work"
    folder = parent / uuid.uuid4().hex
    folder.mkdir(parents=True)
    try:
        yield folder
    finally:
        if folder.resolve().parent == parent.resolve():
            shutil.rmtree(folder)


class RetrievalTests(unittest.TestCase):
    def test_single_search_box(self):
        self.assertEqual(rr.criteria(dict(query=" 21288 ")), rr.criteria(dict(drawing="21288")))
        self.assertEqual(rr.criteria(dict(query="case 21288")).args[-2:], ["--type", "case 21288"])
        self.assertTrue(rr.criteria(dict(query="wedge grip with air sensing")).air)
        self.assertFalse(rr.criteria(dict(query="wedge grip")).air)

    def test_prompt(self):
        parsed = rr.criteria(dict(query='I\'m looking for an I.D. collet with a grip diameter of approx. 8.0"'))
        self.assertEqual(parsed.args[-2:], ["--type", "I.D. collet"])
        self.assertEqual((parsed.component, parsed.grip), ("collet", 8))
        for bad in ("-1", "0", "nan", "inf"):
            with self.assertRaises(ValueError):
                rr.criteria(dict(grip=bad))
        with self.assertRaises(ValueError):
            rr.criteria(dict(query="ID collet grip diameter 8", grip="6"))
        with self.assertRaises(ValueError):
            rr.criteria(dict(query="ID collet grip diameter 200 mm"))

    def test_design_description_is_separate_from_drawing_criteria(self):
        for query in ('wedge grip body with air sensing, closest to a 16" O.D.',
                      'wedge grip body, OD near 16 inches with air sensors',
                      '16″ outside diameter wedge grip body with air-sensing',
                      'wedge grip body with air sensing and an O.D. of 16"'):
            with self.subTest(query=query):
                self.assertEqual(rr.criteria(dict(query=query)),
                                 rr.criteria(dict(query="wedge grip", component="body", outside="16", air=True)))
        self.assertEqual(rr.criteria(dict(query="O.D. wedge grip body")).args[-1], "O.D. wedge grip")
        self.assertEqual(rr.criteria(dict(query="differential case body")).args[-1], "differential case body")
        with self.assertRaises(ValueError):
            rr.criteria(dict(query='wedge grip body closest to 16" OD', outside="18"))
        with self.assertRaises(ValueError):
            rr.criteria(dict(query="wedge grip body without air sensing"))
        self.assertIsNone(rr.air_evidence("AIR TUBE AND AIR PASSAGES", None))
        self.assertIsNone(rr.air_evidence("NO AIR SENSING", None))
        self.assertEqual(rr.air_evidence("FOR FUTURE CLAMP DETECTION. AIR SENSING", None)[0], "Review")

    def test_stamps(self):
        expected = [r"H:\Coop\cad files\Company\12345"]
        self.assertEqual(rr.job_folders(
            r"\\COOP-TOOL\solid_edge\Coop\cad files\Company\12345\assembly_12345.asm "
            r"H:\Coop\internal\AI Development\Design Search\SE Drafts\12345-00_assembly.dft", "12345"), expected)
        self.assertEqual(rr.job_folders(
            r"-gibbs\new coop\CO-OP-TOOl\solid_edge\Coop\cad files\Company\12345\assembly_12345.asm", "12345"), expected)
        self.assertEqual(rr.job_folders(
            r"\\NU-COOP-GIBBS\new-coop\CO-OP-TOOl\solid_edge\Jobs\12345\12345-00.dft", "12345"),
            [r"H:\Jobs\12345"])
        self.assertEqual(rr.job_folders(r"H:\Coop\cad files\Company\12345\..\12345.asm", "12345"), [])
        self.assertEqual(rr.job_folders(r"H:\Jobs\99999\99999.asm", "12345"), [])
        self.assertEqual(rr.job_folders(r"H:\Coop\cad files\Company\12345\assembly_12345.asm "
                                        r"H:\Coop\internal\test\12345-00.dft", "12345"), expected)

    def test_bom(self):
        text = ("37 1 - COLLET\n5-70604\nSTD#\n12345-07\n"
                "22* 1 1 COLLET 43664 STD# 12345-33 6150\n"
                "COLLET STD #12345-5 1 5\n"
                "6 1 PART STOP DWG# 12345-6\n"
                "9 1 COLLET HOLDER\nITEM\nNO.\nQTY DESCRIPTION DRAWING NO./SIZE\n")
        result = list(rr.bom_rows(text, "12345", "collet"))
        self.assertEqual([(r["item"], r["detail"]) for r in result],
                         [("37", "07"), ("22", "33"), ("5", "5"), ("9", "9")])
        self.assertEqual(result[0]["description"], "COLLET 5-70604")
        self.assertEqual(result[-1]["basis"], "BOM item only")
        self.assertEqual(list(rr.bom_rows("8.00 GRIP\nCOLLET\n5 2 COLLET", "12345", "collet")), [])
        self.assertEqual(list(rr.bom_rows("7 1 PART STOP STD# 54321-02A", "12345", "part stop"))[0]["number"], "54321")
        separate = list(rr.bom_rows("5 2 SCREW\nCOLLET STD#12345-7 1 7", "12345", "collet"))
        self.assertEqual([r["item"] for r in separate], ["7"])
        old = list(rr.bom_rows("STD #12345-3 BODY 1 9", "12345", "body"))
        self.assertEqual((old[0]["detail"], old[0]["item"]), ("3", "9"))

    def test_drive_fallback(self):
        folder = r"H:\Coop\cad files\Sample\12345"
        shared = Path(rr.H_SHARE) / r"Coop\cad files\Sample\12345"
        expected = shared / "12345-07_ID_COLLET.dft"
        attempted = []

        def entries(path):
            attempted.append(path)
            if path == shared:
                return iter([expected])
            raise FileNotFoundError("unmapped drive")

        with patch.object(Path, "iterdir", entries), patch.object(Path, "is_file", return_value=True):
            result = rr.locate(dict(number="12345", detail="7", description="I.D. COLLET", folders=[folder]))
        self.assertEqual(attempted, [Path(folder), shared])
        self.assertEqual(result["files"][0]["path"], str(expected))
        self.assertTrue(result["files"][0]["named"])

    def test_numbered_component_names_in_bom_and_drafts(self):
        # Exercise every direction. Either the request, BOM or filename may
        # use a different separator, including within a multi-word part name.
        groups = (("clamp1", "CLAMP 1", "Clamp_1"),
                  ("rod12", "ROD 12", "Rod_12"),
                  ("part_stop3", "PART STOP 3", "Part_Stop_3"),
                  ("jaw2A", "JAW 2A", "Jaw_2a"))
        with workspace() as folder:
            for i, variants in enumerate(groups, start=15):
                for variant in variants:
                    (folder / f"21544-{i}_{variant}.dft").touch()
                for requested in variants:
                    with self.subTest(requested=requested):
                        for printed in variants:
                            body = f"{i} 1 {printed} DWG #21544-{i}"
                            rows = list(rr.bom_rows(body, "21544", requested))
                            self.assertEqual([r["description"] for r in rows], [printed])
                        found = rr.locate(dict(number="21544", detail=str(i),
                                               description=requested, folders=[str(folder)]))
                        self.assertEqual([f["named"] for f in found["files"]], [True] * 3)

    def test_diamond_pin_description_variants(self):
        with workspace() as folder:
            for name in ("DMD PIN", "DIAMOND PIN", "LOCATING PIN, DMD", "LOCATING PIN, ROUND"):
                (folder / f"21613-007_{name}.dft").touch()
            for description in ("DMD PIN (OPTIONAL)", "LOCATING PIN, DMD", "diamond pin"):
                found = rr.locate(dict(number="21613", detail="7", description=description,
                                       folders=[str(folder)]))["files"]
                self.assertEqual([f["named"] for f in found], [True, True, True, False])
            rows = rr.bom_rows("11 1 LOCATING PIN, DMD DWG #21613-007\n"
                               "12 1 LOCATING PIN, ROUND DWG #21613-008", "21820", "diamond pin")
            self.assertEqual([(r["item"], r["number"], r["detail"]) for r in rows], [("11", "21613", "007")])
            self.assertFalse(rr.component_matches(rr.tokens("diamond pin"), rr.tokens("DMD PIN RISER")))

    def test_numbered_components_preserve_identity(self):
        with workspace() as folder:
            for name in ("clamp1", "clamp10", "clamp1A", "clamp2", "clamp10_rev1", "clamp_11"):
                (folder / f"21544-15_{name}.dft").touch()
            (folder / "21544-15A_clamp1.dft").touch()
            (folder / "21544-150_clamp1.dft").touch()
            found = rr.locate(dict(number="21544", detail="15", description="CLAMP 1",
                                   folders=[str(folder)]))["files"]
            self.assertEqual(len(found), 6)
            self.assertEqual(found[0]["name"], "21544-15_clamp1.dft")
            self.assertEqual([f["named"] for f in found], [True] + [False] * 5)
            self.assertEqual(list(rr.bom_rows("15 1 CLAMP10 DWG #21544-15", "21544", "clamp_1")), [])

    def test_batch_requires_one_verified_component_and_draft(self):
        with workspace() as folder:
            request = dict(component="diamond pin", number="21820", preferred="21820-00.pdf",
                           preferredPage=1, componentDrawing="21613", requestedDetail="7")
            row = dict(description="LOCATING PIN, DMD", number="21613", detail="007",
                       sourceSheet=True, requestedMatch=True, page=1, folders=[str(folder)])

            def resolve(rows, **changes):
                with patch.object(rr, "inspect_design", return_value=dict(rows=rows)):
                    return rr.resolve_draft(None, None, dict(request, **changes))["files"]

            # Related components sharing a detail are unsafe without review.
            (folder / "21613-007_DIAMOND PIN SPRING.dft").touch()
            (folder / "21613-007_ROUND PIN.dft").touch()
            with self.assertRaisesRegex(ValueError, "No draft"):
                resolve([row])
            pin = folder / "21613-007_DIAMOND PIN.dft"
            pin.touch()
            self.assertEqual([f["path"] for f in resolve([row, row])], [str(pin)])
            for changes in (dict(requestedMatch=False), dict(sourceSheet=False), dict(page=2),
                            dict(description="DIAMOND PIN HOLDER"), dict(number="21820"),
                            dict(folders=[])):
                with self.subTest(changes=changes), self.assertRaises(ValueError):
                    resolve([dict(row, **changes)])
            with self.assertRaisesRegex(ValueError, "Multiple BOM"):
                resolve([row, dict(row, detail="8")], requestedDetail=None)
            (folder / "21613-7_DMD_PIN.dft").touch()
            with self.assertRaisesRegex(ValueError, "Multiple draft"):
                resolve([row])

    def test_file_identity(self):
        with workspace() as tmp:
            folder = Path(tmp)
            names = ["12345-07_ID_COLLET.dft", "12345-7 ID collet.dft", "12345-07_other.dft",
                     "12345-17_ID_COLLET.dft", "12345-7a_ID_COLLET.dft", "12345-70 ID collet.dft",
                     "912345-7_collet.dft", "12345-7_collet.par", "12346-7_collet.dft"]
            for name in names:
                (folder / name).touch()
            (folder / "Archive").mkdir()
            (folder / "Archive" / names[0]).touch()
            query = dict(number="12345", detail="7", description="ID collet", folders=[str(folder)])
            files = rr.locate(query)["files"]
            self.assertEqual([f["named"] for f in files], [True, True, False])
            self.assertEqual({f["name"] for f in files}, set(names[:3]))
            self.assertEqual(len(rr.locate(dict(query, detail="07A"))["files"]), 1)
            self.assertTrue(rr.locate(dict(query, folders=[str(folder / "missing")]))["issues"])
            with self.assertRaises(ValueError):
                rr.locate(dict(query, detail="00"))

    def test_original_release_controls_recency_even_on_a_later_job_match(self):
        with workspace() as root:
            db = root / "releases.sqlite"
            with closing(sqlite3.connect(db)) as conn, conn:
                conn.executescript("""
                    CREATE TABLE designs(dwg_no,description,customer,end_user,designer,machine_used,notes,metadata_json);
                    CREATE TABLE files(dwg_no,path,file_kind,size,mtime_ns);
                    CREATE TABLE pdf_text(dwg_no,path,text,extraction_error);
                    CREATE TABLE design_features(dwg_no,feature_name,value_text,value_number,units,
                                                 source_path,source_page,source_excerpt,confidence);
                """)
                for n, jobs in {
                    "12222": [dict(Description="Chuck", DateReleased=44200),
                              dict(Description="Diamond pin", DateReleased=46000)],
                    "11111": [dict(Description="Diamond pin", Status="Cancelled", DateReleased=42000),
                              dict(Description="Diamond pin", DateReleased=45500)],
                    "13333": [dict(Description="Diamond pin", DateStarted=46100)],
                    "14444": [dict(Description="Diamond pin", Status="Not Used", DateReleased=46100)],
                }.items():
                    conn.execute("INSERT INTO designs VALUES(?,?,?,?,?,?,?,?)",
                                 (n, "Diamond pin", "Test", "", "", "", "", json.dumps(jobs)))
            config = root / "config.json"
            config.write_text(json.dumps(dict(database_path=str(db), library_root=str(root))))
            with patch.dict(os.environ, COOP_DESIGN_SEARCH_CONFIG=str(config)):
                result = rr.run(dict(op="search", query="diamond pin"))["designs"]
            self.assertEqual([d["number"] for d in result], ["11111", "12222", "13333"])
            self.assertEqual(result[1]["firstRelease"], "2021-01-04")
            self.assertIsNone(result[2]["firstRelease"])

    def test_index_to_component(self):
        # Exercise the installed skill, its read-only SQLite schema, job-row
        # exclusions and reviewed overrides without touching production data.
        with workspace() as tmp:
            root = Path(tmp)
            db = root / "fixture.sqlite"
            pdf = root / "12345-12346-00_assembly.pdf"
            pdf.touch()
            conn = sqlite3.connect(db)
            conn.executescript("""
                CREATE TABLE designs(dwg_no,description,customer,end_user,designer,machine_used,notes,metadata_json);
                CREATE TABLE files(dwg_no,path,file_kind,size,mtime_ns);
                CREATE TABLE pdf_text(dwg_no,path,text,extraction_error);
                CREATE TABLE design_features(dwg_no,feature_name,value_text,value_number,units,
                                             source_path,source_page,source_excerpt,confidence);
            """)
            for n, customer in (("12345", "Sample"), ("12346", "Sample"), ("12347", "LORD")):
                jobs = json.dumps([dict(Description="I.D. Collet Chuck", Customer=customer, Designer="Smith")])
                conn.execute("INSERT INTO designs VALUES(?,?,?,?,?,?,?,?)",
                             (n, "I.D. Collet Chuck", customer, "", "Smith", "", "", jobs))
            body = ("--- PAGE 1 ---\nOther sheet\n--- PAGE 2 ---\n"
                    "H:\\Jobs\\12346\\Assembly 12346.asm\n1 1 COLLET HOLDER DWG# 12346-09\n"
                    "2 1 COLLET DWG# 12346-07\n3 1 COLLET DWG# 12345-11A")
            conn.execute("INSERT INTO pdf_text VALUES(?,?,?,NULL)", ("12345", str(pdf), body))
            conn.execute("INSERT INTO pdf_text VALUES(?,?,?,NULL)",
                         ("12345", str(root / "12345-00.pdf"), r"H:\Jobs\12345\12345.asm"))
            conn.execute("INSERT INTO design_features VALUES(?,?,?,?,?,?,?,?,?)",
                         ("12346", "part_piece_grip_diameter", "20 in", 20, "in", str(pdf), 2, "", 0.5))
            conn.commit()
            conn.close()
            override = root / "reviewed.json"
            override.write_text(json.dumps({"12346": {"features": {"part_piece_grip_diameter":
                dict(value_text="8.01 inch", units="in", value_number=8.01, source_path=str(pdf),
                     source_page=2, source_excerpt="Section A-A")}}}))
            config = root / "config.json"
            config.write_text(json.dumps(dict(database_path=str(db), library_root=str(root),
                                              reviewed_overrides_path=str(override))))
            with patch.dict(os.environ, COOP_DESIGN_SEARCH_CONFIG=str(config)):
                result = rr.run(dict(op="search", query="I.D. collet", grip="8", doctor=True))
                self.assertEqual([d["number"] for d in result["designs"]], ["12346", "12345"])
                first = result["designs"][0]
                self.assertEqual(first["size"], "8.01 inch")
                selected = rr.run(dict(first, op="inspect", component=result["component"]))["rows"][0]
                self.assertEqual((selected["sourceSheet"], selected["page"], selected["pdf"]), (True, 2, str(pdf)))
                self.assertEqual((selected["item"], selected["detail"], selected["folders"]), ("2", "07", [r"H:\Jobs\12346"]))
                # A Codex result is a hint. Confirm the sheet and part in the
                # read-only index even when another collet appears first.
                request = dict(op="inspect", number="12346", component="COLLET",
                               componentDrawing="12346", requestedDetail="7",
                               preferred=pdf.name.upper(), preferredPage=2)
                verified = rr.run(request)["rows"][0]
                self.assertTrue(verified["requestedMatch"])
                self.assertEqual(verified["detail"], "07")
                other = rr.run(dict(request, componentDrawing="12345", requestedDetail="011a"))["rows"][0]
                self.assertEqual((other["requestedMatch"], other["detail"], other["number"]), (True, "11A", "12345"))
                self.assertEqual(other["folders"], [r"H:\Jobs\12345", r"H:\Jobs\12346"])
                # A loaded result cannot redirect a batch through a supplied path.
                # Resolve only folders independently found via the two job stamps.
                with patch.object(rr, "locate", return_value=dict(
                        files=[dict(path="12345-11A_COLLET.dft", named=True)], issues=[])) as locate:
                    result = rr.run(dict(request, op="resolve", componentDrawing="12345",
                                         requestedDetail="11a", folders=["untrusted"]))
                    self.assertEqual(result["files"][0]["path"], "12345-11A_COLLET.dft")
                    self.assertEqual(locate.call_args.args[0]["folders"], other["folders"])
                    with self.assertRaises(ValueError):
                        rr.run(dict(request, op="resolve", preferredPage=1))
                    locate.assert_called_once()
                for change in (dict(preferredPage=1), dict(preferred="different.pdf"),
                               dict(requestedDetail="7a"), dict(requestedDetail="17"),
                               dict(componentDrawing="12345"), dict(component="BODY")):
                    with self.subTest(change=change):
                        rows = rr.run(dict(request, **change))["rows"]
                        self.assertFalse(any(row["requestedMatch"] for row in rows))
                        self.assertFalse(any(r"H:\Jobs\12345" in row["folders"] for row in rows))
                with self.assertRaises(ValueError):
                    rr.run(dict(op="inspect", number="12347", component="collet"))

    def test_wedge_grip_search_preserves_layout_and_ranks_chuck_od(self):
        with workspace() as root:
            db = root / "wedge.sqlite"
            conn = sqlite3.connect(db)
            conn.executescript("""
                CREATE TABLE designs(dwg_no,description,customer,end_user,designer,machine_used,notes,metadata_json);
                CREATE TABLE files(dwg_no,path,file_kind,size,mtime_ns);
                CREATE TABLE pdf_text(dwg_no,path,text,extraction_error);
                CREATE TABLE design_features(dwg_no,feature_name,value_text,value_number,units,
                                             source_path,source_page,source_excerpt,confidence);
            """)
            for n in ["12341", "12342", "12343", "12344", "12345", "12346"]:
                desc = "O.D. Wedge Grip Chuck" if n != "12346" else "Collet Chuck"
                conn.execute("INSERT INTO designs VALUES(?,?,?,?,?,?,?,?)",
                             (n,desc,"Sample","","","","",json.dumps([dict(Description=desc)])))
            def layout(number, sub, od, grip, note):
                pdf = root / f"{number}-{sub}_assembly.pdf"
                pdf.touch()
                body = f"--- PAGE 1 ---\n{note}\n4 1 BODY DWG #{number}-{sub+4}"
                conn.execute("INSERT INTO pdf_text VALUES(?,?,?,NULL)", (number, str(pdf), body))
                for key, value in (("chuck_diameter", od), ("part_piece_grip_diameter", grip)):
                    if value:
                        conn.execute("INSERT INTO design_features VALUES(?,?,?,?,?,?,?,?,?)",
                                     (number,key,str(value),value,"in",str(pdf),1,"Source",0.9))
            layout("12341",100,16,9,"AIR TUBE")
            layout("12341",400,15,7,"FIXED STOP W/ AIR SENSING")
            layout("12342",100,14,16,"AIR SENSING HOLE")
            layout("12343",100,16,15,"AIR TUBE")
            layout("12344",100,16,9,"FOR FUTURE CLAMP DETECTION. AIR SENSING")
            layout("12345",100,None,16,"AIR SENSOR")
            layout("12346",100,16,16,"AIR SENSING PORT")
            conn.commit()
            conn.close()
            config = root / "config.json"
            config.write_text(json.dumps(dict(database_path=str(db), library_root=str(root))))
            with patch.dict(os.environ, COOP_DESIGN_SEARCH_CONFIG=str(config)):
                request = dict(op="search", query='wedge grip body with air sensing, closest to a 16" O.D.')
                result = rr.run(request)
                self.assertEqual(result["shortlisted"], 5)
                self.assertEqual([(d["number"], d["distance"], d["air"]) for d in result["designs"]],
                                 [("12341",1,"Indexed"), ("12342",2,"Indexed"),
                                  ("12345",None,"Indexed"), ("12344",0,"Review")])
                first = result["designs"][0]
                self.assertEqual(first["detail"], "12341-404")
                row = rr.run(dict(first, op="inspect", component=result["component"]))["rows"][0]
                self.assertEqual((row["detail"],row["sourceSheet"]), ("404",True))
                self.assertEqual(rr.run(dict(request, customer="Missing"))["designs"], [])


if __name__ == "__main__":
    unittest.main()
