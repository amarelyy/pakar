# PAKAR: run and operate

Live site: https://pakar-iup-dua.indonesiacentral.cloudapp.azure.com

Commands are PowerShell from the repository root unless marked **server**.

## Read first: limits of the AI

State these when showing the application.

| Topic | Limit |
| --- | --- |
| Video source | Recorded demo clips played in a loop, from one camera angle. **Not live CCTV.** |
| Slot detection | YOLOv8n model with two classes (`empty`, `occupied`). 99.4 % of slot decisions were right on the demo clips, which says little about other cameras ([accuracy](ai/accuracy.md)). Results can be wrong, for example with blocked views, poor light or a moved camera. |
| Speed | A change reaches the map after about 8 to 11 seconds with the demo clips (calculated from the settings and the measured frame rate, not timed). The target of 5 seconds is **not met**. |
| Unknown slots | A slot without a recent confirmed reading is not counted as free. A camera without data for 2 minutes is shown as inactive. |
| Busy-hour prediction | A prototype (SVR) trained on **simulated** history. Its test scores show that the pipeline works, not that it is accurate for real parking. |
| Analytics history | The production database holds **simulated** detections next to real ones, and the pages do not tell them apart. Real detections are stored only when a slot changes, and the charts count rows, so with real data the percentage is not the share of time a zone was occupied. |
| Use | A demonstration. Do not use it to promise a free parking space. |

Wrong readings can be reported from the map (signed-in users), and an administrator can set a zone status by hand.

## How it runs

```
Browser --HTTPS--> Azure virtual machine (Ubuntu, Docker Compose)
                    |- web   Caddy: certificate, web app files, proxy to the API
                    |- api   ASP.NET Core: data, sign-in, busy-hour prediction ---> Neon PostgreSQL
                    `- ai    video worker: recorded clips -> slot status -> api
