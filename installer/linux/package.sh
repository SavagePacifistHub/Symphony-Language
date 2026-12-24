#!/bin/sh
set -eu
cd "$(dirname "$0")/../.."
root=$(pwd)
out="${1:-artifacts/release}"
mkdir -p "$out"
out=$(cd "$out" && pwd)
host="$root/artifacts/linux-x64"
if [ "${2:-}" != "--use-existing-host" ]; then
  dotnet publish src/Symphony/Symphony.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o "$host"
fi
pack=$(python3 - "$root/src/Symphony/obj/project.assets.json" <<'PY'
import json, pathlib, sys
assets = json.loads(pathlib.Path(sys.argv[1]).read_text())
package_id = "microsoft.netcore.app.runtime.linux-x64"
deps = [dep for framework in assets["project"]["frameworks"].values()
        for dep in framework.get("downloadDependencies", [])
        if dep["name"].lower() == package_id]
if len(deps) != 1:
    raise SystemExit("Cannot identify the exact runtime pack in project.assets.json")
version = deps[0]["version"].strip("[]").split(",")[0].strip()
for folder in assets["packageFolders"]:
    candidate = pathlib.Path(folder) / package_id / version
    if (candidate / "LICENSE.TXT").is_file() and (candidate / "THIRD-PARTY-NOTICES.TXT").is_file():
        print(candidate); break
else:
    raise SystemExit(f"Missing runtime notices for {package_id} {version}; restored folders: {list(assets['packageFolders'])}")
PY
)
echo "Runtime notices: $pack"
payload=$(mktemp -d)
trap 'rm -rf -- "$payload"' EXIT HUP INT TERM
install -m 755 "$host/symphony" "$payload/symphony"
install -m 644 LICENSE "$payload/LICENSE"
install -m 644 README.md "$payload/README.md"
install -m 644 "$pack/LICENSE.TXT" "$payload/DOTNET-LICENSE.txt"
install -m 644 "$pack/THIRD-PARTY-NOTICES.TXT" "$payload/DOTNET-THIRD-PARTY-NOTICES.txt"
# ZIP and self-extracting shell installer contain only the host and notices.
(cd "$payload" && zip -q -j "$out/Symphony-0.1.53-linux-x64.zip" symphony LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt)
installer="$out/Symphony-0.1.53-linux-x64-install.sh"
cat installer/linux/install.sh > "$installer"
tar -czf - -C "$payload" symphony LICENSE README.md DOTNET-LICENSE.txt DOTNET-THIRD-PARTY-NOTICES.txt >> "$installer"
chmod 755 "$installer"
