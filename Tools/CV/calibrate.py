"""
Fit the statistical stand-in detector (Patr.Core.StatisticalDetector, used by headless batch runs)
to the scores the real YOLO detector gives on rendered Recon frames.

1. start the CV server:      python cv_server.py
2. score random Recon views: Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Calibrate
                                       -patrCalibrate Tools/CV/calibration.csv -patrCount 300
3. fit (and optionally write the values into Recon.cs):
                             python calibrate.py [--csv calibration.csv] [--write] [--plot calibration.png]

Model (Johnson-criteria style, in pixels across the target):
    px = TargetSizeM * image_px / (2 * slant * tan(hfov / 2))
    q  = QMax / (1 + exp((P50 - px) / PScale)),  times LowElevationFactor below LowElevationDeg,
plus uniform look-to-look noise of +-Noise. Shots whose pointing error pushes the target towards the frame
edge are left out of the fit (the C# model handles them separately).
"""
import argparse
import pathlib
import re

import numpy as np

HERE = pathlib.Path(__file__).resolve().parent
RECON_CS = HERE.parent.parent / "My project" / "Assets" / "Scripts" / "Core" / "Recon.cs"
TARGET_M = 8.0
LOW_ELEV = 20.0


def pixels(d):
    return TARGET_M * d["image_px"] / (2.0 * d["slant_m"] * np.tan(np.radians(d["hfov_deg"]) / 2.0))


def model(px, qmax, p50, ps):
    return qmax / (1.0 + np.exp((p50 - px) / ps))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--csv", default=str(HERE / "calibration.csv"))
    ap.add_argument("--write", action="store_true", help="write the fitted values into Core/Recon.cs")
    ap.add_argument("--plot", default=None, help="save a plot of scores vs pixels-on-target")
    args = ap.parse_args()

    d = np.genfromtxt(args.csv, delimiter=",", names=True)
    if np.any(d["simulated"] > 0):
        print("warning: %d rows were scored by the simulated detector (CV server offline)" % int(np.sum(d["simulated"] > 0)))
    px_all = pixels(d)
    err = np.hypot(d["pan_err_deg"], d["tilt_err_deg"])
    in_frame = err < 0.6 * d["hfov_deg"] / 2
    fit = in_frame & (d["elevation_deg"] >= LOW_ELEV)
    px, q = px_all[fit], d["score"][fit]
    print("shots: %d, used for the fit: %d, pixels on target %.0f..%.0f, mean score %.3f" % (len(d), fit.sum(), px.min(), px.max(), q.mean()))

    best = (1e9, None)
    for qmax in np.linspace(0.5, 0.99, 50):
        for p50 in np.linspace(2, 40, 77):
            for ps in np.linspace(0.5, 15, 30):
                e = np.mean((model(px, qmax, p50, ps) - q) ** 2)
                if e < best[0]:
                    best = (e, (qmax, p50, ps))
    qmax, p50, ps = best[1]
    # look-to-look noise from the plateau (in the steep part the scatter mostly reflects the slope itself)
    pred_fit = model(px, qmax, p50, ps)
    plateau = pred_fit > 0.97 * qmax
    resid = (q - pred_fit)[plateau] if plateau.sum() >= 10 else q - pred_fit
    noise = float(np.clip(np.std(resid) * np.sqrt(3.0), 0.02, 0.35))

    low = in_frame & (d["elevation_deg"] < LOW_ELEV)
    if low.sum() >= 5:
        pred = model(px_all[low], qmax, p50, ps)
        low_factor = float(np.clip(np.sum(d["score"][low] * pred) / max(1e-9, np.sum(pred * pred)), 0.1, 1.0))
    else:
        low_factor = 0.65

    print("QMax = %.3f   P50 = %.1f px   PScale = %.1f px   LowElevationFactor = %.2f   Noise = %.3f   (rms error %.3f)"
          % (qmax, p50, ps, low_factor, noise, np.sqrt(best[0])))
    for p in (5, 8, 10, 12, 15, 20, 30, 45):
        print("  %3d px on target -> q = %.2f" % (p, model(p, qmax, p50, ps)))

    if args.plot:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
        xs = np.linspace(0, max(60, px_all.max()), 300)
        plt.figure(figsize=(6, 4))
        plt.scatter(px_all[fit], d["score"][fit], s=8, alpha=0.5, label="YOLO score per frame")
        plt.plot(xs, model(xs, qmax, p50, ps), "r", label="fitted model")
        plt.xlabel("pixels across the target (8 m vehicle)")
        plt.ylabel("detection confidence q")
        plt.ylim(0, 1)
        plt.legend()
        plt.tight_layout()
        plt.savefig(args.plot, dpi=120)
        print("plot ->", args.plot)

    if args.write:
        src = RECON_CS.read_text(encoding="utf-8")
        for name, val in (("QMax", "%.3f" % qmax), ("P50", "%.1f" % p50), ("PScale", "%.1f" % ps),
                          ("LowElevationFactor", "%.2f" % low_factor), ("Noise", "%.3f" % noise)):
            src, n = re.subn(r"(public double [^;]*\b%s = )[0-9.]+" % name, r"\g<1>" + val, src, count=1)
            if n != 1:
                raise SystemExit("could not find %s in %s" % (name, RECON_CS))
        RECON_CS.write_text(src, encoding="utf-8", newline="\n")
        print("written to", RECON_CS)


if __name__ == "__main__":
    main()
