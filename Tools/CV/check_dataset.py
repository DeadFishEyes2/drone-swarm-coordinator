"""
Sanity check of the synthetic dataset: label statistics and a preview grid with the boxes drawn.

    python check_dataset.py [--dataset dataset] [--out dataset_preview.jpg] [--n 16]
"""
import argparse
import pathlib
import random

import cv2
import numpy as np

HERE = pathlib.Path(__file__).resolve().parent
COLORS = {0: (40, 40, 255), 1: (255, 200, 40)}
NAMES = {0: "military", 1: "civilian"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dataset", default=str(HERE / "dataset"))
    ap.add_argument("--out", default=str(HERE / "dataset_preview.jpg"))
    ap.add_argument("--n", type=int, default=16)
    args = ap.parse_args()
    root = pathlib.Path(args.dataset)

    stats = {0: [], 1: []}
    empty = 0
    labels = sorted((root / "labels").rglob("*.txt"))
    for lf in labels:
        rows = [r.split() for r in lf.read_text().splitlines() if r.strip()]
        if not rows:
            empty += 1
        for r in rows:
            stats[int(r[0])].append((float(r[3]) * 640, float(r[4]) * 640))
    print("images: %d   without vehicles: %d" % (len(labels), empty))
    for k, v in stats.items():
        if v:
            a = np.array(v)
            print("  %-9s boxes: %5d   width px median %.0f (5%% %.0f, 95%% %.0f)" %
                  (NAMES[k], len(v), np.median(a[:, 0]), np.percentile(a[:, 0], 5), np.percentile(a[:, 0], 95)))

    random.seed(1)
    picks = random.sample(labels, min(args.n, len(labels)))
    tiles = []
    for lf in picks:
        img_path = root / "images" / lf.parent.name / (lf.stem + ".jpg")
        img = cv2.imread(str(img_path))
        for r in lf.read_text().splitlines():
            if not r.strip():
                continue
            c, cx, cy, w, h = r.split()
            c = int(c)
            cx, cy, w, h = (float(v) * 640 for v in (cx, cy, w, h))
            cv2.rectangle(img, (int(cx - w / 2), int(cy - h / 2)), (int(cx + w / 2), int(cy + h / 2)), COLORS[c], 2)
        tiles.append(cv2.resize(img, (320, 320)))
    while len(tiles) % 4:
        tiles.append(np.zeros_like(tiles[0]))
    grid = np.vstack([np.hstack(tiles[i:i + 4]) for i in range(0, len(tiles), 4)])
    cv2.imwrite(args.out, grid)
    print("preview ->", args.out)


if __name__ == "__main__":
    main()
