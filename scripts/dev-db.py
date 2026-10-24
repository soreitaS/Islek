#!/usr/bin/env python3
"""Projeye özel yerel PostgreSQL geliştirme kümesi; standart Python dışında bağımlılık yok."""
import argparse
import json
import os
from pathlib import Path
import secrets
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
LOCAL = ROOT / ".local"
DATA = LOCAL / "postgres"
SETTINGS = LOCAL / "database.json"


def binary(name):
    directory = os.environ.get("ISLEK_PG_BIN")
    path = Path(directory) / name if directory else None
    if path and path.is_file():
        return str(path)
    found = shutil.which(name)
    if found:
        return found
    fallback = Path("/Library/PostgreSQL/18/bin") / name
    if fallback.is_file():
        return str(fallback)
    raise SystemExit(f"{name} bulunamadı. PostgreSQL 18 kurun veya ISLEK_PG_BIN tanımlayın.")


def run(command, **kwargs):
    return subprocess.run(command, cwd=ROOT, check=True, **kwargs)


def settings(create=False):
    if not SETTINGS.exists():
        if not create:
            raise SystemExit("Önce python3 scripts/dev-db.py start çalıştırın.")
        if DATA.exists():
            raise SystemExit("Kimlik bilgisi bulunamadı; mevcut veri klasörü otomatik değiştirilmedi.")
        LOCAL.mkdir(mode=0o700, exist_ok=True)
        config = {"port": int(os.environ.get("ISLEK_PG_PORT", "55432")),
                  "admin_password": secrets.token_hex(24), "app_password": secrets.token_hex(24)}
        descriptor = os.open(SETTINGS, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        with os.fdopen(descriptor, "w") as file:
            json.dump(config, file, indent=2)
    return json.loads(SETTINGS.read_text())


def connection(config, admin=False):
    user = "islek_migrator" if admin else "islek_app"
    password = config["admin_password" if admin else "app_password"]
    return (f"Host=127.0.0.1;Port={config['port']};Database=islek;Username={user};"
            f"Password={password};Timeout=5;Command Timeout=15")


def sql(config, statement, database="postgres", capture=False):
    env = dict(os.environ, PGPASSWORD=config["admin_password"], PGCONNECT_TIMEOUT="5")
    return run([binary("psql"), "-X", "-w", "-h", "127.0.0.1", "-p", str(config["port"]),
                "-U", "islek_migrator", "-d", database, "-v", "ON_ERROR_STOP=1", "-At"],
               input=statement, text=True, env=env, capture_output=capture)


def start(config):
    if not (DATA / "PG_VERSION").exists():
        password_file = LOCAL / "initdb-password"
        descriptor = os.open(password_file, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
        try:
            with os.fdopen(descriptor, "w") as file:
                file.write(config["admin_password"])
            run([binary("initdb"), "-D", str(DATA), "-U", "islek_migrator", "--encoding=UTF8",
                 "--locale=C", "--auth-host=scram-sha-256", "--auth-local=scram-sha-256",
                 "--pwfile", str(password_file)], stdout=subprocess.DEVNULL)
        finally:
            password_file.unlink(missing_ok=True)
    status = subprocess.run([binary("pg_ctl"), "status", "-D", str(DATA)],
                            cwd=ROOT, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if status.returncode != 0:
        run([binary("pg_ctl"), "start", "-D", str(DATA), "-l", str(LOCAL / "postgres.log"),
             "-o", f"-h 127.0.0.1 -p {config['port']} -k ''", "-w"], stdout=subprocess.DEVNULL)
    if sql(config, "SELECT 1 FROM pg_roles WHERE rolname='islek_app';", capture=True).stdout.strip() != "1":
        sql(config, f"CREATE ROLE islek_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOBYPASSRLS PASSWORD '{config['app_password']}';")
    if sql(config, "SELECT 1 FROM pg_database WHERE datname='islek';", capture=True).stdout.strip() != "1":
        sql(config, "CREATE DATABASE islek OWNER islek_migrator;")
    print(f"İşlek PostgreSQL hazır: 127.0.0.1:{config['port']}/islek (yalnızca yerel erişim).", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["start", "stop", "status", "migrate", "test", "run-api", "check-model"])
    parser.add_argument("--filter", help="Yalnızca eşleşen testleri çalıştırır.")
    parser.add_argument("--verbose", action="store_true", help="Ayrıntılı test çıktısı.")
    args = parser.parse_args()
    action = args.action
    config = settings(create=action in ("start", "run-api"))
    if action == "start":
        start(config)
    elif action == "stop":
        run([binary("pg_ctl"), "stop", "-D", str(DATA), "-m", "fast", "-w"])
    elif action == "status":
        run([binary("pg_ctl"), "status", "-D", str(DATA)])
    elif action in ("migrate", "check-model"):
        env = dict(os.environ, ConnectionStrings__Islek=connection(config, admin=True))
        for context in ("IslekIdentityDbContext", "IslekDbContext"):
            command = ["dotnet", "ef", "database", "update"] if action == "migrate" else [
                "dotnet", "ef", "migrations", "has-pending-model-changes"]
            run(command + ["--project", "Islek.Infrastructure", "--context", context], env=env)
        if action == "migrate":
            sql(config, (ROOT / "scripts/grant-runtime.sql").read_text(), database="islek")
    elif action == "test":
        env = dict(os.environ, ISLEK_TEST_ADMIN_CONNECTION=connection(config, admin=True),
                   ISLEK_TEST_APP_CONNECTION=connection(config))
        command = ["dotnet", "test", "Islek.Tests/Islek.Tests.csproj", "--no-restore", "-m:1"]
        if args.filter:
            command += ["--filter", args.filter]
        if args.verbose:
            command += ["--logger", "console;verbosity=detailed"]
        run(command, env=env)
    else:
        # Rider and terminal launches start the private local cluster if it is stopped.
        start(config)
        env = dict(os.environ, ConnectionStrings__Islek=connection(config),
                   DataProtection__KeyPath=str(LOCAL / "data-protection"))
        run(["dotnet", "run", "--project", "İşlek.Api", "--no-restore", "--launch-profile", "http"], env=env)


if __name__ == "__main__":
    main()
