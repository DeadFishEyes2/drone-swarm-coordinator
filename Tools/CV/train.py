"""
Train the Recon detector (YOLO) on the synthetic dataset rendered by the Unity simulator.

    python train.py                       # defaults below, about 1 h on a 6-core CPU
    python train.py --epochs 10 --imgsz 512   # quicker, a bit less accurate

The dataset comes from:
    Unity.exe -batchmode -projectPath "My project" -executeMethod PatrBatch.Dataset -patrDataset Tools/CV/dataset -patrCount 1200

Output: models/patr_yolo.pt (best weights, used by cv_server.py) and the training report in runs/patr/
(results.png, confusion matrix, example predictions).
"""
import argparse
import pathlib
import shutil

from ultralytics import YOLO

HERE = pathlib.Path(__file__).resolve().parent


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", default=str(HERE / "dataset" / "data.yaml"))
    ap.add_argument("--model", default="yolo11n.pt", help="COCO-pretrained starting point (downloaded once, ~5 MB)")
    ap.add_argument("--epochs", type=int, default=30)
    ap.add_argument("--imgsz", type=int, default=640)
    ap.add_argument("--batch", type=int, default=16)
    ap.add_argument("--device", default="cpu", help="'cpu' (the RX 580 has no CUDA)")
    args = ap.parse_args()

    (HERE / "models").mkdir(exist_ok=True)
    model = YOLO(str(HERE / "models" / args.model) if (HERE / "models" / args.model).exists() else args.model)
    results = model.train(
        data=args.data,
        epochs=args.epochs,
        imgsz=args.imgsz,
        batch=args.batch,
        device=args.device,
        workers=4,
        cache="ram",
        patience=10,
        project=str(HERE / "runs"),
        name="patr",
        exist_ok=True,
        seed=0,
        # aerial imagery: any orientation is plausible, colours vary with light
        fliplr=0.5,
        flipud=0.5,
        degrees=10.0,
        hsv_v=0.35,
        close_mosaic=5,
        plots=True,
    )

    best = pathlib.Path(results.save_dir) / "weights" / "best.pt"
    target = HERE / "models" / "patr_yolo.pt"
    shutil.copy(best, target)
    print("best weights ->", target)

    metrics = YOLO(str(target)).val(data=args.data, imgsz=args.imgsz, device=args.device, plots=False, verbose=False)
    names = metrics.names
    print("mAP50 (all) = %.3f   mAP50-95 = %.3f" % (metrics.box.map50, metrics.box.map))
    for i, c in enumerate(metrics.box.ap_class_index):
        print("  %-18s AP50 = %.3f" % (names[int(c)], metrics.box.ap50[i]))


if __name__ == "__main__":
    main()
