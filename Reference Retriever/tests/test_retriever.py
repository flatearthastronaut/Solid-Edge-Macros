import json
import os
import sqlite3
import sys
import shutil
import unittest
import uuid
from contextlib import contextmanager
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
    def test_prompt(self):
        args, component, grip = rr.criteria(dict(query='I\'m looking for an I.D. collet with a grip diameter of approx. 8.0"'))
        self.assertEqual(args[-2:], ["--type", "I.D. collet"])
        self.assertEqual((component, grip), ("collet", 8))
        for bad in ("-1", "0", "nan", "inf"):
            with self.assertRaises(ValueError):
                rr.criteria(dict(grip=bad))
        with self.assertRaises(ValueError):
            rr.criteria(dict(query="ID collet grip diameter 8", grip="6"))
        with self.assertRaises(ValueError):
            rr.criteria(dict(query="ID collet grip diameter 200 mm"))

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
                    "H:\\Jobs\\12346\\Assembly 12346.asm\n2 1 COLLET DWG# 12346-07")
            conn.execute("INSERT INTO pdf_text VALUES(?,?,?,NULL)", ("12345", str(pdf), body))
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
                self.assertEqual(first["grip"], "8.01 inch")
                selected = rr.run(dict(first, op="inspect", component=result["component"]))["rows"][0]
                self.assertEqual((selected["gripSheet"], selected["page"], selected["pdf"]), (True, 2, str(pdf)))
                self.assertEqual((selected["item"], selected["detail"], selected["folders"]), ("2", "07", [r"H:\Jobs\12346"]))
                with self.assertRaises(ValueError):
                    rr.run(dict(op="inspect", number="12347", component="collet"))


if __name__ == "__main__":
    unittest.main()
