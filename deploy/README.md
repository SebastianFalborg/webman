# Deploying WebMan Plaza (isoap.dk)

Nothing here touches your home IP. The only public endpoints are Cloudflare
(frontend) and the Infomaniak Public Cloud VM (hub), reached through
Cloudflare's proxy where noted.

## 1. Infomaniak Public Cloud VM (verified working, 2026-11-28)

Project `PCP-7FEWPEW`, instance `webman-hub`, Ubuntu 24.04, flavor `a1-ram2-disk0`
(1 vCPU / 2 GB), public IP `200.234.120.190`. Cost ≈ 5.73 €/mo (instance 2.65 +
IPv4 3.00 + 1 GB volume 0.08), covered by the 300 € trial until 2027-02-28.

Gotchas found the hard way:
- `a1-ram2-disk0` has **zero disk**: must boot from a **volume** created from the
  image, "boot from image" fails with 403 "Only volume-backed servers are
  allowed for flavors with zero disk".
- The `default` security group ships with **no public ingress**; add CIDR rules.
- The OpenStack user has no `admin` role but member/creator is enough.

Commands (after `source <project>-openstack-openrc.sh`):
```bash
openstack key pair create --public-key ~/.ssh/id_ed25519.pub webman
openstack security group rule create --ingress --protocol tcp --dst-port 22  --remote-ip 0.0.0.0/0 default
openstack security group rule create --ingress --protocol tcp --dst-port 80  --remote-ip 0.0.0.0/0 default
openstack security group rule create --ingress --protocol tcp --dst-port 443 --remote-ip 0.0.0.0/0 default
IMG=$(openstack image list --name "Ubuntu 24.04" -f value -c ID | head -1)
openstack volume create --image "$IMG" --size 10 webman-boot
openstack server create --volume webman-boot --flavor a1-ram2-disk0 \
  --network ext-net1 --security-group default --key-name webman webman-hub
# deploy:
tar czf - -C ~/git/webman --exclude=bin --exclude=obj --exclude=hub/data . \
  | ssh ubuntu@<IP> 'sudo mkdir -p /opt/webman && sudo tar xzf - -C /opt/webman && sudo chown -R ubuntu:ubuntu /opt/webman'
ssh ubuntu@<IP> 'apt-get install -y ca-certificates curl gnupg; \
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg | sudo gpg --dearmor -o /etc/apt/keyrings/docker.gpg; \
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.gpg] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo $VERSION_CODENAME) stable" > /etc/apt/sources.list.d/docker.list; \
  apt-get update && apt-get install -y docker-ce docker-ce-cli containerd.io docker-compose-plugin git'
ssh ubuntu@<IP> 'cd /opt/webman && sudo docker compose -f deploy/compose.yaml up -d --build'
```
Caddy gets the Let's Encrypt cert for `hub.isoap.dk` automatically once the DNS
record exists (it retries on its own).

## 2. DNS — move isoap.dk nameservers to Cloudflare

1. At simply.com, change the nameservers for `isoap.dk` to the two Cloudflare
   nameservers shown when you add the site at dash.cloudflare.com.
2. In the Cloudflare zone for `isoap.dk`, add:
   | Record | Type | Target | Proxy |
   |---|---|---|---|
   | `isoap.dk` | CNAME | `<pages-project>.pages.dev` | proxied (orange) |
   | `www` | CNAME | `<pages-project>.pages.dev` | proxied |
   | `hub` | A | `200.234.120.190` | proxied (orange) — WebSockets pass through |
3. SSL/TLS mode: **Full (strict)** works because Caddy on the VPS has a real LE cert.
4. After the `hub` record exists and propagates, verify: `curl https://hub.isoap.dk/health` → `"ok"`.

## 3. Frontend — Cloudflare Pages

```bash
cd web
dotnet publish -c Release
npx wrangler pages deploy bin/Release/net11.0/publish/wwwroot --project-name webman-plaza
```

Caching: `web/wwwroot/_headers` sets `immutable, max-age=1y` on the hashed
`_framework/*` files and `no-cache` on everything else; Cloudflare serves
Brotli automatically. First load is a few hundred KB compressed, repeat
visits boot from cache.

## 4. Hub URL

The client reads `HubUrl` from `web/wwwroot/appsettings.json`
(default `https://hub.isoap.dk/lobby`). For local dev, run the hub
(`dotnet run --project hub`, port 5080) and the web app
(`dotnet run --project web`) and override `HubUrl` to
`http://127.0.0.1:5080/lobby`.
