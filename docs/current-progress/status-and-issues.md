# PAKAR Status: Done, Problems and Mismatches

## Current state, 2026-11-29 (branch `azure`)

Open work is in [TODO.md](TODO.md); older checks are in [the archive](../archive/status-history.md).

| Area | State |
| --- | --- |
| Target | Web, API and AI on one Azure virtual machine with Docker Compose, database on Neon. Not deployed yet |
| Build and tests | Build succeeds; 122 API, 32 AI and 14 web tests and the JavaScript test pass |
| CI and images | `ci` and `images` workflows pass on GitHub; images are public |
| Rehearsal | The deployment steps passed on test setups before the real machine (below) |
| Web | Responsive boxed map with 2-second polling, a toast after report submission, zone search, alternatives and reporting. Users can change their password at `/account/password`. Admin pages include zones, cameras, users (with password reset), reports, polygons, the feeder and the recording monitor |
| AI | Slot model (YOLOv8n, `empty` and `occupied`) runs in the worker container; accuracy not measured |
| Videos | Four demo recordings (one camera angle, ten slot shapes each) are set in the rehearsal and production databases. Measured on a test computer, not yet on the virtual machine |
| Database | Neon. All seven migrations applied to rehearsal and production. Production holds the four faculty zones, their video settings and one active administrator |

Functional requirements:

| State | Requirements |
| --- | --- |
| Implemented for local verification | FR 2 to 9 and FR 12 to 17 |
| Partly | FR 1 (estimated 8 to 11 s instead of 5), FR 10 and 11 (working with the demo recordings on a test computer, not yet on the virtual machine) |
| Not built (product goals) | Prediction, usage charts, full-capacity alerts, saved zones |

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

Open: how to reduce the load (smaller recordings or a different way of reading them) is under discussion. The virtual
machine is slower than the test computer. Not run: 30 minutes, the inactive-camera check, model accuracy.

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
| Real virtual machine | Not run: Azure commands, DNS label, certificate, firewall rules, real swap |
| Parking videos | None yet, so FR 1, 10, 11 and 12 cannot be shown with video |
| FR 4 | The API answers, but no suggestion appears while no zone has a live reading |
| Map page | Search, alternate-zone suggestions and the report form are restored; verify them over HTTPS on the Azure VM |
| Production data | Four faculty zones and one administrator set on 2026-11-28; slot polygons and video names open |
