"""Tests of the occupancy SVR on generated data, without a server.

Run from the repository root: python -m unittest tests/ai/test_occupancy_svr.py
Needs the packages in dl/requirements-occupancy.txt.
"""
import math
import sys
import tempfile
import unittest
from datetime import datetime, timedelta
from pathlib import Path

import numpy as np
import onnxruntime

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "dl" / "scripts"))

from occupancy_data import LOCAL, features, load_csv, save_csv  # noqa: E402
from train_occupancy_svr import split_by_date, train  # noqa: E402


def generated_rows(days=28):
    """Two zones with a midday peak, empty nights and quieter weekends."""
    start = datetime(2026, 11, 2, tzinfo=LOCAL)
    rows = []
    for step in range(days * 24):
        time = start + timedelta(hours=step)
        curve = max(0.0, math.sin(math.pi * (time.hour - 5) / 17)) if 5 <= time.hour < 22 else 0.0
        for zone, level in (("zone-a", 1.0), ("zone-b", 0.6)):
            weekend = 0.5 if time.weekday() >= 5 else 1.0
            rows.append({"zone_id": zone, "zone_name": zone, "time": time,
                         "occupancy": round(level * weekend * curve, 4)})
    return rows


class FeatureTests(unittest.TestCase):
    def test_zone_hour_and_day_type(self):
        saturday_six = datetime(2026, 11, 7, 6, tzinfo=LOCAL)
        values = features(["zone-a", "zone-b"], "zone-b", saturday_six)
        np.testing.assert_allclose(values, [0, 1, 1, 0, 0, 1, 0], atol=1e-9)

    def test_unknown_zone_is_rejected(self):
        with self.assertRaises(ValueError):
            features(["zone-a"], "zone-x", datetime(2026, 11, 7, tzinfo=LOCAL))


class SplitTests(unittest.TestCase):
    def test_test_set_holds_the_newest_whole_days(self):
        first, second = split_by_date(generated_rows(), 7)
        self.assertEqual(len(second), 7 * 24 * 2)
        self.assertLess(max(row["time"] for row in first), min(row["time"] for row in second))

    def test_too_little_data_is_rejected(self):
        with self.assertRaises(ValueError):
            split_by_date(generated_rows(5), 7)


class TrainingTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.folder = tempfile.TemporaryDirectory()
        cls.report = train(generated_rows(), cls.folder.name)

    @classmethod
    def tearDownClass(cls):
        cls.folder.cleanup()

    def test_predicts_unseen_days(self):
        self.assertLess(self.report["svr_test"]["mae"], 0.08)
        self.assertGreater(self.report["svr_test"]["r2"], 0.9)

    def test_exported_model_matches_the_trained_model(self):
        self.assertLess(self.report["onnx_max_difference"], 1e-4)

    def test_exported_model_ranks_noon_above_night(self):
        session = onnxruntime.InferenceSession(str(Path(self.folder.name) / "occupancy-svr.onnx"),
                                               providers=["CPUExecutionProvider"])
        inputs = np.array([features(["zone-a", "zone-b"], "zone-a", datetime(2026, 11, 30, hour, tzinfo=LOCAL))
                           for hour in (2, 13)], dtype=np.float32)
        night, noon = session.run(None, {"features": inputs})[0].ravel()
        self.assertLess(night, 0.15)
        self.assertGreater(noon, 0.8)

    def test_csv_keeps_the_rows(self):
        path = Path(self.folder.name) / "history.csv"
        rows = generated_rows(1)
        save_csv(path, rows)
        self.assertEqual(load_csv(path), rows)


if __name__ == "__main__":
    unittest.main()
