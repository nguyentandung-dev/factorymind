"""Windows-only controller for a private, disposable FactoryMind demo."""
import argparse
import base64
import ctypes as ct
import hashlib
import json
import msvcrt
import os
from pathlib import Path
import re
import secrets
import socket
import subprocess as sp

ROOT = Path(__file__).resolve().parents[1]
HOME = Path(os.environ["LOCALAPPDATA"]) / "FactoryMindRC"
BASE = {k: v for k, v in os.environ.items() if not k.upper().startswith(("COMPOSE_", "FM_"))}


def require(ok, reason):
    if not ok:
        raise RuntimeError(reason)


def run(*cmd, data=None, capture=False, env=BASE, cwd=ROOT):
    return sp.run(cmd, input=data, check=True, cwd=cwd, env=env,
                  stdout=sp.PIPE if capture else None).stdout


def private(folder):
    folder.mkdir()
    sid = run("whoami", "/user", "/fo", "csv", "/nh", capture=True).decode("ascii", "ignore").split('"')[-2]
    require(re.fullmatch(r"S-[0-9-]+", sid), "Windows SID missing")
    run("icacls", folder, "/inheritance:r", "/grant:r", f"*{sid}:(OI)(CI)F", capture=True)


class Blob(ct.Structure):
    _fields_ = [("size", ct.c_uint32), ("ptr", ct.c_void_p)]


def protect(data, decrypt=False):
    # Current-user Windows DPAPI provides encryption and authenticated integrity.
    buf = ct.create_string_buffer(data)
    src, dst = Blob(len(data), ct.addressof(buf)), Blob()
    lib = ct.windll.crypt32
    fn = lib.CryptUnprotectData if decrypt else lib.CryptProtectData
    if not fn(ct.byref(src), None, None, None, None, 1, ct.byref(dst)):
        raise ValueError("DPAPI rejected package or account")
    try:
        return ct.string_at(dst.ptr, dst.size)
    finally:
        ct.windll.kernel32.LocalFree(ct.c_void_p(dst.ptr))


def encode(value):
    return json.dumps(value, sort_keys=True, separators=(",", ":")).encode()


def setup(folder, port, restored=None):
    require(1024 <= port <= 65535, "Invalid port")
    with socket.socket() as probe:
        probe.bind(("127.0.0.1", port))
    private(folder)
    project = "fmrc-" + secrets.token_hex(8)
    for resource, args in (("container", ["-a"]), ("volume", []), ("network", [])):
        found = run("docker", resource, "ls", *args, "--filter", "name=" + project, "-q", capture=True)
        require(not found.strip(), "Project already exists")
    config = dict(FM_PROJECT=project, FM_PORT=str(port), FM_DB=secrets.token_hex(32),
                  FM_TLS=secrets.token_hex(32), FM_JWT=base64.b64encode(secrets.token_bytes(32)).decode())
    run("dotnet", "dev-certs", "https", "--check", "--trust")
    run("powershell.exe", "-NoProfile", "-Command", """
        $ErrorActionPreference='Stop'
        $cert=Get-ChildItem Cert:\\CurrentUser\\My | Where-Object {
          $_.Subject -eq 'CN=localhost' -and $_.HasPrivateKey -and
          $_.FriendlyName -eq 'ASP.NET Core HTTPS development certificate' -and $_.NotAfter -gt (Get-Date)
        } | Sort-Object NotAfter -Descending | Select-Object -First 1
        Export-PfxCertificate -Cert $cert -FilePath $env:FM_CERT -Password (
          ConvertTo-SecureString $env:FM_TLS -AsPlainText -Force) | Out-Null
    """, env=BASE | {"FM_TLS": config["FM_TLS"], "FM_CERT": str(folder / "local.pfx")})
    (folder / "empty.env").touch()
    (folder / "config").write_bytes(protect(encode(config)))
    if restored:
        (folder / "roles.json").write_bytes(encode(restored))
    else:
        (folder / "admin").write_bytes(protect((secrets.token_hex(24) + "Az3!").encode()))


