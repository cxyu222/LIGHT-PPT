import os
from pptx import Presentation
import zipfile

path = os.environ["PPTX_PATH"]
prs = Presentation(path)
print("slides", len(prs.slides), "size_emu", prs.slide_width, prs.slide_height)
for i, slide in enumerate(prs.slides, 1):
    names = [s.name for s in slide.shapes]
    texts = [s.text.replace("\n", " | ")[:60] for s in slide.shapes if getattr(s, "has_text_frame", False) and s.text.strip()]
    print("slide", i, "shapes", len(slide.shapes), "names", names)
    print("  texts", texts)

with zipfile.ZipFile(path) as z:
    xml = z.read("ppt/slides/slide3.xml").decode("utf-8")
    print("slide3 extLst", "lppt:slideData" in xml,
          "anim", xml.count("<lppt:anim"),
          "chart", xml.count("<lppt:chart"),
          "media", xml.count("<lppt:media"))
    print("media parts", [n for n in z.namelist() if n.startswith("ppt/media/")])
    print("slide3 rels", z.read("ppt/slides/_rels/slide3.xml.rels").decode("utf-8")[:900])