```

| Page | Who | Content |
| --- | --- | --- |
| `/` | Everyone | Map, search, zone detail, alternative zone |
| `/login`, `/register` | Everyone | Accounts |
| `/reports` | Signed-in user | Own reports |
| `/admin` | Admin | Zones, cameras, users, reports, slot polygons |
| `/admin/video-monitor` | Admin | All recordings, playing on their own; Play AI runs detection with boxes in the browser, Maximize can send the results |
| `/admin/analytics` | Admin | Occupancy history and the busy-hours panel (times in WIB) |

The administrator's email and password are the `Admin__Email` and `Admin__Password` lines of
`infra/vm/.env.production` on the deploy computer. They are not stored in the repository.

### Busy-hours panel

Choose all zones or one zone, a date (30 days back to 7 days ahead) and an hour. Hover a bar to see its value, select it
for the details.

| Bar | Meaning |
| --- | --- |
| Red | Recorded history of a past hour |
| Blue | The running hour: the live reading, else what was recorded so far |
| Striped | Prediction for a coming hour |

**Right now** shows the live reading and updates every 5 seconds; it is empty while no AI sends data. A zone without a
prediction model (for example one added after training) shows a notice.

## What the deploy computer needs

These files are not in git. Without them a computer cannot deploy.

| File | Content |
| --- | --- |
| `~/.ssh/id_ed25519` | SSH key the machine accepts |
| `infra/vm/.env.production` | Production settings and secrets (copy of `.env.example`) |
| `artifacts/vm-assets/models/best.onnx` | Slot detection model |
| `artifacts/vm-assets/models/occupancy-svr.onnx` and `.json` | Prediction model (optional) |
| `artifacts/vm-assets/videos/` | Demo clips |

## Update the live site

Pushing to `azure` does **not** change the live site. It only tests the code and builds the images.

1. Commit and push:

```powershell
git pull origin azure
git add <files>
git commit -m "<message>"
git push origin azure
```

2. Wait until the **images** workflow of that commit is green: https://github.com/amarelyy/pakar/actions
3. Deploy:

```powershell
./infra/vm/pakar-vm.ps1 -Address pakar-iup-dua.indonesiacentral.cloudapp.azure.com -User azureuser -Latest
```

It takes about two minutes and prints many download lines; do not close the terminal. It uploads the settings, model and
videos, starts the new version, **stops the AI** and checks the site. A successful run ends with `Deployed in ... s`,
`health/ready : Healthy` and `zones : 4`. The site is unavailable for a short moment. Reload the browser with `Ctrl+F5`.

`-Latest` writes the newest commit of `azure` into `IMAGE_TAG` of `infra/vm/.env.production`. **Go back to an older
version:** set `IMAGE_TAG` to the older full commit hash and run the same command without `-Latest`.

Database changes are separate: apply new migrations before the update
([deployment guide](../infra/vm/README.md#database-and-videos)).

## Start and stop the AI

```powershell
$address = "pakar-iup-dua.indonesiacentral.cloudapp.azure.com"
./infra/vm/pakar-vm.ps1 -Address $address -User azureuser -Action start-ai
./infra/vm/pakar-vm.ps1 -Address $address -User azureuser -Action stop-ai
./infra/vm/pakar-vm.ps1 -Address $address -User azureuser -Action status
```

- **Keep the AI stopped when nobody is watching.** The machine (`Standard_B2ls_v2`) is burstable. The whole machine can
  use 30 % of its processor without limit; above that it spends credits. With the AI running the machine used about 40 to
  65 %. When the credits are gone it is slowed to 30 % and detection falls behind. Idle time earns credits back (36 per
  hour). The balance is in the Azure portal: machine, **Metrics**, *CPU Credits Remaining*.
- While the AI is stopped the map has no live readings.
- A stopped AI stays stopped after a reboot. A deployment also leaves it stopped.
- Do not send results from the video monitor while the AI is running: both write readings and slot states can jump.

### Detection in the browser

An alternative that uses the computer of the administrator instead of the machine: open `/admin/video-monitor`, press
**Maximize** on a source, turn on **Send results to the API** and press **Play AI**. Keep the tab open and visible. It writes
to the same database.

## Presentation checklist

1. About 30 minutes before: start the AI.
2. Check that the site answers:

```powershell
curl.exe https://pakar-iup-dua.indonesiacentral.cloudapp.azure.com/health/ready    # Healthy
```

3. Open the map (also on a phone with mobile data), sign in as administrator and open analytics.
4. Do not deploy, restart or change data shortly before presenting.
5. Afterwards: stop the AI. Do not deallocate the machine unless the course assistants ask for it or the work is over.

## Check problems

```powershell
$address = "pakar-iup-dua.indonesiacentral.cloudapp.azure.com"
ssh azureuser@$address "docker compose -f /opt/pakar/compose.yml ps -a"
ssh azureuser@$address "docker compose -f /opt/pakar/compose.yml logs --since 10m api"
ssh azureuser@$address "docker stats --no-stream; df -h /"
ssh azureuser@$address "docker compose -f /opt/pakar/compose.yml restart api"
```

| Symptom | Check |
| --- | --- |
| Site does not open | Machine running in the portal; `ps -a` shows `web` and `api` healthy |
| Address unknown on one network | The router's DNS may be late; try mobile data |
| Map shows no live data | AI running; `logs ai`; camera video names match the files |
| Analytics shows "No prediction model" | Both `occupancy-svr` files on the machine in `/opt/pakar/assets/models/` |
| Image cannot be pulled | The **images** workflow of that commit is not finished or failed |
| SSH fails | Machine running; this computer's key; port 22 rule |

More cases: [deployment guide](../infra/vm/README.md#problems).

## Busy-hour prediction

The model predicts the share of occupied slots from the zone, the hour and the day type (weekday, Saturday, Sunday).
Training runs in Python on a computer; the API runs the exported model in C#. It does not learn by itself.

Train again (Python 3.11) and test:

```powershell
py -3.11 -m venv artifacts/venv-occupancy
artifacts/venv-occupancy/Scripts/python -m pip install -r dl/requirements-occupancy.txt
artifacts/venv-occupancy/Scripts/python -m unittest tests/ai/test_occupancy_svr.py
artifacts/venv-occupancy/Scripts/python dl/scripts/train_occupancy_svr.py --api https://pakar-iup-dua.indonesiacentral.cloudapp.azure.com
Copy-Item artifacts/occupancy/occupancy-svr.onnx, artifacts/occupancy/occupancy-svr.json artifacts/vm-assets/models/
```

Then deploy (step 3 of the update). Scores are written to `artifacts/occupancy/metrics.json`. The newest seven
days are the test set.

| Result on 2026-11-30 (simulated data) | Mean absolute error |
| --- | --- |
| SVR | 1.68 percentage points |
| Plain average per zone, day type and hour | 1.30 percentage points |

All scores and their limits: [accuracy](ai/accuracy.md). The plain average is slightly better here, so compare both again once real data exists. A model belongs to the zones of
the database it was trained on.

## Simulated history

Simulated rows are marked `SnapshotUrl = 'dummy'`. They end on 2026-12-02; after that the 24-hour chart shows only real
detections. Remove them before collecting real data:

```sql
delete from "Detections" where "SnapshotUrl" = 'dummy';
```

## Run on your own computer

Needs the .NET 10 SDK and Docker Desktop.

```powershell
./scripts/dev-local.ps1
```

Open http://localhost:5184. Details are in the [main readme](../README.md#run-it-locally). Tests:

```powershell
dotnet test
node tests/js/ai-feeder.test.mjs
```

## Safety

- Never commit `.env` files, passwords, connection strings or private keys.
- Use a test database branch for experiments, never production.
- The demo clips and the model can be downloaded from the web server by anyone who knows their address. Do not put
  recordings with identifiable people or number plates there.
- The course allows one machine per group. Create no other Azure resource.
