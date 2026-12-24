#!/usr/bin/env python3
"""One-time, idempotent replacement of the initial public v0.2.0 release.

Stage all new assets as a draft before replacing the old published release.
The maintainer requested no public archive of the original 0.2.0 release.
Only the verified original release is deleted; commit history and v0.1.53 remain.
"""
import hashlib, json, os, pathlib, subprocess, sys, urllib.parse
repo=os.environ["GH_REPO"]
commit=os.environ.get("SYMPHONY_QUALIFIED_SHA",os.environ["GITHUB_SHA"])
if repo != "SavagePacifistHub/Symphony-Language" or os.environ.get("GITHUB_REF")!="refs/heads/main":
    raise SystemExit("This one-time release migration is restricted to its original repository and main.")
old_sha="13fd1ac1a45a16efe17ecb6ca677efd38c7e2ef6"
old_id=496595013
old_assets={936691839,936691846,936691841,936691844,936691845}
archive="v0.2.0-initial"
current="v0.2.0"
staging="v0.2.0-neural-staged-"+commit[:7]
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
def ensure_tag(tag,sha):
    try: actual=tag_sha(tag)
    except subprocess.CalledProcessError:
        api("git/refs","POST",{"ref":"refs/tags/"+tag,"sha":sha})
        actual=tag_sha(tag)
    if actual!=sha: raise SystemExit("Unexpected tag reference: "+tag)
def upload(release,name):
    endpoint=release["upload_url"].split("{",1)[0]
    parsed=urllib.parse.urlsplit(endpoint)
    if parsed.scheme!="https" or parsed.netloc!="uploads.github.com" or parsed.path!=f"/repos/{repo}/releases/{release['id']}/assets":
        raise SystemExit("Unexpected asset upload endpoint.")
    url=endpoint+"?"+urllib.parse.urlencode({"name":name})
    # Explicit binary streaming to the verified GitHub upload endpoint.
    proc=subprocess.run(["curl","--silent","--show-error","--fail-with-body","--request","POST",
        "--config","-","-H","Content-Type: application/octet-stream","--data-binary","@"+str(root/name),url],
        input=("header = \"Authorization: Bearer "+os.environ["GH_TOKEN"]+"\"\n").encode(),
        capture_output=True,check=True)
    asset=json.loads(proc.stdout)
    if asset.get("name")!=name or asset.get("size")!=expected[name][0]:
        raise SystemExit("Unexpected upload response for "+name)
    print("Uploaded "+name,flush=True)

def verify_assets(release):
    assets={a["name"]:a for a in release["assets"]}
    if set(assets)!=set(expected):raise SystemExit("Release asset list mismatch")
    for name,(size,digest) in expected.items():
        a=assets[name]
        if a["size"]!=size or a["state"]!="uploaded" or (a.get("digest") and a["digest"]!="sha256:"+digest):
            raise SystemExit("Release asset size/state/digest mismatch: "+name)

try:
    old=release_id(old_id)
except subprocess.CalledProcessError as exc:
    if "404" not in (exc.stderr or ""):raise
    old=None
if old is not None and ({a["id"] for a in old["assets"]}!=old_assets or old["tag_name"] not in (current,archive)):
    raise SystemExit("Initial release no longer matches approved replacement source.")
current_sha=tag_sha(current)
if current_sha not in (old_sha,commit):
    raise SystemExit("Refusing to overwrite an unrelated v0.2.0 tag.")
existing=find_release(current)
if current_sha==commit and existing and existing["id"]!=old_id and not existing["draft"]:
    verify_assets(existing)
    if old is not None:raise SystemExit("Initial release still exists unexpectedly.")
    print("Neural release already correctly published.")
    raise SystemExit(0)

ensure_tag(staging,commit)
draft=find_release(staging)
if draft is None:
    draft=api("releases","POST",{
       "tag_name":staging,"target_commitish":commit,"draft":True,"prerelease":False,
       "name":"Symphony 0.2.0 — Neural runtime",
       "body":"Built-in dense network training and inference, AdamW/SGD, checkpoint resume, SIMD/FMA CPU math, JIT and portable/optimized NativeAOT variants. Replaces the initial experimental 0.2.0 packages. JIT, AOT, interoperability and numerical qualification passed."
    })
print("Staged draft ID",draft.get("id"),"tag",draft.get("tag_name"),"draft",draft.get("draft"),flush=True)
if not draft.get("draft") or draft.get("tag_name")!=staging or tag_sha(staging)!=commit:
    raise SystemExit("Unexpected staged release; refusing to alter it.")
draft=release_id(draft["id"])
have={a["name"]:a for a in draft["assets"]}
if not set(have).issubset(expected):raise SystemExit("Unexpected asset on staged release.")
for name,a in have.items():
    size,digest=expected[name]
    if a["size"]!=size or a["state"]!="uploaded" or (a.get("digest") and a["digest"]!="sha256:"+digest):
        raise SystemExit("Existing staged asset mismatch: "+name)
for name in names:
    if name not in have:upload(draft,name)
draft=release_id(draft["id"])
verify_assets(draft)
print("All new assets uploaded and verified in a draft.")

# Directly remove the explicitly superseded release only after the new draft's
# complete asset list and digests have been checked. Git history is untouched.
if old is not None:
    gh("api","--method","DELETE",f"repos/{repo}/releases/{old_id}")
    print("Removed initial 0.2.0 release and its obsolete downloadable assets.",flush=True)
if tag_sha(current)==old_sha:
    api("git/refs/tags/"+current,"PATCH",{"sha":commit,"force":True})
if tag_sha(current)!=commit:raise SystemExit("Production tag verification failed.")
final=api("releases/"+str(draft["id"]),"PATCH",{"tag_name":current,"target_commitish":commit,"draft":False,"prerelease":False,"make_latest":"true"})
verify_assets(final)
if final["tag_name"]!=current or final["draft"] or tag_sha(current)!=commit:
    raise SystemExit("Final release verification failed.")
print("Published verified neural v0.2.0; initial public release replaced.")
# Remove only our temporary staging ref after the final public release is verified.
if tag_sha(staging)==commit:
    gh("api","--method","DELETE",f"repos/{repo}/git/refs/tags/{staging}")
abandoned=find_release("v0.2.0-neural-staged")
if abandoned and abandoned.get("draft") and not abandoned.get("assets") and abandoned.get("name")=="Symphony 0.2.0 — Neural runtime":
    gh("api","--method","DELETE",f"repos/{repo}/releases/{abandoned['id']}")


try: archive_sha=tag_sha(archive)
except subprocess.CalledProcessError: archive_sha=None
if archive_sha==old_sha:
    gh("api","--method","DELETE",f"repos/{repo}/git/refs/tags/{archive}")
