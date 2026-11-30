# PAKAR API Reference

All endpoints of `Pakar.Api` (and the inference service), with what each one is for.
Verified against the running API on 2026-11-15 (Swagger at `http://localhost:5249/`, Development only).

**Auth legend**

| Mark | Meaning |
| --- | --- |
| Public | No login needed (guests, FR 3) |
| User | Any logged-in user (`Authorization: Bearer <JWT>`) |
| Admin | JWT with role `Admin` (policy `AdminOnly`); a regular user gets 403, no token gets 401 |
| API key | Edge device or AI pipeline key checked by `CameraAuthMiddleware` |
| Dev | Mapped only when `ASPNETCORE_ENVIRONMENT=Development` |

## AI branch additions — 2026-11-15

Implemented and verified locally in `ai-dotnet`, pending merge and
shared deployment. The original endpoint inventory below remains for legacy consumers.

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/api/cameras/{id}/rois` | Admin | Camera/zone Guid metadata, configured `slots` and all zone `spots` available for drawing. |
| PUT | `/api/cameras/{id}/rois` | Admin | Replace all polygons atomically with `{slots:[{spotId:"<guid>",points:[[x,y],...]}]}`; empty list clears. |
| GET | `/api/internal/video-sources` | API key | File+ROI configured sources, including currently inactive health states, with integer ExternalIds for worker ingest. JWT alone is rejected. |
| GET | `/api/feeder/sources` | Admin JWT | Same payload as `/api/internal/video-sources`, for detection in the browser on the video monitor (the ingest API key must not be sent to a browser). |
| PUT | `/api/cameras/{id}/reference-frame` | Admin | Multipart `file`, PNG/JPEG signature, <=2 MB; replaces database-backed image. |
| GET | `/api/cameras/{id}/reference-frame` | Admin | Image bytes/content type; 404 if absent; no-store caching. |
| GET | `/api/cameras/{id}/video` | Admin | Plays the configured recording from `Video:Root`. Supports byte ranges and private no-store caching. |

ROI coordinates are normalized 0..1, 3–50 distinct points, area >=0.0005,
non-self-intersecting, rounded to six decimals before validation/save. Every spot
must belong to the source's zone and occur once. Different polygons may overlap.
Validation returns RFC 7807 field errors (400); missing/removed source 404;
concurrent updates 409. Moving a source with saved polygons to another zone
requires clearing its polygons first.

GET ROI response: `{cameraId,cameraExternalId,zoneId,slots:[{spotId,spotName,
spotExternalId,points,updatedAt}],spots:[{id,name,externalId}]}`. The unconfigured
spots list enables initial drawing. Existing admin camera DTO adds
`hasReferenceFrame`; one `AddCameraFrames` migration stores the image.

Worker configuration: `[{cameraId,areaId,name,videoFile,zoneCapacity,slots:[{
spotId,spotNumber,polygon}]}]`. All numeric IDs are ExternalIds, not Guids.
`zoneCapacity` is separate from ROI coverage. Health `isActive` does not disable
a source. Sources missing a file name or polygon are not listed.

Ingest contract is unchanged. Unknown/conflicting slots are omitted; a valid
all-undecided frame may send `type:"heartbeat",spots:[]`, keeping source health
without inventing availability. Invalid frames send no health heartbeat. A 200
response still precedes possible asynchronous database failure in the existing
ingest code; verify database/event observations separately.

AiInference `/api/detect` now returns actual model detections, same normalized
bounding-box DTO. Missing model ->503; invalid frame ->400. The diagnostic key
is `Inference:ApiKey`; worker uses the API's shared ingest key separately.
`/health/ready` checks that the supported model can load. Legacy hubs are retained
until map consumers migrate. See [runtime setup](ai/runtime-validation.md).

---

## 1. Authentication (FR 7, 8)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | Public | Create an account from `name`, `email`, `password` (min 8 chars). Email is matched case-insensitively and must be unique (400 if taken). Always creates role `User`. |
| POST | `/api/auth/login` | Public | Log in with `email` and `password`. Returns `token` (JWT), `expiresAt` and `user` (id, name, email, role). 401 for wrong credentials, 403 if the account is deactivated. |
| POST | `/api/auth/change-password` | User | Change your own password with `currentPassword` and `newPassword` (at least 8 characters, 12 for admins). 204 on success, 400 for a wrong current or a refused new password. Earlier tokens stay valid until they expire. |

## 2. Parking zones for guests (FR 1, 2, 3, 4)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/api/parking/zones` | Public | List every zone with capacity, confirmed available and occupied counts, `unknownSpots`, status (`available`, `almost_full`, `full`, or `unknown`), `isOverridden`, and its spots. Feeds the campus map. When an admin entered the free spaces (FR 17), the counts and status come from that number (`manualFreeSpots`). A zone is `almost_full` from 80 % taken. |
| GET | `/api/parking/zones/search` | Public | Search zones. Optional query: `q` (name or description), `status`, `minAvailable`, `lat` + `lng` (sort by distance), `limit`. |
| GET | `/api/parking/zones/{id}/alternate` | Public | First zone with free spaces after the requested zone in the recommendation order. With no later zone that can offer a space, `alternative` is null. Optional coordinates affect the reported distance only. |
| GET | `/api/history/zones/{id}` | Public | Occupancy of one zone over time, for charts and prediction. Optional query: `from`, `to` (ISO 8601, default the last 24 hours), `bucket` (`hour` default, or `day`). Ranges: at most 7 days per hour bucket and 92 days per day bucket. Each point has `time` (UTC), `observations`, `occupiedObservations`, `occupancyRate` (0 to 1) and `spotsObserved`; empty buckets are left out. 400 for a bad bucket or range, 404 for an unknown zone. |
| GET | `/api/history/detections` | Admin | Raw detection records, newest first, paged. Optional query: `zoneId`, `cameraId`, `spotId` (the AI spot id), `status` (`occupied` or `available`), `from`, `to` (default the last 24 hours, at most 31 days), `page`, `pageSize` (max 100). Records of removed zones and cameras are included. |
| GET | `/api/predictions/zones/{id}` | Admin | Predicted share of occupied slots of one zone for every hour of a day type, in WIB. Query `day`: `weekday` (default), `saturday` or `sunday`. Returns `hourlyRates` (24 values, 0 to 1), `peakHour` and `peakRate`. 400 for another day; 404 for an unknown zone, a zone without a model, or when no model is installed. Prototype trained on simulated data ([accuracy](ai/accuracy.md)). |
| GET | `/api/parking/snapshot` | Public | Current in-memory state of all spots, zones and cameras. Used by a client to sync after connecting or reconnecting. |

