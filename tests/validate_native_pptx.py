#!/usr/bin/env python3
"""Validate native media markup and native animation timing in LightPPT output.

Usage:
    python validate_native_pptx.py path/to/file.pptx

This is intentionally a low-level OOXML check because python-pptx does not
expose the timing tree. The checks mirror the structure LightPPT writes and
also verify that the custom LightPPT extension remains present.
"""

from __future__ import annotations

import posixpath
import sys
import zipfile
from pathlib import Path

from lxml import etree

P = "http://schemas.openxmlformats.org/presentationml/2006/main"
A = "http://schemas.openxmlformats.org/drawingml/2006/main"
R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main"
REL = "http://schemas.openxmlformats.org/package/2006/relationships"
LPPT = "urn:lightppt:ext:1"

NS = {"p": P, "a": A, "r": R, "p14": P14, "rel": REL}
MEDIA_EXT_URI = "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}"
MEDIA_REL_TYPE = "http://schemas.microsoft.com/office/2007/relationships/media"
VIDEO_REL_TYPE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video"
AUDIO_REL_TYPE = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio"
NODE_TYPES = {"clickEffect", "withEffect", "afterEffect"}


def qn(ns: str, tag: str) -> str:
    return "{%s}%s" % (ns, tag)


def local(tag: str) -> str:
    return tag.rsplit("}", 1)[-1] if "}" in tag else tag


