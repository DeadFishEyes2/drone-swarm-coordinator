"""
Builds the drone-modelling textbook PDF from content/*.html (no LaTeX needed).

  python build.py            -> figures (if missing), equations, book.html, Drone_Modelling_Textbook.pdf

Markup used in content/*.html (on top of normal HTML):
  <chapter id="x" title="...">            starts a numbered chapter (new page)
  <h2 id="x">Title</h2>, <h3>Title</h3>   numbered sections / unnumbered subsections
  <m>tex</m>                              inline math (matplotlib mathtext, STIX fonts)
  <eq id="x">tex</eq>                     numbered display equation; lines split by \\, aligned at &
  <eq nonum>tex</eq>                      unnumbered display equation
  \mat{a & b \\ c & d}                    a bracketed matrix inside <eq>
  <fig id="x" src="file.svg" w="80">caption</fig>
  <tbl id="x" caption="...">  <table>...</table>  </tbl>
  <box kind="key|analogy|example|code|warn" title="...">...</box>
  <ref eq="x"/> <ref fig="x"/> <ref tab="x"/> <ref ch="x"/> <ref sec="x"/>
"""
import hashlib
import html
import os
import re
import subprocess
import sys

import matplotlib

matplotlib.use("Agg")
matplotlib.rcParams["mathtext.fontset"] = "stix"
from matplotlib.font_manager import FontProperties  # noqa: E402
from matplotlib.mathtext import MathTextParser, math_to_image  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
CONTENT = os.path.join(HERE, "content")
FIGS = os.path.join(HERE, "figs")
EQS = os.path.join(HERE, "build", "eq")
OUT_HTML = os.path.join(HERE, "build", "book.html")
OUT_PDF = os.path.join(HERE, "Drone_Modelling_Textbook.pdf")
CHROME = [r"C:\Program Files\Google\Chrome\Application\chrome.exe",
          r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"]
os.makedirs(EQS, exist_ok=True)

_parser = MathTextParser("path")
INLINE_PT, DISPLAY_PT = 11.6, 12.4


def math_img(tex, size, cls):
    """Renders tex to an SVG file (cached by hash) and returns an <img> tag aligned on the baseline."""
    tex = " ".join(tex.strip().splitlines())
    s = "$" + tex + "$"
    key = hashlib.md5(("%s|%s" % (size, s)).encode()).hexdigest()[:16]
    path = os.path.join(EQS, key + ".svg")
    prop = FontProperties(size=size)
    try:
        w, h, d, _, _ = _parser.parse(s, dpi=72, prop=prop)
    except Exception as e:
        raise SystemExit("mathtext failed on: %r\n%s" % (tex, e))
    if not os.path.exists(path):
        math_to_image(s, path, prop=prop, dpi=72, format="svg")
    rel = os.path.relpath(path, os.path.dirname(OUT_HTML)).replace("\\", "/")
    return '<img class="%s" src="%s" style="width:%.2fpt;height:%.2fpt;vertical-align:-%.2fpt" alt="%s">' % (
        cls, rel, w, h, d, html.escape(tex, quote=True))


def split_top(s, sep):
    """Splits s on sep, ignoring separators nested inside braces."""
    out, depth, cur, i = [], 0, "", 0
    while i < len(s):
        c = s[i]
        if c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
        if depth == 0 and s.startswith(sep, i):
            out.append(cur)
            cur = ""
            i += len(sep)
            continue
        cur += c
        i += 1
    out.append(cur)
    return out


def find_mat(s):
    i = s.find(r"\mat{")
    if i < 0:
        return None
    j, depth = i + 5, 1
    while depth:
        if s[j] == "{":
            depth += 1
        elif s[j] == "}":
            depth -= 1
        j += 1
    return i, j, s[i + 5:j - 1]


def display_line(tex):
    """One display line -> HTML: mathtext pieces with matrices laid out as HTML tables."""
    parts = []
    tex = tex.replace("\\frac{", "\\dfrac{")
    while True:
        m = find_mat(tex)
        if not m:
            break
        i, j, body = m
        if tex[:i].strip():
            parts.append(math_img(tex[:i], DISPLAY_PT, "dm"))
        rows = [split_top(r, "&") for r in split_top(body, r"\\")]
        cells = "".join("<tr>%s</tr>" % "".join("<td>%s</td>" % (math_img(c, DISPLAY_PT, "dm") if c.strip() else "")
                                                 for c in r) for r in rows)
        parts.append('<span class="mat"><table>%s</table></span>' % cells)
        tex = tex[j:]
    if tex.strip():
        parts.append(math_img(tex, DISPLAY_PT, "dm"))
    return "".join(parts)


class Book:
    def __init__(self):
        self.labels = {}       # ("eq", id) -> "3.4"
        self.toc = []          # (level, number, title, anchor)

    # ------------------------------------------------------------ pass 1: numbering
    def number(self, src):
        ch = 0
        counters = {}
        out = []
        pos = 0
        pat = re.compile(r'<chapter\s+id="([^"]+)"\s+title="([^"]+)"(\s+nonum)?\s*>|<h2(?:\s+id="([^"]*)")?>(.*?)</h2>|'
                         r'<eq(\s+nonum)?(?:\s+id="([^"]*)")?>|<fig\s+id="([^"]+)"|<tbl\s+id="([^"]+)"', re.S)
        for m in pat.finditer(src):
            out.append(src[pos:m.start()])
            pos = m.end()
            if m.group(1):
                nonum = bool(m.group(3))
                if nonum:
                    num = ""
                else:
                    ch += 1
                    num = str(ch)
                counters = {"eq": 0, "fig": 0, "tab": 0, "sec": 0}
                self.labels[("ch", m.group(1))] = num
                anchor = "ch-" + m.group(1)
                self.toc.append((1, num, m.group(2), anchor))
                head = ('<h1 id="%s" class="chapter">%s<span class="chtitle">%s</span></h1>'
                        % (anchor, ('<span class="chnum">Chapter %s</span>' % num) if num else "", m.group(2)))
                out.append('<section class="chap">' + head)
                self._chnum = num
                continue
            if m.group(5) is not None:
                counters["sec"] += 1
                num = "%s.%d" % (self._chnum, counters["sec"]) if self._chnum else ""
                sid = m.group(4) or "s-%s" % num.replace(".", "-")
                if m.group(4):
                    self.labels[("sec", m.group(4))] = num
                anchor = "sec-" + sid
                self.toc.append((2, num, m.group(5), anchor))
                out.append('<h2 id="%s"><span class="secnum">%s</span>%s</h2>' % (anchor, num, m.group(5)))
                continue
            if m.group(0).startswith("<eq"):
                if m.group(6):
                    out.append('<eq data-num="">')
                else:
                    counters["eq"] += 1
                    num = "%s.%d" % (self._chnum, counters["eq"])
                    if m.group(7):
                        self.labels[("eq", m.group(7))] = num
                    out.append('<eq data-num="%s" data-id="%s">' % (num, m.group(7) or ""))
                continue
            if m.group(8):
                counters["fig"] += 1
                num = "%s.%d" % (self._chnum, counters["fig"])
                self.labels[("fig", m.group(8))] = num
                out.append('<fig id="%s" data-num="%s"' % (m.group(8), num))
                continue
            if m.group(9):
                counters["tab"] += 1
                num = "%s.%d" % (self._chnum, counters["tab"])
                self.labels[("tab", m.group(9))] = num
                out.append('<tbl id="%s" data-num="%s"' % (m.group(9), num))
                continue
        out.append(src[pos:])
        src = "".join(out)
        src = src.replace("</chapter>", "</section>")
        return src

    # ------------------------------------------------------------ pass 2: rendering
    def render(self, src):
        def eq(m):
            num, eid, body = m.group(1), m.group(2), html.unescape(m.group(3))
            lines = [l for l in split_top(body.strip(), r"\\") if l.strip()]
            rows = []
            aligned = any(len(split_top(l, "&")) > 1 for l in lines)
            for l in lines:
                if aligned:
                    parts = split_top(l, "&")
                    a, b = parts[0], "&".join(parts[1:])
                    rows.append('<tr><td class="l">%s</td><td class="r">%s</td></tr>'
                                % (display_line(a) if a.strip() else "", display_line(b) if b.strip() else ""))
                else:
                    rows.append('<tr><td class="c" colspan="2">%s</td></tr>' % display_line(l))
            tag = '<span class="eqnum">(%s)</span>' % num if num else ""
            idattr = ' id="eq-%s"' % eid if eid else ""
            return '<div class="eq"%s><table class="eqt">%s</table>%s</div>' % (idattr, "".join(rows), tag)

        src = re.sub(r'<eq data-num="([^"]*)"(?: data-id="([^"]*)")?>(.*?)</eq>', eq, src, flags=re.S)
        src = re.sub(r"<m>(.*?)</m>", lambda m: math_img(html.unescape(m.group(1)), INLINE_PT, "im"), src, flags=re.S)

        def fig(m):
            fid, num, attrs, cap = m.group(1), m.group(2), m.group(3), m.group(4)
            srcf = re.search(r'src="([^"]+)"', attrs).group(1)
            w = re.search(r'w="([^"]+)"', attrs)
            w = w.group(1) if w else "85"
            rel = os.path.relpath(os.path.join(FIGS, srcf), os.path.dirname(OUT_HTML)).replace("\\", "/")
            return ('<figure id="fig-%s"><img src="%s" style="width:%s%%"><figcaption><b>Figure %s.</b> %s</figcaption></figure>'
                    % (fid, rel, w, num, cap.strip()))

        src = re.sub(r'<fig id="([^"]+)" data-num="([^"]+)"([^>]*)>(.*?)</fig>', fig, src, flags=re.S)

        def tbl(m):
            tid, num, attrs, body = m.group(1), m.group(2), m.group(3), m.group(4)
            cap = re.search(r'caption="([^"]*)"', attrs)
            cap = cap.group(1) if cap else ""
            return ('<div class="tbl" id="tab-%s"><div class="tcap"><b>Table %s.</b> %s</div>%s</div>' % (tid, num, cap, body))

        src = re.sub(r'<tbl id="([^"]+)" data-num="([^"]+)"([^>]*)>(.*?)</tbl>', tbl, src, flags=re.S)

        titles = {"key": "Key idea", "analogy": "For the control engineer", "example": "Worked example",
                  "code": "In the PATR code", "warn": "Watch out"}

        def box(m):
            kind = m.group(1)
            t = m.group(2) if m.group(2) else ""
            head = titles.get(kind, kind.title()) + (": " + t if t else "")
            return '<div class="box %s"><div class="boxhead">%s</div>%s</div>' % (kind, head, m.group(3))

        src = re.sub(r'<box kind="([a-z]+)"(?:\s+title="([^"]*)")?>(.*?)</box>', box, src, flags=re.S)

        def ref(m):
            kind, rid = m.group(1), m.group(2)
            num = self.labels.get((kind, rid))
            if num is None:
                print("WARNING: unresolved ref", kind, rid)
                num = "??"
            pre = {"eq": "", "fig": "Figure ", "tab": "Table ", "ch": "Chapter ", "sec": "Section "}[kind]
            anchor = {"eq": "eq-", "fig": "fig-", "tab": "tab-", "ch": "ch-", "sec": "sec-"}[kind] + rid
            txt = "(%s)" % num if kind == "eq" else pre + num
            return '<a class="ref" href="#%s">%s</a>' % (anchor, txt)

        src = re.sub(r'<ref (eq|fig|tab|ch|sec)="([^"]+)"\s*/>', ref, src)
        return src

    def toc_html(self, pages=None):
        rows = []
        for level, num, title, anchor in self.toc:
            pg = pages.get(anchor, "") if pages else ""
            cls = "t1" if level == 1 else "t2"
            rows.append('<div class="%s"><a href="#%s"><span class="tn">%s</span><span class="tt">%s</span>'
                        '<span class="dots"></span><span class="tp">%s</span></a></div>' % (cls, anchor, num, title, pg))
        return '<section class="toc"><h1 class="chapter"><span class="chtitle">Contents</span></h1>%s</section>' % "".join(rows)


def chrome():
    for c in CHROME:
        if os.path.exists(c):
            return c
    raise SystemExit("Chrome/Edge not found")


def print_pdf(html_path, pdf_path):
    cmd = [chrome(), "--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--generate-pdf-document-outline",
           "--allow-file-access-from-files", "--virtual-time-budget=20000",
           "--print-to-pdf=" + pdf_path, "file:///" + html_path.replace("\\", "/")]
    subprocess.run(cmd, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=600)


def page_map(pdf_path, book):
    """Finds the page of every TOC entry by searching the PDF text for its heading."""
    from pypdf import PdfReader
    r = PdfReader(pdf_path)
    texts = [re.sub(r"\s+", " ", (p.extract_text() or "")).lower() for p in r.pages]
    # body starts at the first page (after the title page) that is not part of the table of contents
    first = next((i for i in range(1, len(texts)) if "this book has one job" in texts[i]), 2)
    pages, start = {}, first
    for level, num, title, anchor in book.toc:
        title_l = re.sub(r"\s+", " ", title.lower())
        if level == 1 and num:
            needles = ["chapter %s %s" % (num, title_l[:25])]
        elif num:
            needles = ["%s %s" % (num, title_l[:30]), "%s%s" % (num, title_l[:30])]
        else:
            needles = [title_l[:30]]
        for i in range(start, len(texts)):
            if any(n in texts[i] for n in needles):
                pages[anchor] = str(i + 1)
                start = i
                break
    return pages


def main():
    if not os.path.isdir(FIGS) or "--figs" in sys.argv:
        subprocess.run([sys.executable, os.path.join(HERE, "figures.py")], check=True)
    files = sorted(f for f in os.listdir(CONTENT) if f.endswith(".html"))
    src = "\n".join(open(os.path.join(CONTENT, f), encoding="utf-8").read() for f in files)
    book = Book()
    src = book.number(src)
    body = book.render(src)
    css = open(os.path.join(HERE, "style.css"), encoding="utf-8").read()
    title = open(os.path.join(HERE, "title.html"), encoding="utf-8").read()

    def write(pages):
        doc = ('<!doctype html><html lang="en"><head><meta charset="utf-8"><title>Modelling Drones</title>'
               '<style>%s</style></head><body>%s%s%s</body></html>' % (css, title, book.toc_html(pages), body))
        with open(OUT_HTML, "w", encoding="utf-8") as f:
            f.write(doc)

    write(None)
    print_pdf(OUT_HTML, OUT_PDF)
    pages = page_map(OUT_PDF, book)
    write(pages)
    print_pdf(OUT_HTML, OUT_PDF)
    from pypdf import PdfReader
    n = len(PdfReader(OUT_PDF).pages)
    missing = [t for (_, _, t, a) in book.toc if a not in pages]
    print("PDF:", OUT_PDF, n, "pages;", len(book.labels), "labels;", "TOC entries without page:", missing[:8])


if __name__ == "__main__":
    main()
