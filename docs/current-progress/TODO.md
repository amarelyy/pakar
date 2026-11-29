# PAKAR To-Do

## Open now (2026-11-29, branch `azure`)

The web app, the API and the AI all run on the Azure virtual machine; the database is on Neon. Older plans are in
[the archive](../archive/todo-history.md).

### Before the deployment

- [ ] Ask the course assistant: DNS label, ports 80 and 443, and whether the machine may be tested before the day before
      the presentation
- [ ] Check the virtual machine against the course rules (name, `Standard_B2ls_v2`, Ubuntu, one disk of at most 32 GiB,
      one Standard public IP) without starting it
- [ ] Set the DNS label and the inbound rules (needs the assistant's permission)
- [ ] Record the presentation date
- [ ] Confirm with the lecturer: recorded video instead of live CCTV, and map polling instead of SignalR
- [ ] Decide go or no-go

### AI and video

- [x] Demo recordings and slot shapes: four clips, ten slots each, in `docs/ai/four-zone-10-rois` (they show one camera angle)
- [ ] Copy the clips to `artifacts/vm-assets/videos/`
- [ ] Load the video names, reference images and slot shapes into the rehearsal database, then into production
- [ ] Recordings of the real parking area of each zone, if the team gets them
- [ ] Run all videos for 30 minutes; record CPU, memory and delay; check the inactive flag (FR 12)
- [ ] Confirm the model: the file is YOLOv8n, the project documents say YOLO26n
- [ ] Measure the accuracy (precision and recall) on labelled frames
- [ ] Measure again on the virtual machine (2 vCPU)
- [ ] Update within 5 seconds (FR 1): about 6 to 8 seconds since the map refresh dropped from 4 to 2 seconds on 2026-11-29; the rest is the 0.5 frames per second sampling.
      Check whether the video reader's seek for every sample is the main cost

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

- [x] Apply migration `AddZoneMapArea` to the rehearsal database, 2026-11-29
- [ ] Apply migration `AddZoneMapArea` to production (required before the new API runs on it)
- [ ] Set `IMAGE_TAG` in `infra/vm/.env.production` to the latest published commit
- [ ] Deploy from one day before the presentation ([deployment guide](../../infra/vm/README.md))
- [ ] Verify on the machine: HTTPS, closed test routes, FR 1 to FR 17, timing, resources
- [ ] Have a teammate follow the runbook
- [ ] Show that a failing test turns the pipeline red
- [ ] After grading: remove the secrets from the machine, delete the rehearsal database branch, take the Vercel site down
      or mark it as old
- [ ] Make `azure` the default branch

### Planned features, not built

- [ ] Availability prediction and the Plan page
- [ ] Usage charts from the detection history
- [ ] Full-capacity alerts
- [ ] Saved zones
- [ ] Zone code search
- [ ] Simultaneous view of all video sources. The admin monitor already switches between recordings.
- [ ] Video upload to the server
- [ ] GitHub Pages workflow