class Validator:
    def __init__(self, path: Path):
        self.path = path
        self.errors: list[str] = []
        self.warnings: list[str] = []
        self.summary: list[str] = []

    def error(self, slide: str, message: str) -> None:
        self.errors.append("%s: %s" % (slide, message))

    def warning(self, slide: str, message: str) -> None:
        self.warnings.append("%s: %s" % (slide, message))

    def add_summary(self, message: str) -> None:
        self.summary.append(message)

    def validate(self) -> bool:
        if not self.path.exists():
            self.error("file", "not found: %s" % self.path)
            return False
        with zipfile.ZipFile(self.path) as z:
            names = set(z.namelist())
            if "ppt/presentation.xml" not in names:
                self.error("file", "not a PowerPoint package")
                return False
            for name in sorted(names):
                if name.startswith("ppt/slides/slide") and name.endswith(".xml"):
                    self.validate_slide(z, name)
        return not self.errors

    def validate_slide(self, z: zipfile.ZipFile, name: str) -> None:
        slide_label = name.rsplit("/", 1)[-1]
        root = etree.fromstring(z.read(name))
        sp_tree = root.find("p:cSld/p:spTree", NS)
        if sp_tree is None:
            self.error(slide_label, "missing p:cSld/p:spTree")
            return

        shapes: dict[str, etree._Element] = {}
        shape_names: list[str] = []
        for c_nv in sp_tree.iter(qn(P, "cNvPr")):
            shape_id = c_nv.get("id")
            if shape_id is None:
                continue
            if shape_id in shapes:
                self.error(slide_label, "duplicate shape id %s" % shape_id)
            shapes[shape_id] = c_nv
            shape_names.append(c_nv.get("name") or "")
        generated = [n for n in shape_names if n.startswith("LPPFX ")]
        if generated:
            self.add_summary("%s: generated native effect shapes=%d" % (slide_label, len(generated)))

        ext_lst = root.find("p:extLst", NS)
        if ext_lst is not None and ext_lst.find(".//" + qn(LPPT, "slideData")) is not None:
            self.add_summary("%s: LightPPT extension present" % slide_label)

        self.validate_slide_rels(z, name, slide_label, shapes)

        timing = root.find("p:timing", NS)
        if timing is None:
            media_targets = self.media_picture_targets(sp_tree)
            if media_targets:
                self.error(slide_label, "media present but p:timing is missing")
            return

        children = list(root)
        try:
            timing_index = children.index(timing)
            clr_index = children.index(root.find("p:clrMapOvr", NS)) if root.find("p:clrMapOvr", NS) is not None else -1
            ext_index = children.index(ext_lst) if ext_lst is not None else len(children)
            if clr_index >= 0 and timing_index < clr_index:
                self.error(slide_label, "p:timing must follow p:clrMapOvr")
            if timing_index > ext_index:
                self.error(slide_label, "p:timing must precede p:extLst")
        except ValueError:
            self.error(slide_label, "p:timing is not a direct child of p:sld")

        self.validate_timing(slide_label, timing, shapes)

    def validate_slide_rels(
        self,
        z: zipfile.ZipFile,
        name: str,
        slide_label: str,
        shapes: dict[str, etree._Element],
    ) -> None:
        rel_name = posixpath.join(
            posixpath.dirname(name), "_rels", posixpath.basename(name) + ".rels"
        )
        if rel_name not in z.namelist():
            return
        rel_root = etree.fromstring(z.read(rel_name))
        rels: dict[str, etree._Element] = {}
        for rel in rel_root.findall(qn(REL, "Relationship")):
            rid = rel.get("Id")
            if rid:
                rels[rid] = rel

        nv_pr = z.read(name)
        slide_root = etree.fromstring(nv_pr)
        for pic in slide_root.findall("p:cSld/p:spTree/p:pic", NS):
            nv = pic.find("p:nvPicPr/p:nvPr", NS)
            c_nv = pic.find("p:nvPicPr/p:cNvPr", NS)
            if nv is None or c_nv is None:
                continue
            media_tag = None
            link_id = None
            for tag in ("videoFile", "audioFile"):
                node = nv.find("a:" + tag, NS)
                if node is not None:
                    media_tag = tag
                    link_id = node.get(qn(R, "link"))
                    break
            if media_tag is None:
                continue
            shape_id = c_nv.get("id")
            if "-" in media_tag.lower():
                pass
            media_ext = None
            for ext in nv.findall("p:extLst/p:ext", NS):
                if ext.get("uri") == MEDIA_EXT_URI:
                    media_ext = ext
                    break
            if media_ext is None:
                self.error(slide_label, "media shape %s missing p14:media extension" % shape_id)
                continue
            media_node = media_ext.find("p14:media", NS)
            if media_node is None:
                self.error(slide_label, "media shape %s has no p14:media" % shape_id)
                continue
            hlink = c_nv.find("a:hlinkClick", NS)
            if hlink is None or hlink.get("action") != "ppaction://media":
                self.error(slide_label, "media shape %s missing media hyperlink action" % shape_id)
            embed_id = media_node.get(qn(R, "embed"))
            if link_id not in rels:
                self.error(slide_label, "media link relationship %s missing" % link_id)
                continue
            if embed_id not in rels:
                self.error(slide_label, "media embed relationship %s missing" % embed_id)
                continue
            link_rel = rels[link_id]
            embed_rel = rels[embed_id]
            expect_link_type = VIDEO_REL_TYPE if media_tag == "videoFile" else AUDIO_REL_TYPE
            if link_rel.get("Type") != expect_link_type:
                self.error(slide_label, "media link relationship %s has wrong type" % link_id)
            if embed_rel.get("Type") != MEDIA_REL_TYPE:
                self.error(slide_label, "media embed relationship %s has wrong type" % embed_id)
            link_target = posixpath.normpath(posixpath.join("ppt/slides", link_rel.get("Target")))
            embed_target = posixpath.normpath(posixpath.join("ppt/slides", embed_rel.get("Target")))
            if link_target != embed_target:
                self.error(slide_label, "media link/embed targets differ for shape %s" % shape_id)
            if not any(t.startswith("ppt/media/") for t in [link_target]):
                self.error(slide_label, "media shape %s target is not in ppt/media" % shape_id)

    def media_picture_targets(self, sp_tree: etree._Element) -> set[str]:
        targets: set[str] = set()
        for pic in sp_tree.findall("p:pic", NS):
            nv = pic.find("p:nvPicPr/p:nvPr", NS)
            c_nv = pic.find("p:nvPicPr/p:cNvPr", NS)
            if nv is not None and c_nv is not None:
                if nv.find("a:videoFile", NS) is not None or nv.find("a:audioFile", NS) is not None:
                    targets.add(c_nv.get("id"))
        return targets

    def validate_timing(
        self,
        slide_label: str,
        timing: etree._Element,
        shapes: dict[str, etree._Element],
    ) -> None:
        c_tns = timing.findall(".//p:cTn", NS)
        ids: list[str] = []
        for c_tn in c_tns:
            cid = c_tn.get("id")
            if cid is None:
                self.error(slide_label, "cTn missing id")
                continue
            if not cid.isdigit():
                self.error(slide_label, "cTn id is not numeric: %s" % cid)
            ids.append(cid)
        duplicate_ids = sorted({i for i in ids if ids.count(i) > 1})
        if duplicate_ids:
            self.error(slide_label, "duplicate cTn ids: %s" % ", ".join(duplicate_ids))

        root_c_tn = timing.find("p:tnLst/p:par/p:cTn", NS)
        if root_c_tn is None or root_c_tn.get("nodeType") != "tmRoot":
            self.error(slide_label, "missing tmRoot time node")
            return
        root_children = root_c_tn.find("p:childTnLst", NS)
        if root_children is None:
            self.error(slide_label, "tmRoot has no childTnLst")
            return

        for node in root_children:
            if node.tag == qn(P, "seq"):
                self.validate_main_sequence(slide_label, node, shapes)
            elif node.tag in (qn(P, "video"), qn(P, "audio")):
                self.validate_media_timing(slide_label, node, shapes)
            else:
                self.warning(slide_label, "unexpected tmRoot child %s" % local(node.tag))

        bld_lst = timing.find("p:bldLst", NS)
        if bld_lst is not None:
            bld_ids: list[str] = []
            for bld in bld_lst.findall("p:bldP", NS):
                sid = bld.get("spid")
                if sid not in shapes:
                    self.error(slide_label, "bldP references missing shape %s" % sid)
                if bld.get("grpId") != "0":
                    self.error(slide_label, "bldP for shape %s has grpId != 0" % sid)
                bld_ids.append(sid)
            if len(bld_ids) != len(set(bld_ids)):
                self.error(slide_label, "duplicate bldP entries")

        for c_tn in c_tns:
            for sp_tgt in c_tn.findall(".//p:spTgt", NS):
                sid = sp_tgt.get("spid")
                if sid not in shapes:
                    self.error(slide_label, "animation targets missing shape %s" % sid)

    def validate_main_sequence(
        self, slide_label: str, seq: etree._Element, shapes: dict[str, etree._Element]
    ) -> None:
        seq_c_tn = seq.find("p:cTn", NS)
        if seq_c_tn is None or seq_c_tn.get("nodeType") != "mainSeq":
            self.error(slide_label, "p:seq has no mainSeq cTn")
            return
        child = seq_c_tn.find("p:childTnLst", NS)
        if child is None:
            self.error(slide_label, "mainSeq has no childTnLst")
            return
        shape_grp_targets: set[str] = set()
        row_count = 0
        for group in child.findall("p:par", NS):
            group_c_tn = group.find("p:cTn", NS)
            if group_c_tn is None:
                self.error(slide_label, "click group missing cTn")
                continue
            conds = group_c_tn.findall("p:stCondLst/p:cond", NS)
            has_click = len(conds) == 1 and conds[0].get("delay") == "indefinite"
            has_auto = any(c.get("evt") == "onBegin" and c.get("delay") == "0" for c in conds)
            beats = group_c_tn.findall("p:childTnLst/p:par", NS)
            if not beats:
                self.error(slide_label, "click group has no beats")
                continue
            first_row_c_tn = beats[0].find("p:cTn/p:childTnLst/p:par/p:cTn", NS)
            if first_row_c_tn is None:
                self.error(slide_label, "click group first beat has no row")
                continue
            first_node_type = first_row_c_tn.get("nodeType")
            if first_node_type not in NODE_TYPES:
                self.error(slide_label, "row has invalid nodeType %s" % first_node_type)
            if first_node_type == "clickEffect":
                if not has_click:
                    self.error(slide_label, "clickEffect group lacks click start condition")
            elif first_node_type == "afterEffect":
                if not has_auto:
                    self.error(slide_label, "auto group lacks onBegin start condition")
            else:
                self.warning(slide_label, "first row nodeType is %s" % first_node_type)

            previous_delay = -1
            for beat_index, beat in enumerate(beats):
                beat_c_tn = beat.find("p:cTn", NS)
                if beat_c_tn is None:
                    self.error(slide_label, "beat missing cTn")
                    continue
                beat_cond = beat_c_tn.find("p:stCondLst/p:cond", NS)
                if beat_cond is None:
                    self.error(slide_label, "beat missing start condition")
                    continue
                delay_text = beat_cond.get("delay", "0")
                if not delay_text.isdigit():
                    self.error(slide_label, "beat delay is not numeric: %s" % delay_text)
                    continue
                delay = int(delay_text)
                if beat_index == 0 and delay != 0:
                    self.error(slide_label, "first beat delay must be 0")
                if delay < previous_delay:
                    self.error(slide_label, "beat delays go backwards")
                previous_delay = delay
                rows = beat_c_tn.findall("p:childTnLst/p:par", NS)
                if not rows:
                    self.error(slide_label, "beat has no animation rows")
                for row_index, row in enumerate(rows):
                    row_c_tn = row.find("p:cTn", NS)
                    if row_c_tn is None:
                        self.error(slide_label, "animation row missing cTn")
                        continue
                    node_type = row_c_tn.get("nodeType")
                    if node_type not in NODE_TYPES:
                        self.error(slide_label, "row has invalid nodeType %s" % node_type)
                    expected = "clickEffect" if (beat_index == 0 and row_index == 0 and first_node_type == "clickEffect") else (
                        "afterEffect" if row_index == 0 else "withEffect"
                    )
                    if node_type != expected:
                        self.error(
                            slide_label,
                            "row nodeType %s does not match expected %s (beat %d row %d)"
                            % (node_type, expected, beat_index, row_index),
                        )
                    if row_index == 0 and beat_index > 0 and node_type != "afterEffect":
                        self.error(slide_label, "later beat must start with afterEffect")
                    if row_c_tn.get("presetID") is None:
                        self.error(slide_label, "row lacks presetID")
                    if row_c_tn.get("presetClass") not in {"entr", "emph", "exit", "path"}:
                        self.error(slide_label, "row lacks valid presetClass")
                    if row_c_tn.get("presetClass") == "path" and row_c_tn.find(".//p:animMotion", NS) is None:
                        self.error(slide_label, "path animation row has no p:animMotion")
                    if row_c_tn.get("presetSubtype") is None:
                        self.error(slide_label, "row lacks presetSubtype")
                    shape_id = None
                    sp_tgt = row_c_tn.find(".//p:spTgt", NS)
                    if sp_tgt is not None:
                        shape_id = sp_tgt.get("spid")
                    is_shape = False
                    if shape_id in shapes:
                        name = shapes[shape_id].get("name") or ""
                        parent = shapes[shape_id].getparent()
                        while parent is not None and local(parent.tag) not in {"sp", "pic", "cxnSp", "graphicFrame"}:
                            parent = parent.getparent()
                        is_shape = parent is not None and local(parent.tag) == "sp"
                    if shape_id is None:
                        self.error(slide_label, "animation row has no shape target")
                    elif shape_id not in shapes:
                        self.error(slide_label, "animation targets missing shape %s" % shape_id)
                    if is_shape:
                        shape_grp_targets.add(shape_id)
                        if row_c_tn.get("grpId") != "0":
                            self.error(slide_label, "shape-target row %s lacks grpId=0" % shape_id)
                    else:
                        if row_c_tn.get("grpId") is not None:
                            self.warning(
                                slide_label,
                                "picture-target row for shape %s carries grpId" % shape_id,
                            )
                    row_count += 1
        self.add_summary("%s: native animation rows=%d" % (slide_label, row_count))

        bld_lst = timing_owner(self, seq)
        if bld_lst is not None:
            bld_ids = {b.get("spid") for b in bld_lst.findall("p:bldP", NS)}
            if bld_ids != shape_grp_targets:
                self.error(
                    slide_label,
                    "bldLst does not match animated p:sp targets: bld=%s targets=%s"
                    % (",".join(sorted(bld_ids)), ",".join(sorted(shape_grp_targets))),
                )

    def validate_media_timing(
        self, slide_label: str, node: etree._Element, shapes: dict[str, etree._Element]
    ) -> None:
        media = node.find("p:cMediaNode", NS)
        if media is None:
            self.error(slide_label, "media time node has no cMediaNode")
            return
        c_tn = media.find("p:cTn", NS)
        if c_tn is None:
            self.error(slide_label, "media time node has no cTn")
            return
        condition = c_tn.find("p:stCondLst/p:cond", NS)
        if condition is None:
            self.error(slide_label, "media cTn missing start condition")
        target = media.find("p:tgtEl/p:spTgt", NS)
        if target is None:
            self.error(slide_label, "media time node missing shape target")
            return
        shape_id = target.get("spid")
        if shape_id not in shapes:
            self.error(slide_label, "media timing targets missing shape %s" % shape_id)
        else:
            if local(shapes[shape_id].getparent().getparent().tag) != "pic":
                self.error(slide_label, "media timing target %s is not a picture" % shape_id)
        self.add_summary("%s: native media timing for shape %s" % (slide_label, shape_id))


def timing_owner(validator: Validator, seq: etree._Element) -> etree._Element | None:
    # Walk from p:seq up to the p:timing element.
    node = seq
    while node is not None and local(node.tag) != "timing":
        node = node.getparent()
    if node is None:
        return None
    return node.find("p:bldLst", NS)


def main() -> int:
    if len(sys.argv) != 2:
        print("usage: validate_native_pptx.py path/to/file.pptx")
        return 2
    validator = Validator(Path(sys.argv[1]))
    ok = validator.validate()
    for line in validator.summary:
        print("INFO:", line)
    for line in validator.warnings:
        print("WARN:", line)
    for line in validator.errors:
        print("ERROR:", line)
    print("RESULT:", "PASS" if ok else "FAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
