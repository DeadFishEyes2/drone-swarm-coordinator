"""
Recon CV server: the image analysis done by the PATR "server" on every image set a Recon drone uploads.

    python cv_server.py                      # serves http://127.0.0.1:8765 with models/patr_yolo.pt
    python cv_server.py --save-dir frames    # also saves every analysed frame with its boxes drawn

The Unity replay viewer finds it automatically; without it the viewer falls back to the calibrated
statistical detector (and says so on screen).

API (localhost only):
    GET  /health  -> {"ok": true, "model": "...", "classes": {"0": "military_vehicle", ...}}
    POST /detect  body = JPEG/PNG bytes
                  -> {"detections": [{"cls": 0, "name": "military_vehicle", "conf": 0.93,
                                      "x1": .., "y1": .., "x2": .., "y2": ..}, ...],   # pixels, origin top-left
                      "ms": 41.2}
"""
import argparse
import json
import pathlib
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import cv2
import numpy as np
from ultralytics import YOLO

HERE = pathlib.Path(__file__).resolve().parent
COLORS = {0: (40, 40, 255), 1: (255, 200, 40)}   # BGR: military red, civilian cyan


class Detector:
    def __init__(self, model_path, imgsz, conf, save_dir):
        self.model = YOLO(model_path)
        self.model_path = model_path
        self.imgsz = imgsz
        self.conf = conf
        self.names = self.model.names
        self.lock = threading.Lock()
        self.save_dir = pathlib.Path(save_dir) if save_dir else None
        self.count = 0
        if self.save_dir:
            self.save_dir.mkdir(parents=True, exist_ok=True)
        # warm-up so the first real request is not slow
        self.model.predict(np.zeros((imgsz, imgsz, 3), np.uint8), imgsz=imgsz, device="cpu", verbose=False)

    def detect(self, data):
        img = cv2.imdecode(np.frombuffer(data, np.uint8), cv2.IMREAD_COLOR)
        if img is None:
            raise ValueError("not an image")
        t0 = time.perf_counter()
        with self.lock:
            r = self.model.predict(img, imgsz=self.imgsz, conf=self.conf, iou=0.5, device="cpu", verbose=False)[0]
        ms = (time.perf_counter() - t0) * 1000.0
        dets = []
        for (x1, y1, x2, y2), c, k in zip(r.boxes.xyxy.tolist(), r.boxes.conf.tolist(), r.boxes.cls.tolist()):
            k = int(k)
            dets.append({"cls": k, "name": self.names[k], "conf": round(float(c), 4),
                         "x1": round(x1, 1), "y1": round(y1, 1), "x2": round(x2, 1), "y2": round(y2, 1)})
        if self.save_dir:
            self.save(img, dets)
        return {"detections": dets, "ms": round(ms, 1)}

    def save(self, img, dets):
        out = img.copy()
        for d in dets:
            if d["conf"] < 0.25:
                continue
            col = COLORS.get(d["cls"], (255, 255, 255))
            p1, p2 = (int(d["x1"]), int(d["y1"])), (int(d["x2"]), int(d["y2"]))
            cv2.rectangle(out, p1, p2, col, 2)
            cv2.putText(out, "%s %.2f" % (d["name"].split("_")[0], d["conf"]), (p1[0], max(12, p1[1] - 4)),
                        cv2.FONT_HERSHEY_SIMPLEX, 0.45, col, 1, cv2.LINE_AA)
        self.count += 1
        cv2.imwrite(str(self.save_dir / ("frame_%04d.jpg" % self.count)), out)


def make_handler(det):
    class Handler(BaseHTTPRequestHandler):
        def _send(self, code, obj):
            body = json.dumps(obj).encode("utf-8")
            self.send_response(code)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            if self.path.startswith("/health"):
                self._send(200, {"ok": True, "model": str(det.model_path),
                                 "classes": {str(k): v for k, v in det.names.items()}})
            else:
                self._send(404, {"error": "unknown path"})

        def do_POST(self):
            if not self.path.startswith("/detect"):
                self._send(404, {"error": "unknown path"})
                return
            try:
                n = int(self.headers.get("Content-Length", "0"))
                self._send(200, det.detect(self.rfile.read(n)))
            except Exception as e:  # report, keep serving
                self._send(400, {"error": str(e)})

        def log_message(self, fmt, *args):
            pass  # quiet

    return Handler


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", default=str(HERE / "models" / "patr_yolo.pt"))
    ap.add_argument("--port", type=int, default=8765)
    ap.add_argument("--imgsz", type=int, default=640)
    ap.add_argument("--conf", type=float, default=0.05, help="keep low: the viewer uses the graded confidence")
    ap.add_argument("--save-dir", default=None)
    args = ap.parse_args()

    det = Detector(args.model, args.imgsz, args.conf, args.save_dir)
    server = ThreadingHTTPServer(("127.0.0.1", args.port), make_handler(det))
    print("PATR CV server on http://127.0.0.1:%d  model=%s  classes=%s" % (args.port, args.model, det.names), flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
