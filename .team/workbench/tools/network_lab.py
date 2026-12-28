"""Opt-in local-only qBittorrent 5 lab. Supply the executable, never a profile.

The executable is run from its supplied path, not copied to a fresh temporary
directory per run: Windows Firewall identifies programs by full executable
path, so a random path would trigger its allow prompt on every run.
"""
import base64, secrets
import hashlib, http.client, http.server, json, os, socket, subprocess
import sys, tempfile, threading, time, urllib.parse
from pathlib import Path

LOOP = "127.0.0.1"
CHUNK = 16384
DATA = os.urandom(CHUNK * 128)
counts = {}
offline = threading.Event()
cookies = {}


def enc(v):
    if isinstance(v, int):
        return b"i%d" % v + b"e"
    if isinstance(v, dict):
        return b"d" + b"".join(enc(k)+enc(v[k]) for k in sorted(v)) + b"e"
    return b"%d:" % len(v) + v


def port():
    with socket.socket() as s:
        s.bind((LOOP, 0))
        return s.getsockname()[1]


class Source(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.server.proxy:
            key = "lookup" if self.path.startswith("http://lookup.invalid/") else "other_proxy"
            data = b"synthetic" if key == "lookup" else b""
        elif self.path.startswith("/announce"):
            key = "tracker"
            data = enc({b"interval": 60, b"peers": b""})
        else:
            key = "webseed"
            data = b"" if offline.is_set() else DATA
        counts[key] = counts.get(key, 0)+1
        counts[key+"_bytes"] = counts.get(key+"_bytes", 0)+len(data)
        self.send_response(200 if data else 503)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        if key=="webseed" and data:
            for i in range(0,len(data),65536):
                self.wfile.write(data[i:i+65536])
                time.sleep(.025)
        else:
            self.wfile.write(data)

    def do_CONNECT(self):
        counts["tunnels"] = counts.get("tunnels", 0)+1
        self.send_error(503)


def server(proxy):
    srv = http.server.ThreadingHTTPServer((LOOP, 0), Source)
    srv.proxy = proxy
    threading.Thread(target=srv.serve_forever, daemon=True).start()
    return srv.server_port


def call(p, route, fields=None, torrent=None):
    headers = {"Referer": f"http://{LOOP}:{p}/"}
    if p in cookies:
        headers["Cookie"] = cookies[p]
    body = None
    if fields is not None:
        body = urllib.parse.urlencode(fields)
        headers["Content-Type"] = "application/x-www-form-urlencoded"
    if torrent:
        headers["Content-Type"] = "multipart/form-data; boundary=LabBoundary"
        body = (b'--LabBoundary\r\nContent-Disposition: form-data; name="torrents"; filename="a.torrent"\r\n'
                b'Content-Type: application/x-bittorrent\r\n\r\n'+torrent+b'\r\n--LabBoundary--\r\n')
    c = http.client.HTTPConnection(LOOP, p, timeout=2)
    try:
        c.request("POST" if body is not None else "GET", "/api/v2/"+route, body, headers)
        r = c.getresponse()
        assert r.status in (200,204), r.status
        if route=="auth/login":
            assert r.getheader("Set-Cookie")
            cookies[p] = r.getheader("Set-Cookie").split(";")[0]
        result = r.read()
        return json.loads(result) if result.startswith((b"{", b"[")) else None
    finally:
        c.close()


def read_peer(listen, digest):
    import struct
    with socket.create_connection((LOOP,listen),timeout=5) as s:
        f = s.makefile("rb")
        s.sendall(b"\x13BitTorrent protocol"+bytes(8)+digest+os.urandom(20))
        assert f.read(68)[28:48]==digest
        s.sendall(b"\x00\x00\x00\x01\x02")
        for _ in range(20):
            n, = struct.unpack(">I",f.read(4))
            assert n<65536
            msg=f.read(n)
            if msg==b"\x01":
                s.sendall(struct.pack(">IBIII",13,6,0,0,CHUNK))
            if msg[:1]==b"\x07":
                assert msg[9:]==DATA[:CHUNK]
                return len(msg)-9
        raise RuntimeError("no piece")


def verify_stopped(p, expected):
    # The stop response and Web API startup can both precede the torrent snapshot.
    deadline = time.monotonic()+8
    while time.monotonic()<deadline:
        rows = call(p,"torrents/info")
        if rows:
            assert len(rows)==1 and rows[0]["hash"]==expected and not rows[0]["downloaded"]
            if rows[0]["state"]=="stoppedDL":
                return
        time.sleep(.2)
    raise RuntimeError("stop not confirmed")


def measure(exe, root, fast, proxy, source, explicit=False, search=True, restart=False):
    counts.clear()
    p, listen = port(), port()
    save = root/"data"
    save.mkdir()
    ini = root/"profile/qBittorrent/config/qBittorrent.ini"
    ini.parent.mkdir(parents=True)
    password = secrets.token_hex(32)
    salt = os.urandom(16)
    digest = hashlib.pbkdf2_hmac("sha512",password.encode(),salt,100000,64)
    ini.write_text(fr"""[LegalNotice]
Accepted=true
[GUI]
StartUpWindowState=Hidden
[Preferences]
General\Locale=en
General\CheckForUpdates=false
Advanced\GeoIP=false
[Application]
FileLogger\Enabled=false
FileLogger\Path={root.as_posix()}
[Network]
PortForwardingEnabled=false
[BitTorrent]
Session\InterfaceAddress={LOOP}
Session\Port={listen}
Session\DHTEnabled=false
Session\PeXEnabled=false
Session\LSDEnabled=false
Session\DefaultSavePath={save.as_posix()}
Session\QueueingSystemEnabled=true
[WebUI]
Enabled=true
Address={LOOP}
Username=lab
Password_PBKDF2="@ByteArray({base64.b64encode(salt).decode()}:{base64.b64encode(digest).decode()})"
ServerDomains="127.0.0.1;localhost"
Port={p}
LocalHostAuth=true
UseUPnP=false
""", encoding="utf8")
    binary = Path(exe).resolve()
    if not binary.is_file():
        raise FileNotFoundError(f"qBittorrent executable not found: {binary}")
    env = dict(os.environ)
    for key in list(env):
        if key.lower().endswith("_proxy"):
            del env[key]
    if search: env["HTTP_PROXY"] = env["HTTPS_PROXY"] = f"http://{LOOP}:{proxy}"
    def launch():
        cookies.pop(p,None)
        proc = subprocess.Popen([binary, "--profile="+str(root/"profile")], cwd=root, env=env,
                                creationflags=subprocess.CREATE_NO_WINDOW, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            for _ in range(6):
                try:
                    call(p,"auth/login",{"username":"lab","password":password})
                    prefs = call(p,"app/preferences")
                    assert prefs["save_path"].rstrip("\\/").lower().replace("\\","/") == save.as_posix().lower()
                    return proc,prefs
                except OSError:
                    if proc.poll() is not None: raise RuntimeError("lab exited")
                    time.sleep(.2)
            raise RuntimeError("startup timeout")
        except BaseException:
            if proc.poll() is None:
                proc.terminate()
                proc.wait(8)
            raise

    proc,prefs = launch()
    ready = False
    try:
        ready = True
        assert not any(prefs[x] for x in ["dht","pex","lsd"])
        assert prefs["current_interface_address"] == LOOP
        assert prefs["proxy_type"] == "None"
        settings = dict(max_connec=1000 if fast else 200, max_connec_per_torrent=200 if fast else 40,
                        max_active_downloads=12 if fast else 2,max_active_torrents=13 if fast else 3,
                        dl_limit=0 if fast else 1048576,up_limit=262144 if fast else 65536)
        if explicit:
            settings.update(proxy_type="HTTP",proxy_ip=LOOP,proxy_port=proxy,proxy_bittorrent=True,proxy_peer_connections=True)
        call(p,"app/setPreferences",{"json":json.dumps(settings)})
        current = call(p,"app/preferences")
        assert all(current[k]==v for k,v in settings.items())
        if search:
            c = http.client.HTTPConnection(LOOP, proxy, timeout=1)
            c.request("GET","http://lookup.invalid/meta")
            assert c.getresponse().read()==b"synthetic"
            c.close()
        pieces = b"".join(hashlib.sha1(DATA[i:i+CHUNK]).digest() for i in range(0,len(DATA),CHUNK))
        info = {b"length":len(DATA), b"name":b"sample.bin", b"piece length":CHUNK, b"pieces":pieces,b"private":1}
        host = f"http://{LOOP}:{source}".encode()
        torrent = enc({b"announce":host+b"/announce",b"info":info,b"url-list":host+b"/sample.bin"})
        start = time.monotonic()
        if restart:
            offline.set()
        call(p,"torrents/add",torrent=torrent)
        if restart:
            time.sleep(4)
            rows = call(p,"torrents/info")
            assert len(rows)==1 and not rows[0]["downloaded"] and counts.get("webseed")
            assert not counts.get("other_proxy") and not counts.get("tunnels")
            print("direct unavailable",counts)
            selected = {"hashes":rows[0]["hash"]}
            call(p,"torrents/stop",selected)
            verify_stopped(p,selected["hashes"])
            call(p,"app/shutdown",{})
            ready = False
            proc.wait(12)
            offline.clear()
            proc,prefs = launch()
            ready = True
            assert prefs["proxy_type"]=="None"
            verify_stopped(p,selected["hashes"])
            start = time.monotonic()
            call(p,"torrents/start",selected)
        peak = peers = 0
        latency = []
        for _ in range(45 if explicit else 150):
            then = time.monotonic()
            rows = call(p,"torrents/info")
            latency.append(round((time.monotonic()-then)*1000))
            peak = max(peak,len([r for r in rows if r["state"]=="downloading"]))
            peers = max(peers,sum(r["num_seeds"]+r["num_leechs"] for r in rows))
            if rows and rows[0]["progress"]==1:
                break
            time.sleep(.1)
        print("explicit" if explicit else "search" if search else "no proxy", "fast" if fast else "quiet",counts,"active",peak,"peers",peers,"max_api_ms",max(latency),
              "elapsed",round(time.monotonic()-start,2),"up",sum(r["uploaded"] for r in rows))
        if explicit:
            assert counts.get("other_proxy",0)+counts.get("tunnels",0)>0
            assert not counts.get("webseed") and not rows[0]["downloaded"]
            return
        assert len(rows)==1 and (save/"sample.bin").read_bytes()==DATA
        print("verified_peer_upload",read_peer(listen,hashlib.sha1(enc(info)).digest()))
        assert counts.get("lookup",0)==int(search) and not counts.get("other_proxy") and not counts.get("tunnels")
    finally:
        if ready:
            try:
                call(p,"app/shutdown",{})
            except OSError:
                pass
        try:
            proc.wait(8)
        except subprocess.TimeoutExpired:
            proc.terminate()
            proc.wait(8)


if __name__=="__main__":
    if not __debug__: raise RuntimeError("assertions required")
    proxy, source = server(True), server(False)
    with tempfile.TemporaryDirectory(prefix="MikuLab-") as tmp:
        measure(Path(sys.argv[1]).resolve(),Path(tmp),True,proxy,source,restart=True)
    for fast,explicit,search in [(True,False,False),(True,False,True),(False,False,True),(True,True,True)]:
        with tempfile.TemporaryDirectory(prefix="MikuLab-") as tmp:
            measure(Path(sys.argv[1]).resolve(),Path(tmp),fast,proxy,source,explicit,search)
