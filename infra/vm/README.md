# PAKAR on one virtual machine

Web (Caddy), API and video worker run with Docker Compose on one Ubuntu server. The database is on Neon.

Course rules: one `Standard_B2ls_v2` machine with one disk of at most 32 GiB, and it runs only from one day before the
presentation (earlier only with the assistant's permission). Create no other Azure resource.

Replace every `<...>`. Commands run on your computer (PowerShell, repository root) unless marked **server**.

## 0. Before the day

- `az login`, Docker Desktop and an SSH key pair that the machine accepts.
- `infra/vm/.env.production`, a copy of `.env.example` with production values:
  - `SITE_ADDRESS=<label>.<region>.cloudapp.azure.com`, `SITE_URL=https://<same address>`
  - `ASSETS_DIR=/opt/pakar/assets`, no `HTTP_PORT` or `HTTPS_PORT`
  - `IMAGE_PREFIX=ghcr.io/<owner in lower case>/pakar`, `IMAGE_TAG=<full 40-character commit hash>`
  - new `Jwt__Key` and `Ingest__ApiKey`, the production `DATABASE_URL`, an admin password of 12 characters or more
- `artifacts/vm-assets/models/best.onnx` and any bundled recordings in `artifacts/vm-assets/videos/`. Admins can
  also upload recordings from **Cameras** and play them in **Video Monitor**.
- Optional, for predicted busy hours on the analytics page: `occupancy-svr.onnx` and `occupancy-svr.json` in
  `artifacts/vm-assets/models/`. Train them with `python dl/scripts/train_occupancy_svr.py --api https://<address>`
  (packages in `dl/requirements-occupancy.txt`) and copy both files from `artifacts/occupancy/`. The model belongs to
  the zones of that database.
- Only to load the four demo clips into a database: Python 3.11 or newer with `pip install opencv-python-headless`.

After the first setup, steps 3 and 4 and the AI switch are one command each with
[pakar-vm.ps1](pakar-vm.ps1); see [run and operate](../../docs/operations.md).

## Database and videos

Do this before the first start with a new database or a new version.

**Migrations.** The API does not change the database on the server. Apply new migrations from your computer, first to a
test branch, then to production, with the **direct** (not pooled) connection string of that branch:

```powershell
$env:DATABASE_URL_UNPOOLED = "<direct connection string>"; $env:DATABASE_URL = $env:DATABASE_URL_UNPOOLED
dotnet ef migrations list --project src/Pakar.Migrations.Postgres --startup-project src/Pakar.Api   # shows (Pending)
dotnet ef database update --project src/Pakar.Migrations.Postgres --startup-project src/Pakar.Api
$env:DATABASE_URL = $null; $env:DATABASE_URL_UNPOOLED = $null
```

**Videos.** The video files are not stored in the database.

| Stored where | What |
| --- | --- |
| Folder `artifacts/vm-assets/videos/`, on the server `/opt/pakar/assets/videos/` | The video files, read by the worker and the API |
| Docker volume `video_uploads` | Recordings uploaded from **Cameras** |
| Database | Per camera: the video file name, one reference image and the slot shapes |

To upload a recording, open **Cameras**, add or edit a camera, choose an MP4 or WebM file (up to 200 MB) and save.
Uploaded recordings are served through the admin API and persist across deployments on the same VM.

For bundled recordings, copy the files and set up the cameras once per database, either on the admin pages (**Cameras**, then
**Slot polygon editor**) or, for the four demo clips, with the import below. It is needed once for each database, not for
each deployment.

### Load the four demo clips into a database

Details of the clips: [demo notes](../../docs/ai/four-zone-10-rois/README.md). Always pass the manifest shown here; the
script's default manifest belongs to older clips.

The script only talks to an API on your own computer, so start a temporary one. The settings file decides which database
is changed (`.env` for the test branch, `.env.production` for production). It also creates the administrator named in that
file if the account does not exist.

```powershell
Copy-Item docs/ai/four-zone-10-rois/videos/*.mp4 artifacts/vm-assets/videos/

$file = "infra/vm/.env.production"
$tag = ((Get-Content $file) -match '^IMAGE_TAG=') -replace '^IMAGE_TAG=',''
docker run -d --name pakar-import --env-file $file -e ASPNETCORE_ENVIRONMENT=Production -e Database__ApplyMigrationsOnStartup=false -p 127.0.0.1:8099:8080 "ghcr.io/<owner>/pakar-api:$tag"
curl.exe --retry 30 --retry-delay 3 --retry-all-errors http://127.0.0.1:8099/health/ready     # Healthy

$env:PAKAR_DEMO_ADMIN_EMAIL = ((Get-Content $file) -match '^Admin__Email=') -replace '^Admin__Email=',''
$env:PAKAR_DEMO_ADMIN_PASSWORD = ((Get-Content $file) -match '^Admin__Password=') -replace '^Admin__Password=',''
python scripts/configure-four-zone-demo.py --api http://127.0.0.1:8099 --manifest docs/ai/four-zone-10-rois/manifest.json --videos docs/ai/four-zone-10-rois/videos

docker rm -f pakar-import
$env:PAKAR_DEMO_ADMIN_EMAIL = $null; $env:PAKAR_DEMO_ADMIN_PASSWORD = $null
```

Each zone prints `10/10 slots calibrated`. The script stops without writing if a camera already has another video or other
slot shapes.

## 1. Start the machine

```powershell
az resource list -g <resource group> -o table      # names of the machine, public IP and NSG
az vm start -g <resource group> -n <vm name>
az vm show -d -g <resource group> -n <vm name> --query "{size:hardwareProfile.vmSize,power:powerState,ip:publicIps}"
az disk list -g <resource group> -o table          # one disk, Standard SSD or HDD (LRS), 32 GiB or less
```

## 2. Address and firewall (once)

```powershell
az network public-ip update -g <resource group> -n <public ip name> --dns-name <label>
az network nsg rule create -g <resource group> --nsg-name <nsg name> -n web --priority 310 --protocol Tcp --access Allow --destination-port-ranges 80 443
az network nsg rule create -g <resource group> --nsg-name <nsg name> -n ssh-team --priority 320 --protocol Tcp --access Allow --destination-port-ranges 22 --source-address-prefixes <your public ip>
az network nsg rule list -g <resource group> --nsg-name <nsg name> -o table
```

An older rule that opens port 22 to everyone wins over `ssh-team` if its priority number is lower. After `ssh-team`
exists, remove it: `az network nsg rule delete -g <resource group> --nsg-name <nsg name> -n <old rule name>`. If a
priority is already taken, use another free number.

## 3. Upload

```powershell
./infra/vm/upload.ps1 -VmHost <address> -User <user>
ssh -i $HOME/.ssh/id_ed25519 <user>@<address>
```

If your key is another file (for example a `.pem` from Azure), add `-Key <path>` to the first command and use the same
path after `-i`.

## 4. Install and start (**server**)

```bash
cd ~/pakar-upload
sed -i 's/\r$//' setup.sh deploy.sh compose.yml .env
bash setup.sh
cp compose.yml deploy.sh /opt/pakar/
install -m 600 .env /opt/pakar/.env && rm .env
cp -r vm-assets/. /opt/pakar/assets/
```

Only if the images are private, log in with a read-only token (paste it at the password prompt):

```bash
sg docker -c 'docker login ghcr.io -u <github user>'
```

Start:

```bash
sg docker -c 'bash /opt/pakar/deploy.sh'
```

## 5. Check

```powershell
curl.exe https://<address>/health/ready                              # Healthy
curl.exe -s -o NUL -w "%{http_code}" https://<address>/test-db       # 404
```

Then in a browser on a phone with mobile data: map, login, admin pages, every video source updating.

**server** (first `exit` and connect again, so that your user can run `docker`):

```bash
docker compose -f /opt/pakar/compose.yml ps
docker compose -f /opt/pakar/compose.yml logs --since 5m
docker stats --no-stream
df -h /
```

Reboot once (`sudo reboot`), wait 3 minutes and check again; nothing needs to be started by hand.

## On the presentation day

`Standard_B2ls_v2` is a burstable machine: above its base level of 30 % the processor spends credits, which are limited
(60 at the start, 36 earned per hour while idle; see Microsoft's Bsv2 documentation). The video worker needs more than
the base level, so keep it stopped until it is needed (**server**):

```bash
docker compose -f /opt/pakar/compose.yml stop ai      # right after deploying
docker compose -f /opt/pakar/compose.yml start ai     # about 30 minutes before presenting
```

The portal shows the balance under the machine's **Metrics**, *CPU Credits Remaining*. While the worker is stopped the
map shows no live data.

## Change or roll back

Edit `IMAGE_TAG` in `/opt/pakar/.env`, then run `bash /opt/pakar/deploy.sh` (**server**).

## Stop

```powershell
az vm deallocate -g <resource group> -n <vm name>
```

Shutting down from inside the machine does not release it. Configuration, files and the static address are kept.

## Problems

Run the `docker compose` commands below on the server inside `/opt/pakar`.

| Symptom | Check |
| --- | --- |
| No certificate | DNS label equals `SITE_ADDRESS`; port 80 open; `docker compose logs web` |
| `api` unhealthy | `DATABASE_URL`; `docker compose logs api` |
| `ai` restarts | `assets/models/best.onnx` present and readable |
| Map stays grey | Camera video names match the files; slots drawn; `docker compose logs ai` |
| Cannot reach the server | Machine running; NSG rules; your IP changed |
