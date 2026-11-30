# Accuracy of the two AI models

Measured or read on 2026-11-30. Read the limits of each section before quoting a number.

| Model | Task | Headline result | What the result does not show |
| --- | --- | --- | --- |
| Slot detection (YOLOv8n, ONNX) | Is a parking slot occupied or empty? | 99.4 % of 1,380 slot decisions right on the demo clips; precision 96.0 % and recall 94.9 % on the training validation set | Accuracy on the real parking areas of the faculty |
| Busy-hour prediction (SVR) | Share of slots taken by zone, hour and day type | Mean absolute error 1.68 percentage points on the newest 7 days | Accuracy on real parking: the data is simulated |

## 1. Slot detection

### Model

| Item | Value |
| --- | --- |
| Architecture | YOLOv8n, two classes (`empty`, `occupied`), input 640 x 640 |
| Source file | `pakarmodelsenpro.pt`, SHA-256 `1b5b8f3b662146c5259710f83c0eb198bb982f96f815c6d59e9e2681a99c5272` |
| Deployed file | `best.onnx`, SHA-256 starting `e9cf2eaa`, exported from the file above |
| Training | 2026-09-21, 50 epochs from `yolov8n.pt`, batch 16, Ultralytics 8.4.157 |
| Training data | A folder named `Parking-Space-1`. The dataset's origin, size and split are not recorded in the repository |

The project worksheets name YOLO26n. The team accepted YOLOv8n on 2026-11-30.

### Scores stored in the model file (validation set of the training run)

| Metric | Last epoch |
| --- | --- |
| Precision | 95.96 % |
| Recall | 94.88 % |
| mAP at IoU 0.50 | 98.46 % |
| mAP at IoU 0.50 to 0.95 | 88.89 % |

These were read from the training checkpoint, not reproduced: the dataset is not available here. A validation set guides
training, so it is not an independent test.

### Check on the demo clips

The pipeline of the video worker (ONNX model, slot mapping, confirmation over time) was run on one frame per second of
the four demo clips and compared with labels made by looking at the frames
([demo-slot-labels.csv](demo-slot-labels.csv)).

| Measure | One frame alone | After confirmation over time |
| --- | --- | --- |
| Slot decisions | 1,380 | 1,380 |
| Right | 1,372 (99.42 %) | 1,363 (98.77 %) |
| Wrong | 0 | 9 |
| Undecided | 8 | 8 |
| Occupied: precision / recall | 100 % / 99.33 % | 99.25 % / 99.33 % |
| Empty: precision / recall | 100 % / 100 % | 100 % / 95.08 % |

| Clip (one frame alone) | Decisions | Right | Undecided |
| --- | --- | --- | --- |
| DTK | 445 | 443 | 2 |
| DTMI | 545 | 543 | 2 |
| DTETI | 205 | 203 | 2 |
| TNTF | 185 | 183 | 2 |

The 9 errors after confirmation are empty slots still reported as occupied: the worker waits some seconds before it
confirms that a car has left. An undecided slot is shown as unknown, not as free. Single frames were taken one second
apart; the server analyses fewer frames, so its delay differs.

**Limits. The high score applies to this footage only.**

- One camera angle, daylight, one parking area. The four clips are cuts of the same event, so they are not four
  independent tests.
- Eight of the ten slots never change. Only two slots are ever empty (one stays empty, one is left by a car).
- 1,197 decisions are `occupied` and only 183 `empty`.
- Frames while the car was leaving (20 slot frames) were not scored, because the right answer is unclear.
- One reviewer made the labels and no second person checked them.
- It is not known whether this footage was part of the training data.
- No night, rain, glare, blocked view or moved camera was tested.

### Reproduce

Needs the model in `artifacts/vm-assets/models/best.onnx`, the .NET 10 SDK and Python with `opencv-python-headless`.

```powershell
python dl/scripts/prepare_accuracy_frames.py --output artifacts/accuracy
dotnet run --project tools/Pakar.AiValidation -c Release -- --accuracy artifacts/vm-assets/models/best.onnx artifacts/accuracy docs/ai/demo-slot-labels.csv docs/ai/four-zone-10-rois/manifest.json
```

The full result, including every missed decision, is written to `artifacts/accuracy/accuracy.json`.

## 2. Busy-hour prediction

### Model and data

| Item | Value |
| --- | --- |
| Type | Support vector regression, RBF kernel, `C=3`, `gamma=3`, `epsilon=0.01`, 1,077 support vectors |
| Inputs | Zone (one-hot), hour as sine and cosine, day type (weekday, Saturday, Sunday) |
| Output | Share of slots taken, 0 to 1 |
| Data | Hourly history of four zones, 2026-10-31 to 2026-11-29, **simulated** |
| Split by date | Train 2026-10-31 to 11-22 (2,140 rows); test 11-23 to 11-29 (672 rows) |
| Parameter search | 48 combinations; validation always predicts later days from earlier ones |
| Exported model | ONNX; differs from the trained model by at most 0.00001 |

### Results on the test days

Errors are in percentage points of occupancy. R² is the explained share of the variation (1 is perfect).

| Model | Mean absolute error | Root mean square error | R² |
| --- | --- | --- | --- |
| SVR, training days | 1.61 | 2.46 | 0.995 |
| **SVR, test days** | **1.68** | **2.56** | **0.994** |
| Plain average per zone, day type and hour, test days | 1.30 | 2.48 | 0.995 |

| Test days | Mean absolute error | R² |
| --- | --- | --- |
| Weekdays | 1.74 | 0.995 |
| Saturday | 1.62 | 0.989 |
| Sunday | 1.41 | 0.984 |
| Teknik Kimia | 1.70 | 0.994 |
| Teknik Mesin dan Industri | 1.53 | 0.996 |
| Teknik Elektro dan Teknologi Informasi | 1.84 | 0.994 |
| Teknik Nuklir dan Teknik Fisika | 1.64 | 0.993 |

**Limits.**

- The data was generated from a fixed pattern per hour and zone, plus random variation. The model learned that pattern;
  the high R² says nothing about real parking.
- The plain average has a lower mean absolute error than the SVR. The SVR is not yet better than the simplest method.
- The test covers one week, with one Saturday and one Sunday.
- Holidays, exams and events are not inputs. Zones added after training have no prediction.

The deployed model is stored in [dl/models](../../dl/models/) (`occupancy-svr.onnx` and its zone list
`occupancy-svr.json`). It matches the zones of the production database. Copy both files to
`artifacts/vm-assets/models/` before a deployment.

Train again with real data before relying on it; commands are in [run and operate](../operations.md#busy-hour-prediction).
