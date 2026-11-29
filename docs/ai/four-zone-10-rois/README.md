# Four-zone demo with ten ROIs per source

This calibration contains ten slot polygons for each of DTETI, TNTF, DTMI and DTK. The four clips are derived from recordings used in the demo. Each manifest entry identifies the matching video by name and SHA-256 checksum and names the saved reference frame.

To load the calibration into a seeded demo database, start the API and give it access to the four matching clips. Set the demo admin credentials in `PAKAR_DEMO_ADMIN_EMAIL` and `PAKAR_DEMO_ADMIN_PASSWORD` and run from the repository root with Python 3.11+ and OpenCV.

```powershell
py scripts/configure-four-zone-demo.py --manifest docs/ai/four-zone-10-rois/manifest.json --videos C:\path\to\videos
```

The script adds the remaining slots if the existing polygons match the calibration. It stops before writing if a source uses a different video or contains conflicting polygons. Run the import against the database you intend to use for the demo. For Azure, keep the matching clips in the VM video directory and retain the same camera view.