Each slot has `observedStatus` (`available`, `occupied`, or `unknown`) and nullable `observedAt`. `isOccupied` and `lastUpdated` describe the last saved status. Current readings count for two minutes and start unknown after an API restart. Search and zone alternatives use the confirmed counts.

## 3. Reports (FR 5, 6, 16)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| POST | `/api/reports` | User | Submit an inaccuracy report for a spot (`spotId`, `description`, optional `evidenceImageUrl`). Returns 201 with status `PendingReview` immediately. |
| GET | `/api/reports/mine` | User | List the caller's own reports and their status. |
| GET | `/api/reports/{id}` | User / Admin | Read one report. A user can read only their own; an admin can read any. |
| GET | `/api/reports` | Admin | Review queue. Filter by `status`, paged with `page` and `pageSize`. |
| POST | `/api/reports/{id}/review` | Admin | Resolve or dismiss a report (`decision`, optional `note`). |

## 4. Admin: zones and cameras (FR 13, 14)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
A "camera" is a **video source**: one replayed video file for one zone (no real camera is connected).
Validation errors return 400 with field errors (RFC 7807 `errors`); unknown ids return 404.

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/api/zones` | Admin | List zones with `totalCapacity`, `spotCount`, `cameraCount`, the AI `externalId` (the area id the worker sends) and the manual status (`overrideStatus`, `overrideNote`, `overrideSetAt`, all null when none is set). |
| GET | `/api/zones/{id}` | Admin | Read one zone. |
| POST | `/api/zones` | Admin | Add a zone: `name` (required, max 100), `description` (max 500), `totalCapacity` (1 to 500). The `externalId` is assigned automatically and returned. Returns 201. |
| PUT | `/api/zones/{id}` | Admin | Edit name, description and capacity. Capacity cannot be lower than the spots already in the zone. The realtime capacity cache is refreshed. |
| PUT | `/api/zones/recommendation-priority` | Admin | Save the full zone order from top to bottom. Pass `zoneIds` in the new order and `previousZoneIds` in the order originally loaded. Returns 204, or 409 if the zone list or its order changed. |
| DELETE | `/api/zones/{id}` | Admin | Soft-delete a zone and its cameras so detection history is kept. Returns 204. |
| GET | `/api/zones/status-overrides` | Admin | Zones that currently have a manual status (FR 17): `zoneId`, `zoneName`, `zoneExternalId`, `status`, `note`, `setAt`, `setBy`, `availableSpots` (null for an older override that only set a status). |
| PUT | `/api/zones/{id}/status-override` | Admin | Set the free spaces of a zone by hand, for example during camera downtime (FR 17). Body `{ "availableSpots": 3, "note": "Counted at the gate" }`; the number is between 0 and the capacity, note is optional (max 200). The status is calculated: `full` at 0 free, `almost_full` from 80 % taken, else `available`. While set, the counts and status replace the camera readings. Stored in the database. A full zone is skipped by search and alternate-zone suggestions. A new call replaces the previous value. |
| DELETE | `/api/zones/{id}/status-override` | Admin | Remove the manual status; the zone shows its computed status again and the change is pushed. Returns 204, also when none was set. |
| GET | `/api/cameras` | Admin | List video sources. Optional `zoneId` filter. Each item has `zoneName`, `zoneExternalId`, `externalId` (the camera id the worker sends), `connectionType`, `videoFile`, `isActive` and `lastActiveTime`. `isActive` is false for a source that has never sent data and is kept up to date by the watchdog (planned). |
| GET | `/api/cameras/{id}` | Admin | Read one video source. |
| POST | `/api/cameras` | Admin | Add a video source: `name` (required), `zoneId` (must exist), `videoFile` (optional). Returns 201 with `connectionType` `Video`. |
| PUT | `/api/cameras/{id}` | Admin | Edit name, zone and video file. |
| DELETE | `/api/cameras/{id}` | Admin | Soft-delete a camera so it can no longer send detections. Returns 204. |

`videoFile` is a plain file name inside the video folder: no `/`, `\`, `:` or `..`, and one of `.mp4 .avi .mov .mkv .webm`. It may be empty.
The old `ipAddress` field is gone: it was validated but never stored. A request that still sends it is accepted and the field is ignored.
The seed and the cameras already in the Neon database were converted to video sources (`connectionType` `Video`, empty `videoFile`). If a leftover `rtsp://` value is ever found, it is never returned (`videoFile` is empty) until an admin sets a file name.