class Demo:
    def __init__(self, folder):
        self.folder = folder
        config = json.loads(protect((folder / "config").read_bytes(), True))
        self.project = config["FM_PROJECT"]
        require(re.fullmatch("fmrc-[a-f0-9]{16}", self.project), "Unexpected project")
        self.env = BASE | config | {"FM_CERT": str(folder / "local.pfx")}
        self.port = config["FM_PORT"]

    def compose(self, *args, **kwargs):
        return run("docker", "compose", "--env-file", self.folder / "empty.env",
                   "-p", self.project, "-f", "compose.release.yaml", *args, env=self.env, **kwargs)

    def db(self, *args, **kwargs):
        return self.compose("exec", "-T", "db", *args, **kwargs)

    def sql(self, sql):
        return self.db("psql", "-XAtq", "-v", "ON_ERROR_STOP=1", "-U", "factorymind",
                       data=sql.encode(), capture=True).decode().strip()

    def prepare(self):
        self.compose("--profile", "tools", "build")
        self.compose("up", "--no-build", "-d", "--wait", "db")
        require(self.sql("SELECT count(*) FROM pg_tables WHERE schemaname='public'") == "0",
                "Refusing a populated database")

    def migrate(self):
        self.compose("run", "--no-deps", "--rm", "-T", "migrate")

    def start(self):
        run("docker", "volume", "inspect", self.project + "_data", capture=True)
        self.compose("up", "--no-build", "-d", "api", "worker")
        for path in ("health", "ready", ""):
            run("curl.exe", "--fail", "--silent", "--show-error", "--retry", "15",
                "--retry-delay", "1", "--retry-all-errors", "--max-time", "5", "--noproxy", "*",
                f"https://localhost:{self.port}/{path}", capture=True)
        running = self.compose("ps", "--services", "--status", "running", capture=True).split()
        require(set(running) == {b"api", b"worker", b"db"}, "Unexpected running services")
        print(f"Healthy https://localhost:{self.port}/ ({self.project})", flush=True)

    def browser(self, mode):
        published = self.compose("port", "api", "8443", capture=True).decode().strip()
        require(published == "127.0.0.1:" + self.port, "Unexpected local demo endpoint")
        env = BASE | {"FM_PREVIEW_PORT": self.port, "FM_ROLES": str(self.folder / "roles.json")}
        if mode != "verify":
            env["FM_PREVIEW_PASSWORD"] = protect((self.folder / "admin").read_bytes(), True).decode()
        args = [] if mode == "ci" else ["--config", "release.config.ts", "--grep", mode]
        run("node", "node_modules/@playwright/test/cli.js", "test", *args, cwd=ROOT / "frontend", env=env)

    def init(self):
        self.prepare()
        self.migrate()
        password = protect((self.folder / "admin").read_bytes(), True)
        self.compose("run", "--no-deps", "--rm", "-T", "api", "provision-account",
                     data=b"PreviewAdmin\nAdmin\n\n" + password + b"\n")
        self.start()
        self.browser("seed")
        self.browser("verify")


def fingerprint(demo):
    # Writers are stopped. Digest every row, including order histories and file metadata.
    tables = demo.sql("SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY 1").splitlines()
    require(all(re.fullmatch(r"\w+", name) for name in tables), "Unexpected table name")
    summary = demo.sql("\n".join(
        f"""SELECT '{name}',count(*),encode(sha256(convert_to(coalesce(
            string_agg(row_hash,'' ORDER BY row_hash),''),'UTF8')),'hex')
            FROM (SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') row_hash
            FROM "{name}" t) s;""" for name in tables))
    counts, digests = {}, {}
    for row in summary.splitlines():
        name, count, digest = row.split("|")
        counts[name], digests[name] = int(count), digest
    for name in ("IncidentPhoto", "DocumentFile", "DocumentChunk", "ChatSource", "WorkOrderHistory",
                 "StockMovement", "SparePart", "FactoryGrant", "__EFMigrationsHistory"):
        require(counts[name] > 0, f"Empty fixture {name}")
    files = demo.sql("""
        SELECT 'pdf', "VersionId", encode(sha256("Bytes"),'hex') FROM "DocumentFile"
        UNION ALL SELECT 'photo', "Id", encode(sha256("Bytes"),'hex') FROM "IncidentPhoto"
        ORDER BY 1,2;
    """).splitlines()
    require(demo.sql("""
        SELECT count(*) FROM "DocumentFile" f FULL JOIN "DocumentVersion" v ON v."Id"=f."VersionId"
        WHERE upper(encode(sha256(f."Bytes"),'hex')) IS DISTINCT FROM v."Sha256";
    """) == "0", "Document metadata mismatch")
    require(demo.sql("""
        WITH ledger AS (SELECT *, sum("Delta") OVER
          (PARTITION BY "PartId" ORDER BY "Sequence") AS running FROM "StockMovement")
        SELECT (SELECT count(*) FROM ledger WHERE running <> "Balance") +
          (SELECT count(*) FROM "SparePart" p WHERE p."OnHand" <>
            coalesce((SELECT sum("Delta") FROM ledger WHERE "PartId"=p."Id"),0));
    """) == "0", "Inventory mismatch")
    migrations = demo.sql('SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1').splitlines()
    expected = sorted(p.stem for p in (ROOT / "src/FactoryMind.Infrastructure/Persistence/Migrations")
                      .glob("[0-9]*.cs") if not p.name.endswith(".Designer.cs"))
    require(migrations == expected, "Migration history differs from release")
    sequences = demo.sql("""SELECT sequencename,last_value FROM pg_sequences
                            WHERE schemaname='public' ORDER BY 1""").splitlines()
    vector = demo.sql("SELECT extversion FROM pg_extension WHERE extname='vector'")
    require(vector, "pgvector extension missing")
    return dict(counts=counts, tables=digests, attachments=files, migrations=migrations,
                sequences=sequences, vector=vector)


def snapshot(name):
    require(name and re.fullmatch("[a-z][a-z0-9-]{1,30}", name), "Supply --snapshot NAME")
    return HOME / (name + ".fmbackup")


