# Four-zone demo with ten ROIs per source

The four demo sources use the same DTMI/Kimia camera angle. DTETI and TNTF use shorter cuts, and DTMI and DTK use the original demo clips for that angle. Each source has ten slot polygons and a reference screenshot. The clips illustrate the same recorded parking area and departure event.

The matching clips are in [videos](videos). [The manifest](manifest.json) names each video and screenshot, records the video SHA-256 checksum, and lists the normalized coordinates of all 40 slot polygons.

To load this calibration into a seeded demo database, start the API, set the admin credentials in `PAKAR_DEMO_ADMIN_EMAIL` and `PAKAR_DEMO_ADMIN_PASSWORD`, and run from the repository root with Python 3.11+ and OpenCV.

```powershell
py scripts/configure-four-zone-demo.py --manifest docs/ai/four-zone-10-rois/manifest.json --videos docs/ai/four-zone-10-rois/videos
```

Set the API and worker video directories to the same four files. For the Azure VM, copy the clips into `artifacts/vm-assets/videos/` before upload. See the [Azure VM runbook](../../../infra/vm/README.md).

The importer fills missing polygons when existing ones match. It stops before writing if a source still uses an older clip or different geometry. For a database already configured with the earlier DTETI/TNTF camera angle, preserve its calibration separately and explicitly replace the old source configuration before importing this one.

Loaded on 2026-11-29 into the rehearsal and production databases. The origin of the recording is not recorded here.
