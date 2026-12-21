# -*- coding: utf-8 -*-
"""Publie une version de ZeLynk.

Usage : python scripts/release.py 0.2.0            (stable)
        python scripts/release.py 0.2.0-beta.1     (bêta : release marquée « pré-version »)

Il faut d'abord écrire release-notes/v<version>.md.
1. met la version à jour (Windows + Android), lance les tests .NET ;
2. compile et signe l'APK et l'AAB sur ce poste (le keystore ne quitte jamais signing/) ;
3. commit, tag, push : GitHub Actions construit, installe et teste l'installeur et la version portable,
   puis crée la release en brouillon ;
4. ajoute l'APK et l'AAB, écrit SHA256SUMS.txt, le signe avec signing/release-signing.pem et publie.
L'accès GitHub est celui déjà enregistré dans le gestionnaire d'identifiants Git (jamais affiché ni écrit).
"""
import hashlib, json, os, re, shutil, subprocess, sys, time, urllib.error, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
os.chdir(ROOT)
REPO = "PrimeSyntaxTiktok/ZeLynk"
JAVA_HOME = os.environ.get("JAVA_HOME") or os.path.join(os.path.expanduser("~"), "dev-tools", "jdk17")
WINDOWS_ASSETS = ["ZeLynk-Windows-x64-Setup.exe", "ZeLynk-Windows-x64-Portable.zip"]


def run(*cmd, cwd=None, env=None):
    print(">", " ".join(cmd[:4]), "…" if len(cmd) > 4 else "")
    subprocess.run(cmd, cwd=cwd, env=env, check=True, shell=(os.name == "nt" and cmd[0].endswith((".bat", "gradlew"))))


def git(*a):
    run("git", "-c", "user.name=PrimeSyntaxTiktok", "-c", "user.email=PrimeSyntaxTiktok@users.noreply.github.com", *a)


def github_token():
    cred = subprocess.run(["git", "credential", "fill"], input="protocol=https\nhost=github.com\n\n",
                          capture_output=True, text=True).stdout
    t = next((l.split("=", 1)[1] for l in cred.splitlines() if l.startswith("password=")), None)
    return t or sys.exit("Aucun accès GitHub dans le gestionnaire d'identifiants Git.")


def api(token, method, url, body=None, kind="application/json"):
    if not url.startswith("http"):
        url = "https://api.github.com" + url
    data = body if isinstance(body, (bytes, type(None))) else json.dumps(body).encode()
    req = urllib.request.Request(url, method=method, data=data, headers={
        "Authorization": "Bearer " + token, "Accept": "application/vnd.github+json",
        "User-Agent": "zelynk-release", "Content-Type": kind})
    with urllib.request.urlopen(req, timeout=900) as r:
        return json.loads(r.read() or b"null")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def set_version(v):
    p = "Directory.Build.props"
    s = open(p, encoding="utf-8").read()
    open(p, "w", encoding="utf-8").write(re.sub(r"<Version>[^<]+</Version>", f"<Version>{v}</Version>", s, count=1))
    p = "apps/android/gradle.properties"
    s = open(p, encoding="utf-8").read()
    open(p, "w", encoding="utf-8").write(re.sub(r"(?m)^zelynk\.version=.*$", f"zelynk.version={v}", s, count=1))


def build_android(v):
    env = dict(os.environ, JAVA_HOME=JAVA_HOME)
    gradlew = os.path.join(ROOT, "apps", "android", "gradlew.bat" if os.name == "nt" else "gradlew")
    run(gradlew, "--console=plain", "-q", ":app:assembleRelease", ":app:bundleRelease", cwd="apps/android", env=env)
    os.makedirs("dist", exist_ok=True)
    out = "apps/android/app/build/outputs"
    shutil.copyfile(f"{out}/apk/release/app-release.apk", "dist/ZeLynk-Android.apk")
    shutil.copyfile(f"{out}/bundle/release/app-release.aab", "dist/ZeLynk-Android.aab")
    apksigner = os.path.join(os.environ.get("ANDROID_HOME", os.path.join(os.path.expanduser("~"), "dev-tools", "android-sdk")), "build-tools", "37.0.0",
                             "apksigner.bat" if os.name == "nt" else "apksigner")
    if os.path.exists(apksigner):
        out = subprocess.run([apksigner, "verify", "--print-certs", "dist/ZeLynk-Android.apk"], env=env, capture_output=True, text=True, shell=os.name == "nt")
        if out.returncode != 0 or "CN=ZeLynk" not in out.stdout:
            sys.exit("APK mal signé :\n" + out.stdout + out.stderr)
        print("APK signé :", next(l for l in out.stdout.splitlines() if "DN" in l))


