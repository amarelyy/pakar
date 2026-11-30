"""Train and test an SVR that predicts the share of occupied slots per zone, hour and day type.

Example (from the repository root):
    python dl/scripts/train_occupancy_svr.py --api https://<address>
    python dl/scripts/train_occupancy_svr.py --csv artifacts/occupancy/history.csv

The last days are kept aside as the test set, so the model is judged on days it has not seen.
It is compared with a plain average per zone, day type and hour. Outputs go to artifacts/occupancy.
"""
import argparse
import json
from collections import defaultdict
from datetime import datetime, timedelta
from pathlib import Path

import numpy as np
import onnxruntime
from skl2onnx import convert_sklearn
from skl2onnx.common.data_types import FloatTensorType
from sklearn.metrics import mean_absolute_error, mean_squared_error, r2_score
from sklearn.model_selection import GridSearchCV
from sklearn.svm import SVR

from occupancy_data import LOCAL, day_type, download, features, load_csv, save_csv

ROOT = Path(__file__).resolve().parents[2]
PARAMETERS = {"C": [0.3, 1, 3, 10], "gamma": [0.1, 0.3, 1, 3], "epsilon": [0.01, 0.03, 0.05]}


def split_by_date(rows, test_days):
    """Whole days only: the newest 'test_days' dates are the test set."""
    dates = sorted({row["time"].date() for row in rows})
    if len(dates) <= test_days:
        raise ValueError(f"Need more than {test_days} days of data, got {len(dates)}.")
    first_test = dates[-test_days]
    return ([row for row in rows if row["time"].date() < first_test],
            [row for row in rows if row["time"].date() >= first_test])


def date_folds(rows, folds=3, days=4):
    """Cross-validation inside the training set that always predicts later dates from earlier ones."""
    dates = sorted({row["time"].date() for row in rows})
    result = []
    for number in range(folds, 0, -1):
        first = len(dates) - number * days
        if first < 7:
            continue
        validation = set(dates[first:first + days])
        train = [i for i, row in enumerate(rows) if row["time"].date() < dates[first]]
        check = [i for i, row in enumerate(rows) if row["time"].date() in validation]
        result.append((train, check))
    if not result:
        raise ValueError("Not enough training days for cross-validation.")
    return result


def average_baseline(train, test):
    seen = defaultdict(list)
    for row in train:
        seen[row["zone_id"], day_type(row["time"]), row["time"].hour].append(row["occupancy"])
    overall = np.mean([row["occupancy"] for row in train])
    return np.array([np.mean(seen.get((row["zone_id"], day_type(row["time"]), row["time"].hour), [overall]))
                     for row in test])


def scores(actual, predicted):
    return {"mae": round(float(mean_absolute_error(actual, predicted)), 4),
            "rmse": round(float(mean_squared_error(actual, predicted) ** 0.5), 4),
            "r2": round(float(r2_score(actual, predicted)), 4)}


def train(rows, output, test_days=7):
    output = Path(output)
    output.mkdir(parents=True, exist_ok=True)
    train_rows, test_rows = split_by_date(rows, test_days)
    zones = sorted({row["zone_id"] for row in train_rows})

    def matrix(part):
        return (np.array([features(zones, row["zone_id"], row["time"]) for row in part], dtype=np.float32),
                np.array([row["occupancy"] for row in part], dtype=np.float32))

    x_train, y_train = matrix(train_rows)
    x_test, y_test = matrix(test_rows)

    search = GridSearchCV(SVR(kernel="rbf"), PARAMETERS, cv=date_folds(train_rows),
                          scoring="neg_mean_absolute_error")
    search.fit(x_train, y_train)
    model = search.best_estimator_
    predicted = np.clip(model.predict(x_test), 0, 1)

    onnx_model = convert_sklearn(model, initial_types=[("features", FloatTensorType([None, x_train.shape[1]]))])
    model_path = output / "occupancy-svr.onnx"
    model_path.write_bytes(onnx_model.SerializeToString())
    session = onnxruntime.InferenceSession(str(model_path), providers=["CPUExecutionProvider"])
    exported = np.clip(session.run(None, {"features": x_test})[0].ravel(), 0, 1)

    per_zone = {}
    for zone in zones:
        index = [i for i, row in enumerate(test_rows) if row["zone_id"] == zone]
        per_zone[test_rows[index[0]]["zone_name"]] = scores(y_test[index], predicted[index])
    per_day = {}
    for kind in sorted({day_type(row["time"]) for row in test_rows}):
        index = [i for i, row in enumerate(test_rows) if day_type(row["time"]) == kind]
        per_day[kind] = scores(y_test[index], predicted[index])

    report = {
        "rows": {"train": len(train_rows), "test": len(test_rows)},
        "train_dates": [str(train_rows[0]["time"].date()), str(train_rows[-1]["time"].date())],
        "test_dates": [str(test_rows[0]["time"].date()), str(test_rows[-1]["time"].date())],
        "parameters": search.best_params_,
        "cross_validation_mae": round(float(-search.best_score_), 4),
        "support_vectors": int(len(model.support_)),
        "svr_train": scores(y_train, np.clip(model.predict(x_train), 0, 1)),
        "svr_test": scores(y_test, predicted),
        "baseline_average_test": scores(y_test, average_baseline(train_rows, test_rows)),
        "svr_test_by_zone": per_zone,
        "svr_test_by_day_type": per_day,
        "onnx_max_difference": float(np.max(np.abs(exported - predicted))),
    }
    (output / "metrics.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    # The caller of the model needs the same zone order as the one used in training.
    (output / "occupancy-svr.json").write_text(json.dumps(
        {"zones": zones, "features": ["zone one-hot", "hour sine", "hour cosine", "weekday", "saturday", "sunday"],
         "timeZoneOffsetHours": 7}, indent=2), encoding="utf-8")
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--api", help="PAKAR address to download the history from")
    source.add_argument("--csv", help="history saved by an earlier run")
    parser.add_argument("--days", type=int, default=30, help="days of history to download")
    parser.add_argument("--until", help="end of the data (YYYY-MM-DD, exclusive); default today")
    parser.add_argument("--test-days", type=int, default=7)
    parser.add_argument("--output", default=str(ROOT / "artifacts" / "occupancy"))
    options = parser.parse_args()

    Path(options.output).mkdir(parents=True, exist_ok=True)
    if options.api:
        # Today is left out because it is not complete yet.
        end = (datetime.fromisoformat(options.until) if options.until
               else datetime.now(LOCAL).replace(hour=0, minute=0, second=0, microsecond=0))
        rows = download(options.api, end.replace(tzinfo=LOCAL), options.days)
        save_csv(Path(options.output) / "history.csv", rows)
    else:
        rows = load_csv(options.csv)
    print(json.dumps(train(rows, options.output, options.test_days), indent=2))


if __name__ == "__main__":
    main()