def recipe():
    return {name: (ROOT / name).read_text(encoding="utf-8-sig") for name in
            ("compose.release.yaml", "release.Dockerfile", "release.Dockerfile.dockerignore", "dotnet-tools.json")}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def backup(demo, name):
    dest = snapshot(name)
    require(not dest.exists(), "Snapshot already exists")
    demo.start()
    try:
        demo.compose("stop", "api", "worker")
        before = fingerprint(demo)
        dump = demo.db("pg_dump", "-Fc", "--no-owner", "--no-acl", "-U", "factorymind",
                       "factorymind", capture=True)
        require(before == fingerprint(demo), "Source changed during dump")
        settings = dict(recipe=recipe(), roles=json.loads((demo.folder / "roles.json").read_bytes()),
                        source=demo.project, port=demo.port, profile="offline-v1")
        manifest = dict(version=1, data=before, dump=sha(dump), settings=sha(encode(settings)))
        package = protect(encode(dict(manifest=manifest, settings=settings,
                                      dump=base64.b64encode(dump).decode())))
        temp = dest.with_suffix(".partial")
        with temp.open("xb") as out:
            out.write(package)
            out.flush()
            os.fsync(out.fileno())
        unpack(temp.read_bytes())
        temp.rename(dest)
        print("Verified encrypted snapshot SHA256", sha(package))
        print("Dump SHA256", manifest["dump"])
        print("Configuration SHA256", manifest["settings"])
        print("Manifest SHA256", sha(encode(manifest)))
    finally:
        demo.start()


def unpack(package):
    content = json.loads(protect(package, True))
    manifest, settings = content["manifest"], content["settings"]
    dump = base64.b64decode(content["dump"], validate=True)
    if manifest["version"] != 1 or sha(dump) != manifest["dump"] or sha(encode(settings)) != manifest["settings"]:
        raise ValueError("Invalid checksum or format")
    require(settings["recipe"] == recipe() and settings["profile"] == "offline-v1", "Release configuration mismatch")
    return dump, settings, manifest["data"]


def read_package(name):
    return unpack(snapshot(name).read_bytes())


def restore(folder, port, package):
    dump, settings, expected = package
    require(str(port) != settings["port"], "Source port prohibited")
    setup(folder, port, settings["roles"])
    demo = Demo(folder)
    require(demo.project != settings["source"], "Source project prohibited")
    demo.prepare()
    demo.db("pg_restore", "--exit-on-error", "--single-transaction", "--no-owner", "--no-acl",
            "-U", "factorymind", "-d", "factorymind", data=dump)
    demo.migrate()
    require(fingerprint(demo) == expected, "Restored evidence differs")
    print("Matched counts and row digests", expected["counts"])
    print("Matched attachments", expected["attachments"])
    print("Ledger and migrations verified", len(expected["migrations"]), "pgvector", expected["vector"])
    demo.start()
    demo.browser("verify")


def failure_test(demo, name):
    raw = snapshot(name).read_bytes()
    _, settings, _ = unpack(raw)
    require(settings["source"] == demo.project, "Select the snapshot source")
    changed = json.loads(protect(raw, True))
    changed["manifest"]["dump"] = "0" * 64
    for case in (raw[:-16], protect(encode(changed))):
        try:
            unpack(case)
        except ValueError:
            continue
        raise RuntimeError("Damaged snapshot accepted")
    print("Truncation and incorrect dump checksum rejected before restore")


def target(name):
    require(re.fullmatch("[a-z][a-z0-9-]{1,30}", name), "Use a short lowercase demo name")
    return HOME / ("demo-" + name)


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("action", choices=["init", "start", "stop", "ci", "verify", "backup", "restore", "failure-test"])
    cli.add_argument("name")
    cli.add_argument("--port", type=int)
    cli.add_argument("--snapshot")
    args = cli.parse_args()
    endpoint = run("docker", "context", "inspect", "--format", "{{.Endpoints.docker.Host}}", capture=True)
    require(not BASE.get("DOCKER_HOST") and endpoint.strip().startswith(b"npipe:////./pipe/"),
            "Use a local Windows Docker context without a DOCKER_HOST override")
    require(not HOME.resolve().is_relative_to(ROOT), "Storage must be outside the checkout")
    if not HOME.exists():
        private(HOME)
    with (HOME / "lock").open("a+b") as lock:
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        folder = target(args.name)
        if args.action in ("init", "restore"):
            require(not folder.exists() and args.port, "Supply a fresh name and dedicated port")
            if args.action == "init":
                setup(folder, args.port)
                Demo(folder).init()
            else:
                restore(folder, args.port, read_package(args.snapshot))
            return
        demo = Demo(folder)
        match args.action:
            case "start":
                demo.start()
            case "stop":
                demo.compose("stop")
            case "ci" | "verify":
                demo.browser(args.action)
            case "backup":
                backup(demo, args.snapshot)
            case "failure-test":
                failure_test(demo, args.snapshot)


if __name__ == "__main__":
    main()
