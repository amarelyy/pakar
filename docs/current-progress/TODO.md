# PAKAR To-Do

## Open now (2026-11-30, branch `azure`)

**Presentation: 2026-12-01.** The machine may run from 2026-11-30 (course rules).

The web app, the API and the AI all run on the Azure virtual machine; the database is on Neon. Older plans are in
[the archive](../archive/todo-history.md).

### Before the presentation

- [ ] Open the site on a phone with mobile data after the latest deployment
- [ ] About 30 minutes before: start the AI and check that the map changes ([checklist](../operations.md#presentation-checklist))
- [ ] Prepare the answers on the known limits: FR 1, demo recordings, simulated history, prediction prototype

### Before grading

- [ ] Walk through FR 3 and FR 5 to 17 on the virtual machine with test data, including FR 12
- [ ] Force a full zone and check the suggestion (FR 4)
- [ ] Time a rollback to an older version
- [ ] Have a teammate follow the guide
- [ ] Show that a failing test turns the pipeline red
- [ ] Confirm with the lecturer: recorded video instead of live CCTV
- [ ] Decide whether the videos and the model stay downloadable from the web server
- [ ] Decide on the rule items: zone area drawn with JavaScript, videos tracked in git, one older commit message
- [ ] After grading: remove the secrets from the machine, delete the rehearsal database branch, take the Vercel site down
      or mark it as old

### Later

- [ ] Update within 5 seconds (FR 1). Set aside by the owner on 2026-11-30 (estimated 8 to 11 seconds)
- [ ] Bring the worker below one CPU core (about 1.25 cores measured on the machine)
- [ ] Recordings of the real parking areas; then measure the detection accuracy again
- [ ] Record the source of the demo clips and the training dataset
- [ ] Video worker: with a missing or wrong model, stay up and report the error instead of exiting
- [ ] Prediction and busy hours for drivers, and the Plan page
- [ ] Train the prediction on real data and compare it with the plain average
- [ ] Analytics: count the time a slot was occupied instead of stored changes
- [ ] Remove the simulated history before collecting real data
- [ ] Full-capacity alerts, saved zones, zone code search, video upload, GitHub Pages workflow

### Done

- [x] Deployed on the Azure virtual machine, checked against the course rules, ports and reboot, 2026-11-30
- [x] Search and alternate-zone response timed on the machine (0.42 s and 0.51 s), 2026-11-30
- [x] 30 minute run on the machine, 2026-11-30
- [x] Demo recordings, slot shapes, database migrations and administrator on production, 2026-11-29
- [x] Detection accuracy on the demo clips and prediction scores documented ([accuracy](../ai/accuracy.md)), 2026-11-30
- [x] Model YOLOv8n accepted by the team, 2026-11-30
- [x] Map polling instead of SignalR accepted by the team; presentation date 2026-12-01
- [x] Analytics page, busy-hour prediction and busy-hours panel for administrators, 2026-11-30
- [x] Camera inactive state saved (FR 12), login limits, password change and reset, 2026-11-28 and 29
- [x] `azure` is the default branch on GitHub
