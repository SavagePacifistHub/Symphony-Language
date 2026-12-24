#!/usr/bin/env python3
"""One-time, idempotent replacement of the initial public v0.2.0 release.

Stage all new assets as a draft before changing the old published release. Keep
the initial release ID, all its assets and an archival tag at the old exact SHA.
No force-push to a branch and no deletion of the historical assets.
"""
import hashlib, json, os, pathlib, subprocess, sys
repo=os.environ["GH_REPO"]
commit=os.environ["GITHUB_SHA"]
if repo != "SavagePacifistHub/Symphony-Language" or os.environ.get("GITHUB_REF")!="refs/heads/main":
    raise SystemExit("This one-time release migration is restricted to its original repository and main.")
old_sha="13fd1ac1a45a16efe17ecb6ca677efd38c7e2ef6"
old_id=496595013
old_assets={936691839,936691846,936691841,936691844,936691845}
archive="v0.2.0-initial"
current="v0.2.0"
staging="v0.2.0-neural-staged"
root=pathlib.Path(sys.argv[1]).resolve()
package_names=[
    "Symphony-0.2.0-windows-x64-setup.exe","Symphony-0.2.0-windows-x64.zip",
    "Symphony-0.2.0-linux-x64-install.sh","Symphony-0.2.0-linux-x64.zip",
    "Symphony-0.2.0-windows-x64-aot.zip","Symphony-0.2.0-linux-x64-aot.zip",
    "Symphony-0.2.0-windows-x64-aot-v3.zip","Symphony-0.2.0-linux-x64-aot-v3.zip",
]
def sha_file(path):
    with path.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
for name in package_names:
    if not (root/name).is_file() or (root/name).stat().st_size==0: raise SystemExit("Missing package: "+name)
(root/"SHA256SUMS").write_text("".join(f"{sha_file(root/name)}  {name}\n" for name in sorted(package_names)),encoding="ascii")
names=package_names+["SHA256SUMS"]
expected={name:((root/name).stat().st_size,sha_file(root/name)) for name in names}
def gh(*args,body=None):
    p=subprocess.run(["gh",*args],input=json.dumps(body) if body is not None else None,text=True,capture_output=True,check=True)
    return p.stdout
def api(path,method="GET",body=None):
    args=["api","--method",method,f"repos/{repo}/{path}"]
    if body is not None:args+=["--input","-"]
    return json.loads(gh(*args,body=body))
def tag_sha(tag): return api("git/ref/tags/"+tag)["object"]["sha"]
def release_id(rid):return api("releases/"+str(rid))
def find_release(tag):
    return next((r for r in api("releases?per_page=100") if r["tag_name"]==tag),None)
def verify_assets(release):
    assets={a["name"]:a for a in release["assets"]}
    if set(assets)!=set(expected):raise SystemExit("Release asset list mismatch")
    for name,(size,digest) in expected.items():
        a=assets[name]
        if a["size"]!=size or a["state"]!="uploaded" or (a.get("digest") and a["digest"]!="sha256:"+digest):
            raise SystemExit("Release asset size/state/digest mismatch: "+name)

old=release_id(old_id)
if {a["id"] for a in old["assets"]}!=old_assets or old["tag_name"] not in (current,archive):
    raise SystemExit("Initial release no longer matches approved archival source.")
current_sha=tag_sha(current)
if current_sha not in (old_sha,commit):
    raise SystemExit("Refusing to overwrite an unrelated v0.2.0 tag.")
existing=find_release(current)
if current_sha==commit and existing and existing["id"]!=old_id and not existing["draft"]:
    verify_assets(existing)
    if old["tag_name"]!=archive or tag_sha(archive)!=old_sha:raise SystemExit("Archive check failed.")
    print("Neural release already correctly published.")
    raise SystemExit(0)

draft=find_release(staging)
if draft is None:
    gh("release","create",staging,"--repo",repo,"--target",commit,"--draft",
       "--title","Symphony 0.2.0 — Neural runtime",
       "--notes","Built-in dense network training and inference, AdamW/SGD, checkpoint resume, SIMD/FMA CPU math, JIT and portable/optimized NativeAOT variants. The initial 0.2.0 is retained as v0.2.0-initial. JIT, AOT, interoperability and numerical qualification passed.")
    draft=find_release(staging)
if draft is None or not draft["draft"] or draft["target_commitish"]!=commit:
    raise SystemExit("Unexpected staged release; refusing to alter it.")
have={a["name"]:a for a in draft["assets"]}
if not set(have).issubset(expected):raise SystemExit("Unexpected asset on staged release.")
for name,a in have.items():
    size,digest=expected[name]
    if a["size"]!=size or a["state"]!="uploaded" or (a.get("digest") and a["digest"]!="sha256:"+digest):
        raise SystemExit("Existing staged asset mismatch: "+name)
missing=[str(root/name) for name in names if name not in have]
if missing:gh("release","upload",staging,"--repo",repo,*missing)
draft=release_id(draft["id"])
verify_assets(draft)
print("All new assets uploaded and verified in a draft.")

try: archive_sha=tag_sha(archive)
except subprocess.CalledProcessError:
    api("git/refs","POST",{"ref":"refs/tags/"+archive,"sha":old_sha})
    archive_sha=tag_sha(archive)
if archive_sha!=old_sha:raise SystemExit("Archive tag points at unexpected commit.")
if old["tag_name"]==current:
    old=api("releases/"+str(old_id),"PATCH",{"tag_name":archive,"name":"Symphony 0.2.0 — initial build (archived)","prerelease":True,"make_latest":"false"})
if old["tag_name"]!=archive or {a["id"] for a in old["assets"]}!=old_assets or tag_sha(archive)!=old_sha:
    raise SystemExit("Archive verification failed before moving production tag.")
print("Original release and all five original assets preserved.")
if tag_sha(current)==old_sha:
    api("git/refs/tags/"+current,"PATCH",{"sha":commit,"force":True})
if tag_sha(current)!=commit:raise SystemExit("Production tag verification failed.")
final=api("releases/"+str(draft["id"]),"PATCH",{"tag_name":current,"target_commitish":commit,"draft":False,"prerelease":False,"make_latest":"true"})
verify_assets(final)
if final["tag_name"]!=current or final["draft"] or tag_sha(current)!=commit or tag_sha(archive)!=old_sha:
    raise SystemExit("Final release verification failed.")
print("Published verified neural v0.2.0 and preserved initial release.")
