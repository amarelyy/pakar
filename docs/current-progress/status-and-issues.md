# PAKAR Status: Done, Problems and Mismatches

## Current state, 2026-11-30 (branch `azure`)

Open work is in [TODO.md](TODO.md); older checks are in [the archive](../archive/status-history.md).

| Area | State |
| --- | --- |
| Target | **Deployed on 2026-11-30**: web, API and AI on one Azure virtual machine, database on Neon. https://pakar-iup-dua.indonesiacentral.cloudapp.azure.com |
| Build and tests | Build succeeds; 129 API, 32 AI and 26 web tests and the JavaScript test pass (commit `ec339f5`) |
| CI and images | `ci` and `images` workflows pass on GitHub; images are public |
| Rehearsal | The deployment steps passed on test setups before the real machine (below) |
| Web | Responsive boxed map with 2-second polling, zone search, alternatives and reporting; password change. Admin pages: zones, cameras, users, reports, polygons, video monitor with browser detection and parking analytics |
| AI | Slot model (YOLOv8n, `empty` and `occupied`) in the worker container, stopped on purpose until presenting. Accuracy: [accuracy.md](../ai/accuracy.md) |
| Videos | Four demo recordings (one camera angle, ten slot shapes each) on the virtual machine and in both databases. Their source is not recorded |
| Database | Neon. Seven migrations applied to rehearsal and production. Production holds the four faculty zones with data, one extra test zone without slots (added by the owner to try the admin pages), and one active administrator |

Functional requirements:

| State | Requirements |
| --- | --- |
| Implemented, checked through the browser or API before deployment | FR 2 to 9 and FR 13 to 17; FR 12 with the demo recordings |
| Partly | FR 1: estimated 8 to 11 s instead of 5, set aside by the owner. FR 10 and 11 work with the demo recordings. FR 2 and 4 timed on the virtual machine (below) |
| Not built (product goals) | Prediction for drivers (it exists for administrators only), parking history for a single user, full-capacity alerts, saved zones, Plan page |

## Virtual machine, 2026-11-30

| Check | Result |
| --- | --- |
| Course rules | `iup-kelompok-2`, `Standard_B2ls_v2`, Ubuntu 24.04, one 30 GB Standard SSD, no data disk |
| Ports | Only 22, 80 and 443 answer; HTTP redirects to HTTPS; test and Swagger routes give 404 |
| Reboot | Web, API and AI healthy again without commands, checked after 3 minutes |
| Search (FR 2), 95th percentile of 20 calls | 0.42 s (target 2 s) |
| Alternate zone (FR 4), 95th percentile of 20 calls | 0.51 s (target 3 s); no full zone was forced |
| 30 minute run with the AI | AI 122 to 126 % of one core, whole machine 38 to 64 %, AI memory at most 605 MiB of 2 GiB, no restart, no AI error |
| Processor credits | The machine is burstable (30 % base); keep the AI stopped when not presenting |

Not run on the machine: the FR 3 and FR 5 to 17 walk-through, FR 1 timing, FR 12, rollback timing.

## Feature walk-through, 2026-11-30

Browser test of commit `6644302` on a test computer with the rehearsal database: all checked features work.

| User | Checked |
| --- | --- |
| Guest | Map and zone boxes, live counts, search by building, status filter, zone detail, alternate zone for a full zone, phone layout, not-found page |
| Signed-in user | Register, log in, send a report, My Reports, change password, admin pages refused |
| Administrator | Zones and cameras (add, edit, remove), manual status and reset, report review, user edit, password reset and deactivation, video monitor, slot editor, map area editor, analytics |

Not run: detection in the browser on the video monitor (needs `best.onnx` in `wwwroot/models/`).

## Parking analytics

