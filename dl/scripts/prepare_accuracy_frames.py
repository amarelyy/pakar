"""Cut one frame per second from the demo clips and draw review images for labelling the slots by eye.

    python dl/scripts/prepare_accuracy_frames.py --output artifacts/accuracy

Needs opencv-python-headless. The frames are read by
    dotnet run --project tools/Pakar.AiValidation -c Release -- --accuracy <model> <output> <labels> <manifest>
"""
import argparse
import json
from pathlib import Path

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
DEMO = ROOT / "docs" / "ai" / "four-zone-10-rois"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--output", default=str(ROOT / "artifacts" / "accuracy"))
    parser.add_argument("--sheet-step", type=int, default=3, help="seconds between the frames of a review image")
    options = parser.parse_args()
    output = Path(options.output)
    output.mkdir(parents=True, exist_ok=True)

    manifest = json.loads((DEMO / "manifest.json").read_text(encoding="utf-8"))
    frames = []
    for zone in manifest:
        capture = cv2.VideoCapture(str(DEMO / "videos" / zone["videoFile"]))
        rate = capture.get(cv2.CAP_PROP_FPS)
        total = int(capture.get(cv2.CAP_PROP_FRAME_COUNT))
        tiles = []
        for second in range(int(total / rate)):
            capture.set(cv2.CAP_PROP_POS_FRAMES, round(second * rate))
            read, image = capture.read()
            if not read:
                break
            name = f"{zone['zone']}-{second:03d}.png"
            cv2.imwrite(str(output / name), image)
            frames.append({"file": name, "zone": zone["zone"], "seconds": second})
            if second % options.sheet_step == 0:
                marked = image.copy()
                height, width = marked.shape[:2]
                for slot in zone["slots"]:
                    points = np.array([[x * width, y * height] for x, y in slot["points"]], dtype=np.int32)
                    cv2.polylines(marked, [points], True, (0, 255, 255), 2)
                    cv2.putText(marked, slot["spotNumber"][-2:], tuple(points[0] + [4, 22]),
                                cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 255, 255), 2)
                cv2.putText(marked, f"{zone['zone']} t={second}s", (20, 50), cv2.FONT_HERSHEY_SIMPLEX, 1.4,
                            (0, 0, 255), 3)
                tiles.append(cv2.resize(marked, (640, 360)))
        for page, start in enumerate(range(0, len(tiles), 6)):
            group = tiles[start:start + 6]
            group += [np.zeros_like(group[0])] * (6 - len(group))
            sheet = np.vstack([np.hstack(group[row:row + 2]) for row in range(0, 6, 2)])
            cv2.imwrite(str(output / f"sheet-{zone['zone']}-{page + 1}.jpg"), sheet)

    (output / "frames.json").write_text(json.dumps(frames, indent=1), encoding="utf-8")
    print(f"{len(frames)} frames in {output}")


if __name__ == "__main__":
    main()