def wait_for_draft(token, tag):
    print("Attente de la CI (installeur et version portable)…")
    deadline = time.time() + 60 * 60
    while time.time() < deadline:
        runs = api(token, "GET", f"/repos/{REPO}/actions/runs?event=push&per_page=20")["workflow_runs"]
        run_ = next((r for r in runs if r["head_branch"] == tag and r["name"] == "Release"), None)
        if run_ and run_["status"] == "completed" and run_["conclusion"] != "success":
            sys.exit(f"La CI a échoué : {run_['html_url']}")
        for r in api(token, "GET", f"/repos/{REPO}/releases?per_page=20"):
            if r["tag_name"] == tag:
                names = {a["name"] for a in r["assets"]}
                if all(n in names for n in WINDOWS_ASSETS) and (not run_ or run_["status"] == "completed"):
                    return r
        time.sleep(30)
    sys.exit("La CI n'a pas créé la release dans le délai.")


def asset_sha256(token, asset):
    digest = asset.get("digest") or ""
    if digest.startswith("sha256:"):
        return digest.split(":", 1)[1]
    # Ancienne API sans empreinte : téléchargement de notre propre fichier pour la calculer.
    req = urllib.request.Request(asset["url"], headers={"Authorization": "Bearer " + token, "Accept": "application/octet-stream",
                                                        "User-Agent": "zelynk-release"})
    h = hashlib.sha256()
    with urllib.request.urlopen(req, timeout=900) as r:
        for chunk in iter(lambda: r.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def upload(token, release, path, name):
    for a in release["assets"]:
        if a["name"] == name:
            api(token, "DELETE", a["url"])
    url = release["upload_url"].split("{")[0] + "?name=" + name
    with open(path, "rb") as f:
        api(token, "POST", url, f.read(), "application/octet-stream")
    print("  envoyé :", name)


def main():
    if len(sys.argv) != 2 or not re.fullmatch(r"\d+\.\d+\.\d+(-(beta|nightly)\.\d+)?", sys.argv[1]):
        sys.exit("Usage : python scripts/release.py X.Y.Z[-beta.N]")
    v = sys.argv[1]
    tag = f"v{v}"
    if not os.path.exists(f"release-notes/{tag}.md"):
        sys.exit(f"Écris d'abord release-notes/{tag}.md")
    for f in ("signing/android.properties", "signing/release-signing.pem"):
        if not os.path.exists(f):
            sys.exit(f"{f} manquant : impossible de signer.")
    token = github_token()

    set_version(v)
    run("dotnet", "test", "tests/ZeLynk.Tests", "-c", "Release", "--nologo")
    build_android(v)

    git("add", "-A")
    if subprocess.run(["git", "diff", "--cached", "--quiet"]).returncode:
        git("commit", "-m", f"ZeLynk {v}\n\nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>")
    git("tag", tag)
    git("push", "-u", "origin", "main")
    git("push", "origin", tag)

    release = wait_for_draft(token, tag)
    print("Release en brouillon prête :", release["html_url"])

    sums = {a["name"]: asset_sha256(token, a) for a in release["assets"] if a["name"] in WINDOWS_ASSETS}
    for name in ("ZeLynk-Android.apk", "ZeLynk-Android.aab"):
        sums[name] = sha256(f"dist/{name}")
    order = WINDOWS_ASSETS + ["ZeLynk-Android.apk", "ZeLynk-Android.aab"]
    with open("dist/SHA256SUMS.txt", "w", encoding="utf-8", newline="\n") as f:
        f.write("".join(f"{sums[n]}  {n}\n" for n in order))
    run("dotnet", "run", "--project", "scripts/signtool", "-c", "Release", "--", "sign", "signing/release-signing.pem", "dist/SHA256SUMS.txt")
    pub = re.search(r'PublicKey\s*=\s*"([A-Za-z0-9+/=]+)"', open("core/update/Updater.cs", encoding="utf-8").read()).group(1)
    run("dotnet", "run", "--project", "scripts/signtool", "-c", "Release", "--", "verify", pub, "dist/SHA256SUMS.txt")

    for name in ("ZeLynk-Android.apk", "ZeLynk-Android.aab", "SHA256SUMS.txt", "SHA256SUMS.txt.sig"):
        upload(token, release, f"dist/{name}", name)

    pre = "-" in v
    api(token, "PATCH", f"/repos/{REPO}/releases/{release['id']}",
        {"draft": False, "prerelease": pre, "make_latest": "false" if pre else "true"})
    print(f"Publiée : https://github.com/{REPO}/releases/tag/{tag}")


if __name__ == "__main__":
    main()
