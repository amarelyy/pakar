# PAKAR To-Do

## Open now (2026-11-30, branch `azure`)

**Presentation: 2026-12-01.** The machine may run from 2026-11-30 (course rules).

The web app, the API and the AI all run on the Azure virtual machine; the database is on Neon. Older plans are in
[the archive](../archive/todo-history.md).

### Before the deployment

- [ ] Ask the course assistant: DNS label, ports 80 and 443, and whether the machine may be tested before the day before
      the presentation
- [ ] Check the virtual machine against the course rules (name, `Standard_B2ls_v2`, Ubuntu, one disk of at most 32 GiB,
      one Standard public IP) without starting it
- [ ] Set the DNS label and the inbound rules (needs the assistant's permission)
- [x] Record the presentation date: 2026-12-01
- [x] Map polling instead of SignalR is accepted by the team, 2026-11-30
- [ ] Confirm with the lecturer: recorded video instead of live CCTV
- [ ] Decide go or no-go

### AI and video

- [x] Demo recordings and slot shapes: four clips, ten slots each, in `docs/ai/four-zone-10-rois` (they show one camera angle)
- [x] Copy the clips to `artifacts/vm-assets/videos/` on the deploying computer, 2026-11-29
- [x] Load the video names, reference images and slot shapes into the rehearsal and production databases, 2026-11-29
- [ ] Confirm the source of the clips and that they may be published
- [ ] Recordings of the real parking area of each zone, if the team gets them
- [x] Run all videos for 30 minutes; record CPU and memory; check the inactive flag (FR 12), 2026-11-29
- [ ] Time the delay from a change in the video to the map (FR 1). FR 1 is set aside for now, 2026-11-30
- [ ] Confirm the model: the file is YOLOv8n, the project documents say YOLO26n
- [ ] Measure the accuracy (precision and recall) on labelled frames
- [ ] Measure again on the virtual machine (2 vCPU)
- [ ] Update within 5 seconds (FR 1): estimated 8 to 11 seconds with the four demo recordings on 2026-11-29
- [ ] Bring the worker below one CPU core (measured 121 % mean). Options to discuss: smaller recordings (for example
      640x360; the slot shapes are relative and stay valid) or reading the video in order instead of seeking for every sample

### Web verification on the Azure VM

Search, alternatives, report submission and report status are restored in the responsive map. The zone boxes remain, and the browser polls every two seconds. A toast confirms a submitted report (FR 6).

- [ ] Time the search and alternate-zone response with the actual Azure VM and Neon database.
- [ ] Verify the report submission, status, and admin decision on the VM.
- [ ] Verify mobile map gestures and admin video playback over HTTPS.

### Other fixes

- [x] Map labels and the zone list show a dash until the first source update.
- [x] Link the user, video source, report, polygon, feeder and video monitor pages from the admin home.
- [x] Reuse `UserReportForm.razor` and `ParkingMapState.cs` in the responsive map.
- [x] Save the inactive state of a camera (FR 12), 2026-11-28
- [ ] Video worker: with a missing or wrong model, stay up and report the error instead of exiting
- [x] Seed zones, spots and cameras in one transaction and respect archived zones.
- [x] Limit repeated login and registration attempts, 2026-11-28
- [x] API to change your own password and for an admin to reset one, 2026-11-28
- [x] Web pages to change and to reset a password, 2026-11-29 (`/account/password` and "Set password" on Admin → Users)
- [ ] Decide whether the videos and the model stay downloadable from the web server

### Deployment and closing

- [ ] Set the DNS label, open ports 80 and 443, add the deploy computer's SSH public key (machine side)
- [ ] After deploying, stop the AI worker until shortly before the presentation ([guide](../../infra/vm/README.md#on-the-presentation-day))
- [x] Apply migration `AddZoneMapArea` to the rehearsal database, 2026-11-29
- [x] Apply migration `AddZoneMapArea` to production, 2026-11-29
- [ ] Before deploying, set `IMAGE_TAG` in `infra/vm/.env.production` to the latest commit whose `images` run passed
      (set to `6644302` on 2026-11-30)
      (set to `fe7aeac` on 2026-11-29)
- [ ] Deploy from one day before the presentation ([deployment guide](../../infra/vm/README.md))
- [ ] Verify on the machine: HTTPS, closed test routes, FR 1 to FR 17, timing, resources
- [ ] Have a teammate follow the runbook
- [ ] Show that a failing test turns the pipeline red
- [ ] After grading: remove the secrets from the machine, delete the rehearsal database branch, take the Vercel site down
      or mark it as old
- [ ] Make `azure` the default branch

### Planned features, not built

- [ ] Availability prediction and the Plan page
- [x] Analytics page for administrators (`/admin/analytics`), 2026-11-30; simulated history loaded into production
- [ ] Analytics: count the time a slot was occupied instead of stored changes
- [ ] Analytics: totals over all zones, and a "where I park most" view for users (needs a way for users to record parking)
      daily occupancy; no page shows it)
- [ ] Full-capacity alerts
- [ ] Saved zones
- [ ] Zone code search
- [ ] Simultaneous view of all video sources. The admin monitor already switches between recordings.
- [ ] Video upload to the server
- [ ] GitHub Pages workflow