| Item | State |
| --- | --- |
| Page | `/admin/analytics`: history per zone (last 24 hours or 30 days) and a busy-hours panel with all zones or one zone, any date from 30 days back to 7 days ahead, live value, recorded past and predicted future |
| Data source | `GET /api/history/zones/{id}` from the stored detections |
| **Simulated data** | On 2026-11-30 the production database received simulated history (30 days back and 36 hours ahead, one reading per slot every 30 minutes). It is not a measurement; say so when showing it. Rows are marked `SnapshotUrl = 'dummy'` and can be removed with `delete from "Detections" where "SnapshotUrl" = 'dummy';` |
| Known limit | The API stores a detection only when a slot changes, and the page counts rows. With real data the percentage is not the share of time a zone was occupied |
| Prediction | SVR model run by the API; trained on simulated data ([accuracy](../ai/accuracy.md)) |
| Missing | Comparison of zones side by side, a view for signed-in users and guests |

## Speed with the demo recordings, 2026-11-29

Published images of commit `fe7aeac`, four 1280x720 recordings, rehearsal database, seven minutes on a test computer.
Worker limit 1.25 CPU, 0.5 frames per second requested, one inference thread.

| Measure | Result | Target | Verdict |
| --- | --- | --- | --- |
| Search (FR 2), 95th percentile | 0.44 s | 2 s | Met |
| Alternate zone (FR 4), 95th percentile and slowest | 0.74 s, 1.52 s | 3 s | Response time met; no zone was full |
| Zone counts from the recordings (FR 10, 11) | 77 changes, all four zones live | Counts follow the video | Working |
| Change visible on the map (FR 1) | About 8 to 11 s (calculated, not timed) | 5 s | Not met |
| Worker CPU, mean and peak | 121 %, 133 % | Below 100 % | Not met, at its limit |
| Analysed frames per second and recording | 0.31 to 0.40 | 0.5 | Worker falls behind |
| Worker memory | 396 MiB of 2 GiB | | Enough |

### 30 minute run

Same setup, 2026-11-29.

| Measure | Result |
| --- | --- |
| Stability | 0 failed requests, no restart and no out-of-memory in three containers; 5 short database connection errors, all recovered |
| Worker CPU | Mean 121 %, 95th percentile 131 %, peak 133 % |
| Memory | Worker 330 to 429 MiB; about 437 MiB some ten hours later |
| Cameras | All four active in every sample; 309 zone count changes |
| Inactive camera (FR 12) | Saved as inactive 121 to 132 s after the worker stopped, map slots shown as unknown, still inactive after an API restart, active again 10 s after the worker started |

Open: how to reduce the load (smaller recordings or a different way of reading them) is under discussion. The virtual
machine is slower than the test computer. Not run: timing of FR 1 on the map.

## Deployment rehearsal, 2026-11-28

Test run before the Azure deployment: web, API and video worker on one machine with Docker Compose (`infra/vm`), database on Neon (test branch).
Images: published by the `images` workflow for commit `744aa5d` (all jobs passed).

| Check | Result |
| --- | --- |
| Published images pulled and started on a test computer | Passed, three services healthy |
| Runbook from nothing on a stand-in machine (Ubuntu 24.04 container with systemd, SSH and Docker) | Passed, 304 s from upload to running (setup 121 s, deploy 169 s) |
| Return after a reboot of the stand-in machine | Passed, healthy again after 23 s without commands |
| Requirement checks through the API (FR 2 to 9, 13 to 17) | 30 of 30 passed |
| Browser: register, log in, admin pages | Passed |
| Test and Swagger routes | 404 |

Open:

| Item | Detail |
| --- | --- |
| Real virtual machine | Deployed on 2026-11-30 (above) |
| Parking videos | Four demo clips of one camera angle (added 2026-11-29); recordings of the real parking areas are not available |
| FR 4 | Responds within the target; verify the suggestion with a full zone on the virtual machine |
| Map page | Search, alternate-zone suggestions and the report form are restored; verify them over HTTPS on the Azure VM |
| Production data | Four faculty zones, one administrator, video names, reference images and slot shapes set (2026-11-29) |