## 5. Admin: user management (FR 9, 15)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/api/users` | Admin | List users. Query: `search`, `includeInactive` (default true), `page`, `pageSize`. |
| GET | `/api/users/{id}` | Admin | Read one user. |
| PUT | `/api/users/{id}` | Admin | Edit name and role. An admin cannot remove their own admin role or the last admin's role (409). |
| POST | `/api/users/{id}/deactivate` | Admin | Deactivate an account. It cannot log in and its tokens are rejected immediately. An admin cannot deactivate themselves or the last admin. |
| POST | `/api/users/{id}/reactivate` | Admin | Reactivate an account. |
| POST | `/api/users/{id}/password` | Admin | Set a new password (`newPassword`, at least 8 characters, 12 for admin accounts). 204 on success. |

Repeated attempts are rejected with 429 and a short message: login 20 per minute and registration 10 per minute for each
client address, password change 5 per minute for each account (`RateLimits:LoginPerMinute`, `RegisterPerMinute`,
`PasswordPerMinute`).

## 6. Ingest from cameras and AI (FR 10, 11, 12)

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| POST | `/api/ingest/detections` | API key | The AI pipeline sends spot detections (`cameraId`, `areaId`, `type` = `change` or `heartbeat`, `timestamp`, `spots[]` max 500). Updates spot and zone state, stores detections, and pushes SignalR events. 404 if the camera is not registered. |
| POST | `/api/feeder/detections` | Admin JWT | Same payload and effect as `/api/ingest/detections`. The video monitor (`/admin/video-monitor`) sends a batch with each configured slot's current reading. A slot with uncertain evidence has status `unknown` and does not replace the last confirmed history entry. |

## 7. Realtime (SignalR)

Since 2026-11-28 the web app does not connect to these hubs: the map polls `GET /api/parking/zones` every 2 seconds. The
hubs stay available in the API.

| Hub | Auth | Purpose |
| --- | --- | --- |
| `/hubs/parking` | Public | Guest live updates. Server events: `SpotObservationsUpdated` (batches including unknown and refreshed readings), `SpotStatusChanged` (changes to known statuses), `ZoneUpdated` (also the "full" alert), `CameraStatusChanged`. Client methods: `JoinArea(areaId)`, `LeaveArea(areaId)`, `GetSnapshot()`. |
| `/hubs/frames` | Admin | Browser camera sends JPEG frames with `AnalyzeFrame(cameraId, jpeg)` (max 512 KB) and gets bounding boxes back. The API forwards the frame to the inference service. Token may be passed as `?access_token=`. |
| `/occupancyHub` | Public | Legacy hub (`ReceiveSpotUpdate`). Only kept for the old map page. |

## 8. Health and development

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/health/live` | Public | Process is up (liveness). |
| GET | `/health/ready` | Public | Database is reachable (readiness; used by the container health check). |
| GET | `/test-db` | Public, Development only | Returns "DB Connected!" and the zone count. Not registered in other environments; use `/health/ready` there. |
| POST | `/api/inference/trigger-update` | Dev | Simulate a detection for one spot (`spotId`, `isOccupied`) and broadcast it on `/occupancyHub`. |
| GET | `/test-signalr` | Dev | Browser page that shows `/hubs/parking` events. |

On the server the web container is the only public address. It forwards `/api`, `/hubs`, `/health` and `/occupancyHub`
to the API and answers `404` for `/test-db` and `/swagger`.

## 9. Pakar.AiInference (separate service)

In the compose deployment this service runs as the video worker and has no public address.

| Method | Path | Auth | Purpose |
| --- | --- | --- | --- |
| GET | `/health` | Public | Service status. |
| POST | `/api/detect` | API key (`Inference:ApiKey`) | Detect empty/occupied slot boxes in one JPEG frame using the configured ONNX model. 503 if the model is missing. |
| GET | `/health/ready` | Public | 200 if the supported ONNX model loads; 503 if missing or incompatible. |

---

## Running the API locally

- Database: set `DATABASE_URL` (Neon, from `neon env pull` into `.env.local`) or `ConnectionStrings:DefaultConnection` in user-secrets. `DATABASE_URL` wins when both exist.
- First start on a new Neon database: use `DATABASE_URL_UNPOOLED` as `DATABASE_URL` so the automatic Development migration avoids the pooler.
- Start: `cd src/Pakar.Api && ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5249 dotnet run --no-launch-profile`, then open `http://localhost:5249/`.

## Quick test (Swagger)

1. `POST /api/auth/login` with the admin from user-secrets (`Admin:Email`, `Admin:Password`).
2. Copy `token`, click **Authorize** (top right), paste the token.
3. Call `GET /api/users` (200). Repeat with a regular user's token and you get 403.
